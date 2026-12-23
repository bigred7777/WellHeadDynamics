using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Emailing;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Timing;
using WellheadDynamics.WellStrap.Today;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// Sends the scheduled mail that is due. It is given no memory of its own: what has been dealt with
/// is on each mail, and a slot is marked there, and saved, before anything is sent, so that a stop or
/// a second run at the wrong moment loses a message rather than sending it twice.
/// </summary>
public class ScheduledMailRunner : ITransientDependency
{
    public const string MissedNote = "The site was not running when this was due.";
    public const string SkippedNote = "Nothing to show, so it was not sent.";
    public const string NotActiveNote = "The account it belongs to is not active.";
    public const string RetryNote = " It will be tried once more.";
    public const string SecondTry = "Second try. ";

    private readonly IRepository<ScheduledMailing, Guid> _mails;
    private readonly IRepository<MailSend, Guid> _sends;
    private readonly ITenantRepository _tenants;
    private readonly ICurrentTenant _currentTenant;
    private readonly ITenantStore _tenantStore;
    private readonly IUnitOfWorkManager _work;
    private readonly IServiceScopeFactory _scopes;
    private readonly TenantClock _clock;
    private readonly ScheduledMailSwitch _switch;
    private readonly MailProviders _providers;
    private readonly IGuidGenerator _guids;
    private readonly ILogger<ScheduledMailRunner> _log;

    public ScheduledMailRunner(
        IRepository<ScheduledMailing, Guid> mails, IRepository<MailSend, Guid> sends, ITenantRepository tenants, ITenantStore tenantStore, ICurrentTenant currentTenant,
        IUnitOfWorkManager work, IServiceScopeFactory scopes, TenantClock clock, ScheduledMailSwitch mailSwitch, MailProviders providers,
        IGuidGenerator guids, ILogger<ScheduledMailRunner> log)
    {
        _mails = mails;
        _sends = sends;
        _tenants = tenants;
        _currentTenant = currentTenant;
        _tenantStore = tenantStore;
        _work = work;
        _scopes = scopes;
        _clock = clock;
        _switch = mailSwitch;
        _providers = providers;
        _guids = guids;
        _log = log;
    }

    /// <summary>Whether this site can send mail at all.</summary>
    public virtual bool CanSend => _providers.Settings.IsSetUp;

    /// <summary>Every active tenant's due mail. One tenant's trouble is logged and the next still run. Returns the messages sent.</summary>
    public virtual async Task<int> RunEveryTenantAsync()
    {
        List<(Guid Id, string Name)> tenants;
        using (_currentTenant.Change(null))
        using (var uow = _work.Begin(requiresNew: true))
        {
            tenants = (await _tenants.GetListAsync()).Select(x => (x.Id, x.Name)).ToList();
            await uow.CompleteAsync();
        }

        var sent = 0;
        foreach (var (id, name) in tenants)
        {
            try
            {
                // A tenant that has been deactivated is sent nothing; its people cannot sign in to read it.
                if ((await _tenantStore.FindAsync(id))?.IsActive != true)
                {
                    continue;
                }

                using (_currentTenant.Change(id, name))
                {
                    sent += await RunDueAsync();
                    await ForgetOldAsync();
                }
            }
            catch (Exception broke)
            {
                _log.LogError(broke, "Scheduled mail for {Tenant} could not be run.", name);
            }
        }

        return sent;
    }

    /// <summary>The current tenant's due mail. Returns the messages sent.</summary>
    public virtual async Task<int> RunDueAsync()
    {
        var now = await _clock.NowAsync();
        var on = CanSend && await InWorkAsync(() => _switch.IsOnAsync());
        var due = new List<(Guid Id, DateTime Slot, bool Retry)>();

        // First everything that is due is marked dealt with, and that is saved. Only then is anything sent.
        await InWorkAsync(async () =>
        {
            foreach (var mail in await _mails.GetListAsync())
            {
                var slot = mail.Schedule.LatestSlot(now.Now, now.Zone);
                if (slot != null && (mail.DealtWithThrough == null || slot > mail.DealtWithThrough))
                {
                    // A new slot takes the place of a try still owed for an older one.
                    mail.DealWith(slot.Value);
                    mail.RetryDone();
                    due.Add((mail.Id, slot.Value, false));
                }
                else if (mail.RetryOf != null && (!on || now.Utc >= mail.RetryNotBefore))
                {
                    due.Add((mail.Id, mail.RetryOf.Value, true));
                    mail.RetryDone();
                }
                else
                {
                    continue;
                }

                await _mails.UpdateAsync(mail);
            }

            return true;
        });

        // With the switch off, or no way of sending, what passes is let go: not sent, not recorded, not owed.
        if (!on)
        {
            return 0;
        }

        var sent = 0;
        foreach (var (id, slot, retry) in due)
        {
            try
            {
                var outcome = await DealWithAsync(id, slot, retry, now);
                sent += outcome is MailOutcome.Sent or MailOutcome.SentLate ? 1 : 0;
            }
            catch (Exception broke)
            {
                // The slot is already marked, so this one is lost rather than repeated; the rest still go.
                _log.LogError(broke, "A scheduled mail ({Mail}) could not be dealt with.", id);
            }
        }

        return sent;
    }

    private async Task<MailOutcome> DealWithAsync(Guid id, DateTime slot, bool retry, TenantNow now)
    {
        var late = now.Utc - ZoneRules.ToUtc(now.Zone, slot);
        if (!retry && late > TimeSpan.FromHours(ScheduledMailConsts.CatchUpHours))
        {
            return (await RecordAsync(id, null, slot, now.Utc, MailOutcome.Missed, MissedNote)).Outcome;
        }

        var attempt = await AttemptAsync(id, byHand: false);
        var prefix = retry ? SecondTry : "";
        if (attempt.SendFailed && !retry)
        {
            await InWorkAsync(async () =>
            {
                var mail = await _mails.GetAsync(id);
                mail.OweRetry(slot, now.Utc.AddMinutes(ScheduledMailConsts.RetryAfterMinutes));
                await _mails.UpdateAsync(mail);
                return true;
            });
            return (await RecordAsync(id, attempt.What, slot, now.Utc, MailOutcome.NotSent, attempt.Note + RetryNote)).Outcome;
        }

        if (attempt.Outcome != MailOutcome.Sent)
        {
            return (await RecordAsync(id, attempt.What, slot, now.Utc, attempt.Outcome, prefix + attempt.Note)).Outcome;
        }

        if (!retry && late > TimeSpan.FromMinutes(ScheduledMailConsts.LateMinutes))
        {
            prefix = $"Sent late; it was due at {slot.ToString("h:mm tt", CultureInfo.InvariantCulture)}. ";
        }

        var outcome = prefix.Length > 0 ? MailOutcome.SentLate : MailOutcome.Sent;
        return (await RecordAsync(id, attempt.What, slot, now.Utc, outcome, prefix + attempt.Note)).Outcome;
    }

    /// <summary>
    /// Sends one mail now, whatever its schedule, and records it. Nothing about when it is next due
    /// changes, and a failure is not tried again: the person is there to press the button again.
    /// </summary>
    public virtual async Task<MailSend> SendNowAsync(Guid mailId)
    {
        var now = await _clock.NowAsync();
        var attempt = await AttemptAsync(mailId, byHand: true);
        return await RecordAsync(mailId, attempt.What, null, now.Utc, attempt.Outcome, attempt.Note);
    }

    /// <summary>Forgets lines of the current tenant's record older than ninety days. Returns how many.</summary>
    public virtual async Task<int> ForgetOldAsync()
    {
        var before = (await _clock.NowAsync()).Utc.AddDays(-ScheduledMailConsts.RecordDaysKept);
        return await InWorkAsync(async () =>
        {
            var old = await _sends.GetListAsync(x => x.AtUtc < before);
            await _sends.DeleteManyAsync(old);
            return old.Count;
        });
    }

    private sealed record Attempt(string What, MailOutcome Outcome, string Note, bool SendFailed = false);

    /// <summary>Works the message out as its owner and hands it to the mail service. Never throws for a reason the record can give.</summary>
    private async Task<Attempt> AttemptAsync(Guid mailId, bool byHand)
    {
        // Its own services, so that nothing worked out for one person is still held for the next.
        using var scope = _scopes.CreateScope();
        using var uow = _work.Begin(requiresNew: true);
        var services = scope.ServiceProvider;
        var mail = await _mails.GetAsync(mailId);
        var what = mail.Kind == ScheduledMailKind.Today ? "Today" : mail.ReportKey ?? "";
        var asUser = services.GetRequiredService<AsUser>();
        var user = await asUser.FindAsync(mail.UserId);
        if (user == null)
        {
            return new Attempt(what, MailOutcome.NotSent, NotActiveNote);
        }

        BuiltMail built;
        var principal = await asUser.PrincipalAsync(user);
        using (asUser.Become(principal))
        {
            try
            {
                var address = services.GetRequiredService<TenantAddress>();
                var organization = await address.TenantNameAsync();
                var root = address.Root(organization);
                if (mail.Kind == ScheduledMailKind.Today)
                {
                    var today = await services.GetRequiredService<ITodayAppService>().GetAsync();
                    if (today.Cards.Count == 0)
                    {
                        return new Attempt(what, MailOutcome.NotSent, "You may no longer see anything Today shows.");
                    }

                    built = MailMessages.Today(today, organization, root, TenantAddress.MyMail(root));
                    if (built.IsEmpty && mail.SkipEmpty && !byHand)
                    {
                        return new Attempt(what, MailOutcome.SkippedEmpty, SkippedNote);
                    }
                }
                else
                {
                    var runner = services.GetRequiredService<ReportRunner>();
                    var report = runner.Find(mail.ReportKey!);
                    if (report == null)
                    {
                        return new Attempt(what, MailOutcome.NotSent, "This report is no longer there.");
                    }

                    what = report.Title;
                    var input = Input(mail);
                    var sentOn = (await _clock.NowAsync()).Today;
                    var dates = report.DatesFor(string.IsNullOrWhiteSpace(input.Option) ? report.Options.Select(x => x.Value).FirstOrDefault() : input.Option);
                    (var from, var to) = ReportPeriod.For(dates, mail.Frequency, sentOn);
                    (input.From, input.To) = (from, to);
                    var result = await runner.RunAsync(input, ScheduledMailConsts.ReportLines);
                    if (result.FiltersText.Contains(ReportRunner.NotFound, StringComparison.Ordinal))
                    {
                        return new Attempt(what, MailOutcome.NotSent, "Something it was narrowed to is no longer there. Change or delete it in My mail.");
                    }

                    built = MailMessages.Report(result, organization, TenantAddress.Report(root, input, dates, from, to), TenantAddress.MyMail(root));
                }
            }
            catch (AbpAuthorizationException)
            {
                return new Attempt(what, MailOutcome.NotSent, mail.Kind == ScheduledMailKind.Today ? "You may no longer see Today." : "You may no longer run this report.");
            }
            catch (EntityNotFoundException)
            {
                return new Attempt(what, MailOutcome.NotSent, "The well it was about is no longer there, or you may no longer see it.");
            }
            catch (BusinessException)
            {
                return new Attempt(what, MailOutcome.NotSent, "It can no longer be run with the choices it was scheduled with.");
            }
        }

        try
        {
            await services.GetRequiredService<IEmailSender>().SendAsync(WellStrapAccountEmailer.AsMail(user.Email, new ComposedMessage(built.Subject, built.Html, built.Text)));
        }
        catch (MailNotSentException notSent)
        {
            _log.LogWarning("A scheduled mail for {To} was not sent ({Kind}): {Said}", user.Email, notSent.Kind, notSent.Said);
            return new Attempt(what, MailOutcome.NotSent, Words(notSent.Kind), SendFailed: true);
        }
        catch (Exception broke)
        {
            _log.LogError(broke, "A scheduled mail for {To} was not sent.", user.Email);
            return new Attempt(what, MailOutcome.NotSent, Words(MailFaultKind.Other), SendFailed: true);
        }

        return new Attempt(what, MailOutcome.Sent, built.Summary);
    }

    /// <summary>Why the mail service did not take a message, for the person whose mail it was. What the service said goes to the log.</summary>
    public static string Words(MailFaultKind kind) => kind switch
    {
        MailFaultKind.KeyOrSignInRefused => "The mail service refused this site's key or sign-in.",
        MailFaultKind.FromRefused => "The mail service refused the address this site sends from.",
        MailFaultKind.RecipientRefused => "The mail service refused your address.",
        MailFaultKind.CouldNotReach => "The mail service could not be reached.",
        MailFaultKind.TookTooLong => "The mail service took too long.",
        _ => "The mail service did not take the message."
    };

    public static RunReportDto Input(ScheduledMailing mail) => new()
    {
        Key = mail.ReportKey!, OperatorId = mail.OperatorId, LeaseId = mail.LeaseId, BatteryId = mail.BatteryId, RouteId = mail.RouteId,
        ForemanId = mail.ForemanId, SuperintendentId = mail.SuperintendentId, WellId = mail.WellId, RecordId = mail.RecordId, Option = mail.Option
    };

    private async Task<MailSend> RecordAsync(Guid mailId, string? what, DateTime? slot, DateTime atUtc, MailOutcome outcome, string note) =>
        await InWorkAsync(async () =>
        {
            var mail = await _mails.GetAsync(mailId);
            what ??= mail.Kind == ScheduledMailKind.Today ? "Today" : mail.ReportKey ?? "";
            return await _sends.InsertAsync(new MailSend(_guids.Create(), mail, what, slot, atUtc, outcome, note));
        });

    /// <summary>A piece of work saved on its own, whatever the caller has open.</summary>
    private async Task<T> InWorkAsync<T>(Func<Task<T>> work)
    {
        using var uow = _work.Begin(requiresNew: true);
        var result = await work();
        await uow.CompleteAsync();
        return result;
    }
}

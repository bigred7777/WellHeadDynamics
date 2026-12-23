using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.ScheduledMail;

[Authorize]
public class MyMailAppService : WellStrapAppService, IMyMailAppService
{
    /// <summary>The most lines of the record the page is given.</summary>
    private const int MaxLines = 200;

    private readonly IRepository<ScheduledMailing, Guid> _mails;
    private readonly IRepository<MailSend, Guid> _sends;
    private readonly ScheduledMailManager _manager;
    private readonly ScheduledMailRunner _runner;
    private readonly ScheduledMailSwitch _switch;
    private readonly ReportRunner _reports;
    private readonly ReportWorld _world;
    private readonly TenantAddress _address;
    private readonly IIdentityUserRepository _users;

    public MyMailAppService(
        IRepository<ScheduledMailing, Guid> mails, IRepository<MailSend, Guid> sends, ScheduledMailManager manager, ScheduledMailRunner runner,
        ScheduledMailSwitch mailSwitch, ReportRunner reports, ReportWorld world, TenantAddress address, IIdentityUserRepository users)
    {
        _mails = mails;
        _sends = sends;
        _manager = manager;
        _runner = runner;
        _switch = mailSwitch;
        _reports = reports;
        _world = world;
        _address = address;
        _users = users;
    }

    private Guid Me()
    {
        if (CurrentTenant.Id == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.TenantOnly);
        }

        return CurrentUser.Id ?? throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.TenantOnly);
    }

    /// <summary>One of the caller's own; anyone else's is not there.</summary>
    private async Task<ScheduledMailing> MineAsync(Guid id)
    {
        var me = Me();
        var mail = await _mails.FindAsync(id);
        return mail != null && mail.UserId == me ? mail : throw new EntityNotFoundException(typeof(ScheduledMailing), id);
    }

    public virtual async Task<MyMailDto> GetAsync()
    {
        var me = Me();
        var now = await TenantClock.NowAsync();
        var mails = (await _mails.GetListAsync(x => x.UserId == me)).OrderBy(x => x.CreationTime).ThenBy(x => x.Id).ToList();
        var since = now.Utc.AddDays(-ScheduledMailConsts.RecordDaysShown);
        var sends = (await _sends.GetListAsync(x => x.UserId == me && x.AtUtc >= since)).OrderByDescending(x => x.AtUtc).ThenByDescending(x => x.CreationTime).Take(MaxLines);
        var describe = await DescriberAsync(mails);
        return new MyMailDto
        {
            MailIsSetUp = _runner.CanSend,
            SwitchIsOn = await _switch.IsOnAsync(),
            Address = (await _users.FindAsync(me))?.Email ?? CurrentUser.Email ?? "",
            Organization = await _address.TenantNameAsync(),
            ZoneText = ZoneRules.DisplayName(now.ZoneName),
            Max = ScheduledMailConsts.MaxPerUser,
            Scheduled = mails.Select(x => describe(x, now)).ToList(),
            Sent = sends.Select(x => ToDto(x, now)).ToList()
        };
    }

    public virtual async Task<ScheduledMailDto> CreateAsync(SaveScheduledMailDto input)
    {
        var me = Me();
        var choices = input.Kind == ScheduledMailKind.Report ? await CheckedChoicesAsync(input) : ReportChoices.None;
        var key = string.IsNullOrWhiteSpace(input.ReportKey) ? null : input.ReportKey.Trim();
        var mail = await _manager.CreateAsync(me, new ScheduledMailValues(input.Kind, key, choices, input.Frequency, input.Hour, input.Days, input.SkipEmpty));
        await _mails.InsertAsync(mail, autoSave: true);
        return await DescribeAsync(mail);
    }

    public virtual async Task<ScheduledMailDto> UpdateAsync(Guid id, ChangeScheduledMailDto input)
    {
        var mail = await MineAsync(id);
        await _manager.UpdateAsync(mail, new ScheduledMailValues(mail.Kind, mail.ReportKey, mail.Choices, input.Frequency, input.Hour, input.Days, input.SkipEmpty));
        await _mails.UpdateAsync(mail, autoSave: true);
        return await DescribeAsync(mail);
    }

    public virtual async Task DeleteAsync(Guid id) => await _mails.DeleteAsync(await MineAsync(id), autoSave: true);

    public virtual async Task<MailSendDto> SendNowAsync(Guid id)
    {
        var mail = await MineAsync(id);
        if (!_runner.CanSend)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.MailNotSetUp);
        }

        if (!await _switch.IsOnAsync())
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.SwitchedOff);
        }

        // The runner works in units of its own, so what this request has changed is saved first.
        if (CurrentUnitOfWork != null)
        {
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        return ToDto(await _runner.SendNowAsync(mail.Id), await TenantClock.NowAsync());
    }

    /// <summary>
    /// A report's choices as they are kept: only what the report takes, and only for a report the
    /// caller may run today with what it needs. Whether they still may is asked again at each send.
    /// </summary>
    private async Task<ReportChoices> CheckedChoicesAsync(SaveScheduledMailDto input)
    {
        if (string.IsNullOrWhiteSpace(input.ReportKey))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.ReportRequired);
        }

        // Not there, and there but not the caller's to run, are told the same.
        var report = (await _reports.AllowedAsync()).FirstOrDefault(x => x.Key == input.ReportKey.Trim())
                     ?? throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.UnknownReport);
        var option = string.IsNullOrWhiteSpace(input.Option) ? null : input.Option.Trim();
        if (option != null && report.Options.All(x => x.Value != option))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.UnknownReport);
        }

        Guid? wellId = null;
        Guid? recordId = null;
        if (report.NeedsWell)
        {
            var visible = await Scope.VisibleWellIdsAsync();
            var known = input.WellId != null && (visible == null ? await LazyServiceProvider.LazyGetRequiredService<IRepository<Wells.Well, Guid>>().AnyAsync(x => x.Id == input.WellId) : visible.Contains(input.WellId.Value));
            if (!known || (report.NeedsRecord != null && input.RecordId == null))
            {
                throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.WellRequired);
            }

            wellId = input.WellId;
            recordId = report.NeedsRecord != null ? input.RecordId : null;
        }

        Guid? Taken(ReportFilterSet filter, Guid? id) => report.Filters.HasFlag(filter) ? id : null;
        return new ReportChoices(
            Taken(ReportFilterSet.Operator, input.OperatorId), Taken(ReportFilterSet.Lease, input.LeaseId), Taken(ReportFilterSet.Battery, input.BatteryId),
            Taken(ReportFilterSet.Route, input.RouteId), Taken(ReportFilterSet.Foreman, input.ForemanId), Taken(ReportFilterSet.Superintendent, input.SuperintendentId),
            wellId, recordId, report.Options.Count > 0 ? option ?? report.Options[0].Value : null);
    }

    private async Task<ScheduledMailDto> DescribeAsync(ScheduledMailing mail) =>
        (await DescriberAsync(new[] { mail }))(mail, await TenantClock.NowAsync());

    /// <summary>Puts scheduled mails into words. The names of what reports are narrowed to are read once, and only when one is.</summary>
    private async Task<Func<ScheduledMailing, TenantNow, ScheduledMailDto>> DescriberAsync(IReadOnlyCollection<ScheduledMailing> mails)
    {
        if (mails.Any(x => x.Choices with { Option = null, RecordId = null } != ReportChoices.None))
        {
            await _world.LoadAsync(await Scope.VisibleWellIdsAsync(), await Scope.VisibleBatteryIdsAsync());
        }

        return (mail, now) =>
        {
            var report = mail.ReportKey == null ? null : _reports.Find(mail.ReportKey);
            var option = report == null || string.IsNullOrWhiteSpace(mail.Option) ? report?.Options.Select(x => x.Value).FirstOrDefault() : mail.Option;
            return new ScheduledMailDto
            {
                Id = mail.Id, Kind = mail.Kind, ReportKey = mail.ReportKey,
                What = mail.Kind == ScheduledMailKind.Today ? "Today" : report?.Title ?? mail.ReportKey ?? "",
                ChoicesText = Choices(mail, report),
                WhenText = mail.Schedule.InWords(),
                CoversText = report == null ? null : ReportPeriod.InWords(report.DatesFor(option), mail.Frequency),
                NextText = MailWords.Next(mail.Schedule, now),
                Frequency = mail.Frequency, Hour = mail.Hour, Days = mail.Days, SkipEmpty = mail.SkipEmpty
            };
        };
    }

    private string? Choices(ScheduledMailing mail, Report? report)
    {
        var parts = new List<string>();
        if (mail.WellId != null)
        {
            parts.Add(_world.Wells.TryGetValue(mail.WellId.Value, out var well) ? well.Name : "Well: not found");
        }

        void Add(string label, Guid? id)
        {
            if (id != null)
            {
                parts.Add($"{label}: {_world.Name(id) ?? "not found"}");
            }
        }

        Add("Operator", mail.OperatorId);
        Add("Lease", mail.LeaseId);
        Add("Battery", mail.BatteryId);
        Add("Route", mail.RouteId);
        Add("Foreman", mail.ForemanId);
        Add("Superintendent", mail.SuperintendentId);
        if (report is { Options.Count: > 1 } && mail.Option != null)
        {
            parts.Add(report.Options.Where(x => x.Value == mail.Option).Select(x => x.Label).FirstOrDefault() ?? mail.Option);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static MailSendDto ToDto(MailSend send, TenantNow now) => new()
    {
        Id = send.Id, AtText = MailWords.At(send.AtUtc, now), What = send.What, Outcome = send.Outcome, OutcomeText = MailWords.Outcome(send.Outcome), Note = send.Note
    };
}

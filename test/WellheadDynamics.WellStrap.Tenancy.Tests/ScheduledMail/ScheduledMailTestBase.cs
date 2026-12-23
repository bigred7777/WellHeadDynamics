using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Settings;
using WellheadDynamics.WellStrap.Tenancy.Today;
using WellheadDynamics.WellStrap.Tenants;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>
/// Scheduled mail with the clock in the test's hands and a mail provider that keeps what it is given.
/// Every tenant here is on UTC, and every mail goes every day at 6:00, so "the slot" is 6:00 today.
/// </summary>
public abstract class ScheduledMailTestBase : TodayTestBase
{
    protected sealed class Stage : MailProviders
    {
        public Stage() : base(new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<MailProviders>.Instance)
        {
        }

        public bool IsSetUp { get; set; } = true;
        public Recording Provider { get; } = new();

        public override EmailSettings Settings => new(
            IsSetUp ? EmailProvider.Log : EmailProvider.None, "no-reply@example.com", "WellStrap",
            new SendGridSettings(null, SendGridSettings.DefaultEndpoint), new SmtpSettings(null, 587, EmailSecurity.Auto, null, null));

        public override IMailProvider? Current => IsSetUp ? Provider : null;
    }

    protected sealed class Recording : IMailProvider
    {
        public List<OutgoingMail> Sent { get; } = new();

        /// <summary>Set to make every send fail with this.</summary>
        public Exception? Throws { get; set; }

        /// <summary>Run as each message arrives, before it is kept or refused.</summary>
        public Func<Task>? Before { get; set; }

        public string Name => "Recording";

        public async Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default)
        {
            if (Before != null)
            {
                await Before();
            }

            if (Throws != null)
            {
                throw Throws;
            }

            Sent.Add(mail);
        }
    }

    protected override void AfterAddApplication(IServiceCollection services)
    {
        base.AfterAddApplication(services);
        services.Replace(ServiceDescriptor.Singleton<MailProviders, Stage>());
    }

    protected Stage Mail => (Stage)GetRequiredService<MailProviders>();
    protected List<OutgoingMail> Sent => Mail.Provider.Sent;
    protected ScheduledMailRunner Runner => GetRequiredService<ScheduledMailRunner>();
    protected ScheduledMailManager Manager => GetRequiredService<ScheduledMailManager>();
    protected IRepository<ScheduledMailing, Guid> Mails => GetRequiredService<IRepository<ScheduledMailing, Guid>>();
    protected IRepository<MailSend, Guid> Sends => GetRequiredService<IRepository<MailSend, Guid>>();

    /// <summary>6:00 this morning, which is when every mail in these tests is due.</summary>
    protected static DateTime Slot => Today.ToDateTime(new TimeOnly(6, 0));

    /// <summary>The moment so many minutes after this morning's slot, as the clock is set to it.</summary>
    protected static DateTime After(double minutes) => DateTime.SpecifyKind(Slot.AddMinutes(minutes), DateTimeKind.Utc);

    protected async Task<Guid> TenantAsync(string name, TenantTier tier = TenantTier.Shared)
    {
        var id = await NewTenantAsync(name, tier);
        await SetZoneAsync(id, "UTC");
        return id;
    }

    protected async Task<Guid> UserAsync(string name, bool active = true)
    {
        var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@example.test", CurrentTenant.Id);
        user.SetIsActive(active);
        await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
        return user.Id;
    }

    protected static ScheduledMailValues TodayMail(bool skipEmpty = false) =>
        new(ScheduledMailKind.Today, null, ReportChoices.None, MailFrequency.Daily, 6, MailDays.Every, skipEmpty);

    protected static ScheduledMailValues ReportMail(string key, ReportChoices? choices = null) =>
        new(ScheduledMailKind.Report, key, choices ?? ReportChoices.None, MailFrequency.Daily, 6, MailDays.Every, false);

    private int _made;

    /// <summary>A mail made at noon so many days ago: everything up to that day's slot is behind it.</summary>
    protected async Task<ScheduledMailing> AddAsync(Guid user, ScheduledMailValues values, int madeDaysAgo = 1)
    {
        // A second apart, so that the order they were made in is the order they are listed in.
        using (TestClock.At(After(360 - madeDaysAgo * 1440).AddSeconds(_made++)))
        {
            return await Mails.InsertAsync(await Manager.CreateAsync(user, values), autoSave: true);
        }
    }

    private IUnitOfWorkManager Work => GetRequiredService<IUnitOfWorkManager>();

    /// <summary>
    /// What the test has done so far, saved where other work can see it. The runner does its work
    /// in units of its own, as it does when a worker calls it, so it sees only what is saved.
    /// </summary>
    protected async Task SavedAsync()
    {
        if (Work.Current != null)
        {
            await Work.Current.SaveChangesAsync();
        }
    }

    /// <summary>Read or written apart from the test's own unit of work, as another request would.</summary>
    protected async Task<T> ApartAsync<T>(Func<Task<T>> work)
    {
        await SavedAsync();
        using var uow = Work.Begin(requiresNew: true);
        var result = await work();
        await uow.CompleteAsync();
        return result;
    }

    /// <summary>Runs what is due with the clock so many minutes after this morning's slot.</summary>
    protected async Task<int> RunAsync(double minutesAfter)
    {
        await SavedAsync();
        using (TestClock.At(After(minutesAfter)))
        {
            return await Runner.RunDueAsync();
        }
    }

    protected Task<MailSend> SendNowAsync(ScheduledMailing mail, double minutesAfter) => ApartAsync(async () =>
    {
        using (TestClock.At(After(minutesAfter)))
        {
            return await Runner.SendNowAsync(mail.Id);
        }
    });

    protected Task<bool> SwitchAsync(bool on) => ApartAsync(async () =>
    {
        await GetRequiredService<ScheduledMailSwitch>().SetAsync(on);
        return on;
    });

    protected Task<List<MailSend>> RecordAsync() => ApartAsync(async () => (await Sends.GetListAsync()).OrderBy(x => x.AtUtc).ToList());

    protected Task<ScheduledMailing> StoredAsync(ScheduledMailing mail) => ApartAsync(() => Mails.GetAsync(mail.Id));
}

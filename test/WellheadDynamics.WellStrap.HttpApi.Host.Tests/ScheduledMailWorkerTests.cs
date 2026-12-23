using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>The worker in the site that sends scheduled mail every few minutes.</summary>
public class ScheduledMailWorkerTests : WellStrapHostTestBase
{
    private RecordingEmailSender Mail => GetRequiredService<RecordingEmailSender>();

    private static IConfiguration Settings(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => x.Value)).Build();

    [Fact]
    public void It_runs_unless_it_is_turned_off_and_every_five_minutes_unless_told_otherwise()
    {
        ScheduledMailWorker.IsOn(Settings()).ShouldBeTrue();
        ScheduledMailWorker.IsOn(Settings(("ScheduledMail:Worker", "true"))).ShouldBeTrue();
        ScheduledMailWorker.IsOn(Settings(("ScheduledMail:Worker", "false"))).ShouldBeFalse();
        ScheduledMailWorker.IsOn(Settings(("ScheduledMail:Worker", "False"))).ShouldBeFalse();
        // The tests' own host has it off: a test that wants a turn takes one.
        ScheduledMailWorker.IsOn(GetRequiredService<IConfiguration>()).ShouldBeFalse();

        ScheduledMailWorker.Period(Settings()).ShouldBe(TimeSpan.FromMinutes(5));
        ScheduledMailWorker.Period(Settings(("ScheduledMail:EverySeconds", "60"))).ShouldBe(TimeSpan.FromSeconds(60));
        // Never so often that turns pile up, and never so seldom that the hour's mail is a quarter of an hour late.
        ScheduledMailWorker.Period(Settings(("ScheduledMail:EverySeconds", "1"))).ShouldBe(TimeSpan.FromSeconds(15));
        ScheduledMailWorker.Period(Settings(("ScheduledMail:EverySeconds", "86400"))).ShouldBe(TimeSpan.FromMinutes(10));
        ScheduledMailWorker.Period(Settings(("ScheduledMail:EverySeconds", "soon"))).ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task One_turn_sends_what_is_due_and_records_it()
    {
        var tenant = (await CreateAsync("caprock", TenantTier.Shared)).Id;
        var today = DateTime.UtcNow.Date;
        Guid mailId;
        using (var scope = Factory.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ICurrentTenant>().Change(tenant))
        using (var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        // Made at noon yesterday, so this morning's six o'clock is its first.
        using (TestClock.At(today.AddHours(-12)))
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, TimingSettingNames.TimeZone, "UTC");
            var user = new IdentityUser(Guid.NewGuid(), "pat", "pat@caprock.test", tenant);
            (await services.GetRequiredService<IdentityUserManager>().CreateAsync(user, "1q2w3E*")).Succeeded.ShouldBeTrue();
            var mail = await services.GetRequiredService<ScheduledMailManager>().CreateAsync(
                user.Id, new ScheduledMailValues(ScheduledMailKind.Today, null, ReportChoices.None, MailFrequency.Daily, 6, MailDays.Every, false));
            mailId = (await services.GetRequiredService<IRepository<ScheduledMailing, Guid>>().InsertAsync(mail)).Id;
            await uow.CompleteAsync();
        }

        using (TestClock.At(today.AddHours(6).AddMinutes(3)))
        {
            (await ScheduledMailWorker.TurnAsync(Factory.Services)).ShouldBe(1);
            // The next turn finds nothing left to do.
            (await ScheduledMailWorker.TurnAsync(Factory.Services)).ShouldBe(0);
        }

        var message = Mail.Sent.Single();
        (message.To, message.Subject).ShouldBe(("pat@caprock.test", "Today at caprock: nothing to show"));
        using (var scope = Factory.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ICurrentTenant>().Change(tenant))
        using (scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var sent = (await scope.ServiceProvider.GetRequiredService<IRepository<MailSend, Guid>>().GetListAsync()).Single();
            (sent.ScheduledMailId, sent.Outcome, sent.Slot).ShouldBe((mailId, MailOutcome.Sent, today.AddHours(6)));
        }
    }

    /// <summary>
    /// The whole of it with nothing stood in for but the mail service: the site started with the
    /// worker on, a mail that is due by the real clock, and nobody calling anything.
    /// </summary>
    [Fact]
    public async Task Left_alone_the_running_site_sends_a_due_mail_once()
    {
        TestSettings.Override.Value = new Dictionary<string, string?> { ["ScheduledMail:Worker"] = "true", ["ScheduledMail:EverySeconds"] = "15" };
        var tenant = (await CreateAsync("caprock", TenantTier.Shared)).Id;
        var now = DateTime.UtcNow;
        using (var scope = Factory.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ICurrentTenant>().Change(tenant))
        using (var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        // Made a day ago, for this hour of every day: it is due now, some minutes late.
        using (TestClock.At(now.AddDays(-1)))
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, TimingSettingNames.TimeZone, "UTC");
            var user = new IdentityUser(Guid.NewGuid(), "pat", "pat@caprock.test", tenant);
            (await services.GetRequiredService<IdentityUserManager>().CreateAsync(user, "1q2w3E*")).Succeeded.ShouldBeTrue();
            var mail = await services.GetRequiredService<ScheduledMailManager>().CreateAsync(
                user.Id, new ScheduledMailValues(ScheduledMailKind.Today, null, ReportChoices.None, MailFrequency.Daily, now.AddDays(-1).Hour, MailDays.Every, false));
            await services.GetRequiredService<IRepository<ScheduledMailing, Guid>>().InsertAsync(mail);
            await uow.CompleteAsync();
        }

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (Mail.Sent.Count == 0 && waited.Elapsed < TimeSpan.FromSeconds(50))
        {
            await Task.Delay(500);
        }

        Mail.Sent.Select(x => x.To).ShouldBe(new[] { "pat@caprock.test" });

        // Two more turns: it is not sent again.
        await Task.Delay(TimeSpan.FromSeconds(32));
        Mail.Sent.Count.ShouldBe(1);
    }

    private sealed class Broken : ScheduledMailRunner
    {
        public Broken() : base(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!)
        {
        }

        public override Task<int> RunEveryTenantAsync() => throw new InvalidOperationException("made up");
    }

    [Fact]
    public async Task A_turn_that_breaks_does_not_stop_the_worker()
    {
        var services = new ServiceCollection().AddSingleton<ScheduledMailRunner>(new Broken()).AddLogging().BuildServiceProvider();

        (await ScheduledMailWorker.TurnAsync(services)).ShouldBe(0);
    }
}

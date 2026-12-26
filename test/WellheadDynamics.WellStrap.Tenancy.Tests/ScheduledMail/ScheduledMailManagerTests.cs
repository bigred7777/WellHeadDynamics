using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>What may be scheduled, and what a new or changed mail is owed.</summary>
public class ScheduledMailManagerTests : WellsTestBase
{
    private ScheduledMailManager Manager => GetRequiredService<ScheduledMailManager>();
    private IRepository<ScheduledMailing, Guid> Mails => GetRequiredService<IRepository<ScheduledMailing, Guid>>();
    private static readonly Guid Ann = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    /// <summary>Wednesday December 23, 2026 at 9:30 in the morning in Chicago.</summary>
    private static readonly DateTime Moment = new(2026, 12, 23, 15, 30, 0, DateTimeKind.Utc);

    private static ScheduledMailValues Today(int hour = 6, MailDays days = MailDays.Weekdays, MailFrequency frequency = MailFrequency.Daily, bool skipEmpty = false) =>
        new(ScheduledMailKind.Today, null, ReportChoices.None, frequency, hour, days, skipEmpty);

    private static ScheduledMailValues Report(string? key = "down-wells", ReportChoices? choices = null, int hour = 6) =>
        new(ScheduledMailKind.Report, key, choices ?? ReportChoices.None, MailFrequency.Daily, hour, MailDays.Weekdays, false);

    private async Task<Guid> TenantAsync(string name)
    {
        var id = await NewTenantAsync(name);
        await SetZoneAsync(id, "America/Chicago");
        return id;
    }

    private async Task<ScheduledMailing> AddAsync(Guid user, ScheduledMailValues values) =>
        await Mails.InsertAsync(await Manager.CreateAsync(user, values), autoSave: true);

    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    [Fact]
    public async Task A_new_mail_is_owed_nothing_from_before_it_existed()
    {
        var tenant = await TenantAsync("sm-new");
        using (TestClock.At(Moment))
        {
            await InTenantAsync(tenant, async () =>
            {
                var mail = await AddAsync(Ann, Today());

                mail.UserId.ShouldBe(Ann);
                mail.Schedule.ShouldBe(new MailSchedule(MailFrequency.Daily, 6, MailDays.Weekdays));
                // Today's 6:00 has passed: it is dealt with, and the first message is tomorrow's.
                mail.DealtWithThrough.ShouldBe(new DateTime(2026, 12, 23, 6, 0, 0));
                mail.RetryOf.ShouldBeNull();
                mail.RetryNotBefore.ShouldBeNull();
            });
        }
    }

    [Fact]
    public async Task One_person_has_at_most_twenty()
    {
        var tenant = await TenantAsync("sm-twenty");
        await InTenantAsync(tenant, async () =>
        {
            for (var hour = 0; hour < 20; hour++)
            {
                await AddAsync(Ann, Today(hour));
            }

            (await CodeAsync(() => Manager.CreateAsync(Ann, Today(20)))).ShouldBe("WellStrap:ScheduledMail:TooMany");
            // Another person's are their own.
            await AddAsync(Bob, Today(20));
        });
    }

    [Fact]
    public async Task The_same_thing_at_the_same_time_twice_is_refused()
    {
        var tenant = await TenantAsync("sm-dup");
        var lease = Guid.NewGuid();
        await InTenantAsync(tenant, async () =>
        {
            await AddAsync(Ann, Today());
            await AddAsync(Ann, Report(choices: ReportChoices.None with { LeaseId = lease }));

            (await CodeAsync(() => Manager.CreateAsync(Ann, Today()))).ShouldBe("WellStrap:ScheduledMail:Duplicate");
            (await CodeAsync(() => Manager.CreateAsync(Ann, Today(skipEmpty: true)))).ShouldBe("WellStrap:ScheduledMail:Duplicate");
            (await CodeAsync(() => Manager.CreateAsync(Ann, Report(choices: ReportChoices.None with { LeaseId = lease })))).ShouldBe("WellStrap:ScheduledMail:Duplicate");

            // Another hour, other days, another report, other choices, another person: all allowed.
            await AddAsync(Ann, Today(7));
            await AddAsync(Ann, Today(days: MailDays.Every));
            await AddAsync(Ann, Report("well-list", ReportChoices.None with { LeaseId = lease }));
            await AddAsync(Ann, Report());
            await AddAsync(Ann, Report(choices: ReportChoices.None with { Option = "open" }));
            await AddAsync(Bob, Today());
        });
    }

    [Theory]
    [InlineData(MailFrequency.Daily, -1, MailDays.Weekdays, "HourOutOfRange")]
    [InlineData(MailFrequency.Daily, 24, MailDays.Weekdays, "HourOutOfRange")]
    [InlineData(MailFrequency.Daily, 6, MailDays.None, "NoDay")]
    [InlineData(MailFrequency.Weekly, 6, MailDays.Monday | MailDays.Friday, "OneDay")]
    public async Task A_schedule_that_makes_no_sense_is_refused(MailFrequency frequency, int hour, MailDays days, string code)
    {
        var tenant = await TenantAsync($"sm-bad-{code.ToLowerInvariant()}{hour + 1}");
        await InTenantAsync(tenant, async () =>
            (await CodeAsync(() => Manager.CreateAsync(Ann, Today(hour, days, frequency)))).ShouldBe($"WellStrap:ScheduledMail:{code}"));
    }

    [Fact]
    public async Task A_report_needs_its_key_and_Today_keeps_none()
    {
        var tenant = await TenantAsync("sm-key");
        await InTenantAsync(tenant, async () =>
        {
            (await CodeAsync(() => Manager.CreateAsync(Ann, Report(key: null)))).ShouldBe("WellStrap:ScheduledMail:ReportRequired");
            (await CodeAsync(() => Manager.CreateAsync(Ann, Report(key: "  ")))).ShouldBe("WellStrap:ScheduledMail:ReportRequired");

            var today = await Manager.CreateAsync(Ann, Today() with { ReportKey = "down-wells", Choices = ReportChoices.None with { LeaseId = Guid.NewGuid() } });
            today.ReportKey.ShouldBeNull();
            today.Choices.ShouldBe(ReportChoices.None);

            // A monthly mail keeps no days; a report is never skipped as empty.
            (await Manager.CreateAsync(Ann, Today(7, MailDays.Monday, MailFrequency.Monthly))).Days.ShouldBe(MailDays.None);
            (await Manager.CreateAsync(Ann, Report() with { SkipEmpty = true })).SkipEmpty.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Changing_a_mail_starts_it_again_from_its_new_schedule()
    {
        var tenant = await TenantAsync("sm-change");
        using (TestClock.At(Moment))
        {
            await InTenantAsync(tenant, async () =>
            {
                var mail = await AddAsync(Ann, Today());
                var other = await AddAsync(Ann, Today(7));
                mail.OweRetry(new DateTime(2026, 12, 23, 6, 0, 0), Moment.AddHours(1));

                await Manager.UpdateAsync(mail, Today(8, MailDays.Monday, MailFrequency.Weekly, skipEmpty: true));

                mail.Schedule.ShouldBe(new MailSchedule(MailFrequency.Weekly, 8, MailDays.Monday));
                mail.SkipEmpty.ShouldBeTrue();
                mail.DealtWithThrough.ShouldBe(new DateTime(2026, 12, 21, 8, 0, 0));
                mail.RetryOf.ShouldBeNull();
                mail.RetryNotBefore.ShouldBeNull();

                // It may be saved as it is, and may not become a copy of another.
                await Manager.UpdateAsync(mail, Today(8, MailDays.Monday, MailFrequency.Weekly, skipEmpty: true));
                (await CodeAsync(() => Manager.UpdateAsync(mail, Today(7)))).ShouldBe("WellStrap:ScheduledMail:Duplicate");
                other.Hour.ShouldBe(7);
            });
        }
    }

    [Fact]
    public async Task What_is_owed_is_kept()
    {
        var tenant = await TenantAsync("sm-owed");
        var slot = new DateTime(2026, 12, 24, 6, 0, 0);
        await InTenantAsync(tenant, async () =>
        {
            // A new mail starts from the latest time it was due, so the day it is made is fixed here:
            // made on a later day than the slot below, it would already be past it.
            ScheduledMailing mail;
            using (TestClock.At(Moment))
            {
                mail = await AddAsync(Ann, Today());
            }

            mail.DealWith(slot);
            mail.OweRetry(slot, Moment);
            await Mails.UpdateAsync(mail, autoSave: true);
        });
        await InTenantAsync(tenant, async () =>
        {
            var mail = (await Mails.GetListAsync()).Single();
            mail.DealtWithThrough.ShouldBe(slot);
            mail.RetryOf.ShouldBe(slot);
            mail.RetryNotBefore.ShouldBe(Moment);
            mail.RetryDone();
            mail.RetryOf.ShouldBeNull();
            mail.RetryNotBefore.ShouldBeNull();
            // An earlier slot never moves it back.
            mail.DealWith(slot.AddDays(-1));
            mail.DealtWithThrough.ShouldBe(slot);
        });
    }

    [Fact]
    public async Task The_switch_starts_on_and_is_each_tenants_own()
    {
        var one = await TenantAsync("sm-switch-one");
        var two = await TenantAsync("sm-switch-two");
        var mailSwitch = GetRequiredService<ScheduledMailSwitch>();

        await InTenantAsync(one, async () =>
        {
            (await mailSwitch.IsOnAsync()).ShouldBeTrue();
            await mailSwitch.SetAsync(false);
            (await mailSwitch.IsOnAsync()).ShouldBeFalse();
        });
        await InTenantAsync(two, async () => (await mailSwitch.IsOnAsync()).ShouldBeTrue());
        await InTenantAsync(one, async () =>
        {
            await mailSwitch.SetAsync(true);
            (await mailSwitch.IsOnAsync()).ShouldBeTrue();
        });
        (await CodeAsync(() => mailSwitch.IsOnAsync())).ShouldBe("WellStrap:ScheduledMail:TenantOnly");
    }

    [Fact]
    public async Task One_tenants_mails_are_not_anothers_and_a_dedicated_tenants_are_in_its_own_database()
    {
        var shared = await TenantAsync("sm-shared");
        var dedicated = await NewTenantAsync("sm-dedicated", TenantTier.Dedicated);

        await InTenantAsync(shared, async () => await AddAsync(Ann, Today()));
        await InTenantAsync(dedicated, async () =>
        {
            (await Mails.GetCountAsync()).ShouldBe(0);
            await AddAsync(Ann, Today());
            await AddAsync(Ann, Today(7));
        });

        await InTenantAsync(shared, async () => (await Mails.GetCountAsync()).ShouldBe(1));
        await using var connection = new SqliteConnection($"Data Source={Databases.PathFor("sm-dedicated")};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM WsScheduledMails";
        ((long)(await command.ExecuteScalarAsync())!).ShouldBe(2);
    }
}

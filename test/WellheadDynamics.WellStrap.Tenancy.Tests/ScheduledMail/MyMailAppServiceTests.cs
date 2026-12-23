using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.ScheduledMail;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>My mail: what one person has asked to be mailed, kept by that person.</summary>
public class MyMailAppServiceTests : ScheduledMailTestBase
{
    private IMyMailAppService Service => GetRequiredService<IMyMailAppService>();

    private static SaveScheduledMailDto Today(int hour = 6, MailDays days = MailDays.Weekdays, bool skipEmpty = false) =>
        new() { Kind = ScheduledMailKind.Today, Frequency = MailFrequency.Daily, Hour = hour, Days = days, SkipEmpty = skipEmpty };

    private static SaveScheduledMailDto Report(string key, MailFrequency frequency = MailFrequency.Weekly, MailDays days = MailDays.Monday, Action<SaveScheduledMailDto>? set = null)
    {
        var dto = new SaveScheduledMailDto { Kind = ScheduledMailKind.Report, ReportKey = key, Frequency = frequency, Hour = 6, Days = days };
        set?.Invoke(dto);
        return dto;
    }

    private static ChangeScheduledMailDto When(MailFrequency frequency, int hour, MailDays days, bool skipEmpty = false) =>
        new() { Frequency = frequency, Hour = hour, Days = days, SkipEmpty = skipEmpty };

    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    /// <summary>The clock at 9:30 on the morning of a known Wednesday, so the words for "next" can be spelled out.</summary>
    private static readonly DateTime Wednesday = new(2026, 12, 23, 9, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_person_adds_changes_and_stops_their_own()
    {
        var tenant = await TenantAsync("mm-own");
        await SetZoneAsync(tenant, "America/Chicago");
        using var clock = TestClock.At(Wednesday.AddHours(6));
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var ann = await UserAsync("ann");
            await AsUserAsync(ann, async () =>
            {
                // Each is added a minute after the last; they are listed in the order they were added.
                var minute = 0;
                async Task<ScheduledMailDto> AddAsync(SaveScheduledMailDto input)
                {
                    using (TestClock.At(Wednesday.AddHours(6).AddMinutes(++minute)))
                    {
                        return await Service.CreateAsync(input);
                    }
                }

                var empty = await Service.GetAsync();
                (empty.MailIsSetUp, empty.SwitchIsOn, empty.Address, empty.Organization, empty.ZoneText).ShouldBe((true, true, "ann@example.test", "mm-own", "Central (Chicago)"));
                empty.Scheduled.ShouldBeEmpty();
                empty.Sent.ShouldBeEmpty();
                empty.Max.ShouldBe(20);

                var today = await AddAsync(Today(skipEmpty: true));
                (today.Kind, today.ReportKey, today.What, today.ChoicesText, today.WhenText, today.CoversText, today.NextText, today.SkipEmpty)
                    .ShouldBe((ScheduledMailKind.Today, null, "Today", null, "Weekdays at 6:00 AM", null, "Thu, Dec 24 at 6:00 AM", true));
                (today.Frequency, today.Hour, today.Days).ShouldBe((MailFrequency.Daily, 6, MailDays.Weekdays));

                var failures = await AddAsync(Report("failures", set: x => (x.LeaseId, x.RouteId) = (b.LeaseId, b.RouteId)));
                (failures.What, failures.ChoicesText, failures.WhenText, failures.CoversText, failures.NextText)
                    .ShouldBe(("Failures", "Lease: Arroyo State · Route: Route A", "Weekly, Monday at 6:00 AM", "Covers the seven days before the day it is sent.", "Mon, Dec 28 at 6:00 AM"));

                var target = await AddAsync(Report("production-against-target", MailFrequency.Monthly, MailDays.None, x => x.Option = "net"));
                (target.ChoicesText, target.WhenText, target.CoversText, target.NextText)
                    .ShouldBe(("Net", "Monthly, on the 1st at 6:00 AM", "Covers last month.", "Fri, Jan 1 at 6:00 AM"));

                (await Service.GetAsync()).Scheduled.Select(x => x.Id).ShouldBe(new[] { today.Id, failures.Id, target.Id });

                // What is mailed stays; when it goes can be changed.
                var changed = await Service.UpdateAsync(failures.Id, When(MailFrequency.Daily, 5, MailDays.Every));
                (changed.What, changed.ChoicesText, changed.WhenText, changed.CoversText, changed.NextText)
                    .ShouldBe(("Failures", "Lease: Arroyo State · Route: Route A", "Every day at 5:00 AM", "Covers the day before it is sent.", "Thu, Dec 24 at 5:00 AM"));
                (await Service.UpdateAsync(today.Id, When(MailFrequency.Daily, 6, MailDays.Weekdays))).SkipEmpty.ShouldBeFalse();

                await Service.DeleteAsync(today.Id);
                (await Service.GetAsync()).Scheduled.Select(x => x.Id).ShouldBe(new[] { failures.Id, target.Id });
                (await CodeAsync(() => Service.CreateAsync(Report("production-against-target", MailFrequency.Monthly, MailDays.None, x => x.Option = "net"))))
                    .ShouldBe("WellStrap:ScheduledMail:Duplicate");
            });
        });
    }

    [Fact]
    public async Task Another_persons_mail_is_not_there()
    {
        var tenant = await TenantAsync("mm-others");
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var bob = await UserAsync("bob");
            var anns = await AsUserAsync(ann, () => Service.CreateAsync(Today()));
            await SendNowAsync(await Mails.GetAsync(anns.Id), 2);

            await AsUserAsync(bob, async () =>
            {
                var mine = await Service.GetAsync();
                mine.Scheduled.ShouldBeEmpty();
                mine.Sent.ShouldBeEmpty();
                await Should.ThrowAsync<EntityNotFoundException>(() => Service.UpdateAsync(anns.Id, When(MailFrequency.Daily, 7, MailDays.Every)));
                await Should.ThrowAsync<EntityNotFoundException>(() => Service.DeleteAsync(anns.Id));
                await Should.ThrowAsync<EntityNotFoundException>(() => Service.SendNowAsync(anns.Id));
            });

            await AsUserAsync(ann, async () =>
            {
                var mine = await Service.GetAsync();
                mine.Scheduled.Single().Id.ShouldBe(anns.Id);
                mine.Sent.Count.ShouldBe(1);
            });
            Sent.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Only_a_report_the_person_may_run_and_has_what_it_needs_can_be_scheduled()
    {
        var tenant = await TenantAsync("mm-reports");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var (hidden, _) = await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id);
            var ann = await UserAsync("ann");
            await AsUserAsync(ann, async () =>
            {
                (await CodeAsync(() => Service.CreateAsync(Report("no-such-report")))).ShouldBe("WellStrap:ScheduledMail:UnknownReport");
                (await CodeAsync(() => Service.CreateAsync(Report("")))).ShouldBe("WellStrap:ScheduledMail:ReportRequired");
                (await CodeAsync(() => Service.CreateAsync(Report("failures", set: x => x.Option = "no-such-choice")))).ShouldBe("WellStrap:ScheduledMail:UnknownReport");
                (await CodeAsync(() => Service.CreateAsync(Report("string-tally")))).ShouldBe("WellStrap:ScheduledMail:WellRequired");
                (await CodeAsync(() => Service.CreateAsync(Report("string-tally", set: x => x.WellId = well.Id)))).ShouldBe("WellStrap:ScheduledMail:WellRequired");

                using (Permissions.Deny(WellStrapPermissions.Reports))
                {
                    (await CodeAsync(() => Service.CreateAsync(Report("failures")))).ShouldBe("WellStrap:ScheduledMail:UnknownReport");
                    // Today is not a report.
                    await Service.CreateAsync(Today(7));
                }

                using (Permissions.Deny(WellStrapPermissions.Wells.Default))
                {
                    (await CodeAsync(() => Service.CreateAsync(Report("failures")))).ShouldBe("WellStrap:ScheduledMail:UnknownReport");
                }

                // A report about one well, with the well and the record it is about, as "Mail me this" sends them.
                var record = Guid.NewGuid();
                var tally = await Service.CreateAsync(Report("string-tally", MailFrequency.Daily, MailDays.Every, x => (x.WellId, x.RecordId) = (well.Id, record)));
                tally.ChoicesText.ShouldBe("Arroyo State # 1");

                // A choice the report does not take is not kept: Failures has nothing to do with a well.
                var failures = await Service.CreateAsync(Report("failures", set: x => (x.WellId, x.LeaseId) = (well.Id, b.LeaseId)));
                var stored = await StoredAsync(await Mails.GetAsync(failures.Id));
                (stored.WellId, stored.LeaseId).ShouldBe((null, (Guid?)b.LeaseId));
            });

            // Someone who cannot see a well cannot schedule a report about it.
            var cal = await UserAsync("cal");
            await LimitAsync(cal, (AccessKind.Route, b.RouteId));
            await AsUserAsync(cal, async () =>
                (await CodeAsync(() => Service.CreateAsync(Report("string-tally", set: x => (x.WellId, x.RecordId) = (hidden.Id, Guid.NewGuid()))))).ShouldBe("WellStrap:ScheduledMail:WellRequired"));
        });
    }

    [Fact]
    public async Task Send_now_sends_at_once_and_says_what_became_of_it()
    {
        var tenant = await TenantAsync("mm-now");
        using var clock = TestClock.At(Wednesday);
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            await AsUserAsync(ann, async () =>
            {
                var today = await Service.CreateAsync(Today());
                await SavedAsync();

                var sent = await Service.SendNowAsync(today.Id);

                (sent.What, sent.Outcome, sent.OutcomeText, sent.Note, sent.AtText).ShouldBe(("Today", MailOutcome.Sent, "Sent", "nothing to show", "Wed, Dec 23 · 9:30 AM"));
                Sent.Single().To.ShouldBe("ann@example.test");
                (await Service.GetAsync()).Sent.Single().Id.ShouldBe(sent.Id);

                Mail.Provider.Throws = new MailNotSentException(MailFaultKind.CouldNotReach, "refused");
                MailSendDto failed;
                using (TestClock.At(Wednesday.AddMinutes(1)))
                {
                    failed = await Service.SendNowAsync(today.Id);
                }

                (failed.Outcome, failed.OutcomeText, failed.Note).ShouldBe((MailOutcome.NotSent, "Not sent", "The mail service could not be reached."));
                // Newest first.
                (await Service.GetAsync()).Sent.Select(x => x.Id).ShouldBe(new[] { failed.Id, sent.Id });

                Mail.IsSetUp = false;
                (await CodeAsync(() => Service.SendNowAsync(today.Id))).ShouldBe("WellStrap:ScheduledMail:MailNotSetUp");
                (await Service.GetAsync()).MailIsSetUp.ShouldBeFalse();
                Mail.IsSetUp = true;
            });

            // In this unit of work, which has already read the tenant's settings and would not see a change made apart from it.
            await GetRequiredService<ScheduledMailSwitch>().SetAsync(false);
            await AsUserAsync(ann, async () =>
            {
                var mine = await Service.GetAsync();
                mine.SwitchIsOn.ShouldBeFalse();
                (await CodeAsync(() => Service.SendNowAsync(mine.Scheduled.Single().Id))).ShouldBe("WellStrap:ScheduledMail:SwitchedOff");
                // What is scheduled can still be looked after.
                await Service.UpdateAsync(mine.Scheduled.Single().Id, When(MailFrequency.Daily, 7, MailDays.Every));
            });
        });
    }

    [Fact]
    public async Task The_record_shows_thirty_days()
    {
        var tenant = await TenantAsync("mm-thirty");
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var mail = await AddAsync(ann, TodayMail(), madeDaysAgo: 40);
            foreach (var daysAgo in new[] { 31, 30, 29 })
            {
                await SendNowAsync(mail, 2 - daysAgo * 1440);
            }

            using (TestClock.At(After(2)))
            {
                (await AsUserAsync(ann, () => Service.GetAsync())).Sent.Count.ShouldBe(2);
            }
        });
    }

    [Fact]
    public async Task The_host_side_has_no_mail_of_its_own()
    {
        (await CodeAsync(() => Service.GetAsync())).ShouldBe("WellStrap:ScheduledMail:TenantOnly");
        (await CodeAsync(() => Service.CreateAsync(Today()))).ShouldBe("WellStrap:ScheduledMail:TenantOnly");
    }

    [Fact]
    public async Task Deleting_a_person_removes_what_they_scheduled_and_keeps_the_record()
    {
        var tenant = await TenantAsync("mm-deleted");
        var kept = Guid.Empty;
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var bob = await UserAsync("bob");
            var anns = await AddAsync(ann, TodayMail());
            var bobs = await AddAsync(bob, TodayMail());
            await SendNowAsync(anns, 2);

            var users = GetRequiredService<IdentityUserManager>();
            (await users.DeleteAsync(await users.GetByIdAsync(ann))).Succeeded.ShouldBeTrue();
            kept = bobs.Id;
        });

        // What follows from a deletion is done as the work it was part of ends.
        await InTenantAsync(tenant, async () =>
        {
            (await Mails.GetListAsync()).Select(x => x.Id).ShouldBe(new[] { kept });
            (await RecordAsync()).Count.ShouldBe(1);
        });
    }
}

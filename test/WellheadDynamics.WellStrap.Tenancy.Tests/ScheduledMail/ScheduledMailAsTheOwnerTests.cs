using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.JobCosts;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>A scheduled mail is worked out as its owner: what they may see and do decides what it carries.</summary>
public class ScheduledMailAsTheOwnerTests : ScheduledMailTestBase
{
    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd");
    private static string Long(DateOnly date) => date.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private record Field(Basics B, Well Mine, Well Theirs);

    /// <summary>A well on each lease and route. Each failed yesterday (rods, wear) and twenty days ago, and is down since two days ago.</summary>
    private async Task<Field> SeedFieldAsync(decimal cost = 0)
    {
        var b = await SeedBasicsAsync();
        var mine = (await AddWellAsync(b, "1")).well;
        var theirs = (await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id)).well;
        foreach (var well in new[] { mine, theirs })
        {
            await FailAsync(well, 1, "Rods", "Wear");
            await FailAsync(well, 20, "Rods", "Wear");
            await Events.CreateAsync(well, new WellEventValues(WellEventCategory.Surface, "Down", DownFrom: Slot.AddDays(-2)));
        }

        if (cost > 0)
        {
            var job = await Events.CreateAsync(mine, new WellEventValues(
                WellEventCategory.Subsurface, "Costly", WorkStarted: Day(1), WhatFailedId: await ItemAsync(ListKind.FailedItem, "Pump"), FailureCauseId: await ItemAsync(ListKind.FailureCause, "Wear")));
            var item = (await GetRequiredService<IJobCostListsAppService>().GetExpenseItemsAsync(true)).Items.First().Id;
            var logged = await Events.SetDayAsync(job, null, Day(1), 8, null);
            await GetRequiredService<JobCostManager>().AddAsync(job, logged.Id, new CostValues(item, cost));
        }

        return new Field(b, mine, theirs);
    }

    [Fact]
    public async Task A_report_mail_covers_the_day_before_and_its_button_carries_the_choices()
    {
        var tenant = await TenantAsync("smo-report");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            var mail = await AddAsync(await UserAsync("ann"), ReportMail("failures", ReportChoices.None with { LeaseId = f.B.LeaseId }));

            (await RunAsync(2)).ShouldBe(1);

            var message = Sent.Single();
            message.Subject.ShouldBe($"Failures, {Long(Day(1))} · smo-report");
            message.Text.ShouldContain($"{Long(Day(1))} · Lease: Arroyo State");
            message.Text.ShouldContain("What failed: Rods\nWear | 1 | 1 |  | ");
            message.Text.ShouldContain($"reports/failures?from={Iso(Day(1))}&to={Iso(Day(1))}&leaseId={f.B.LeaseId:D}&run=1");
            var sent = (await RecordAsync()).Single();
            (sent.ScheduledMailId, sent.What, sent.Outcome, sent.Note).ShouldBe((mail.Id, "Failures", MailOutcome.Sent, "1 line"));
        });
    }

    [Fact]
    public async Task A_person_limited_to_one_route_is_mailed_only_that_routes_wells()
    {
        var tenant = await TenantAsync("smo-route");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            var ann = await UserAsync("ann");
            var all = await UserAsync("all");
            await LimitAsync(ann, (AccessKind.Route, f.B.RouteId));
            foreach (var user in new[] { ann, all })
            {
                await AddAsync(user, TodayMail());
                await AddAsync(user, ReportMail("failure-frequency"));
            }

            (await RunAsync(2)).ShouldBe(4);

            foreach (var message in Sent.Where(x => x.To == "ann@example.test"))
            {
                message.Text.ShouldContain("Arroyo State # 1");
                message.Text.ShouldNotContain("Bluff Unit");
                message.Html.ShouldNotContain("Bluff Unit");
            }

            Sent.Single(x => x.To == "ann@example.test" && x.Subject.StartsWith("Today")).Subject.ShouldEndWith("across 1 well");
            foreach (var message in Sent.Where(x => x.To == "all@example.test"))
            {
                message.Text.ShouldContain("Arroyo State # 1");
                message.Text.ShouldContain("Bluff Unit # 1");
            }

            Sent.Single(x => x.To == "all@example.test" && x.Subject.StartsWith("Today")).Subject.ShouldEndWith("across 2 wells");
        });
    }

    [Fact]
    public async Task What_a_person_may_not_see_is_not_in_their_mail()
    {
        var tenant = await TenantAsync("smo-costs");
        await InTenantAsync(tenant, async () =>
        {
            await SeedFieldAsync(cost: 1000);
            var mail = await AddAsync(await UserAsync("ann"), ReportMail("failures"));

            await SendNowAsync(mail, 2);
            Sent.Single().Text.ShouldContain("1,000.00");

            using (Permissions.Deny(WellStrapPermissions.JobCosts.Default, WellStrapPermissions.JobCosts.Edit))
            {
                await SendNowAsync(mail, 3);
            }

            Sent.Last().Text.ShouldContain("What failed: Pump");
            Sent.Last().Text.ShouldNotContain("1,000.00");
            Sent.Last().Html.ShouldNotContain("1,000.00");
        });
    }

    [Fact]
    public async Task A_mail_its_owner_may_no_longer_have_is_not_sent_and_says_why()
    {
        var tenant = await TenantAsync("smo-refused");
        await InTenantAsync(tenant, async () =>
        {
            await SeedFieldAsync();
            var ann = await UserAsync("ann");
            var report = await AddAsync(ann, ReportMail("failures"));
            var today = await AddAsync(ann, TodayMail());
            var gone = await AddAsync(ann, ReportMail("a-report-since-removed"));
            var lease = await AddAsync(ann, ReportMail("failures", ReportChoices.None with { LeaseId = Guid.NewGuid() }));
            var well = await AddAsync(ann, ReportMail("string-tally", ReportChoices.None with { WellId = Guid.NewGuid(), RecordId = Guid.NewGuid() }));
            var option = await AddAsync(ann, ReportMail("failures", ReportChoices.None with { Option = "no-such-choice" }));

            using (Permissions.Deny(WellStrapPermissions.Reports, WellStrapPermissions.Wells.Default, WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default))
            {
                (await RunAsync(2)).ShouldBe(0);
            }

            Sent.ShouldBeEmpty();
            var record = await RecordAsync();
            record.ShouldAllBe(x => x.Outcome == MailOutcome.NotSent);
            record.Single(x => x.ScheduledMailId == report.Id).Note.ShouldBe("You may no longer run this report.");
            record.Single(x => x.ScheduledMailId == today.Id).Note.ShouldBe("You may no longer see anything Today shows.");
            (await StoredAsync(report)).RetryOf.ShouldBeNull();

            // The next morning, with the permissions back: what can go goes, and the rest say what is wrong with them.
            (await RunAsync(1442)).ShouldBe(2);
            record = (await RecordAsync()).Where(x => x.Slot == Slot.AddDays(1)).ToList();
            record.Single(x => x.ScheduledMailId == report.Id).Outcome.ShouldBe(MailOutcome.Sent);
            record.Single(x => x.ScheduledMailId == today.Id).Outcome.ShouldBe(MailOutcome.Sent);
            (record.Single(x => x.ScheduledMailId == gone.Id).What, record.Single(x => x.ScheduledMailId == gone.Id).Note)
                .ShouldBe(("a-report-since-removed", "This report is no longer there."));
            record.Single(x => x.ScheduledMailId == lease.Id).Note.ShouldBe("Something it was narrowed to is no longer there. Change or delete it in My mail.");
            record.Single(x => x.ScheduledMailId == well.Id).Note.ShouldBe("The well it was about is no longer there, or you may no longer see it.");
            record.Single(x => x.ScheduledMailId == option.Id).Note.ShouldBe("It can no longer be run with the choices it was scheduled with.");
        });
    }
}

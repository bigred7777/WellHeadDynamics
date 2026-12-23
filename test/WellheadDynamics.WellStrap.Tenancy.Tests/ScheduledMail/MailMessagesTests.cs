using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Today;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>The two messages, word for word, in both forms.</summary>
public class MailMessagesTests
{
    private const string Site = "https://caprock.app.example.com/app/";
    private const string MyMail = "https://caprock.app.example.com/app/my-mail";
    private const string ReportAddress = "https://caprock.app.example.com/app/reports/failures?from=2026-12-14&to=2026-12-20&run=1";

    private static TodayLineDto Line(string name, string? what, string detail, bool marked = false) => new() { Name = name, What = what, Detail = detail, Marked = marked };

    private static TodayCardDto Card(string key, int count, int more = 0, params TodayLineDto[] lines) =>
        new() { Key = key, Count = count, More = more, Lines = lines.ToList(), From = new DateOnly(2026, 12, 16), To = new DateOnly(2026, 12, 22) };

    private static TodayDto Today(int wells, params TodayCardDto[] cards) => new()
    {
        Date = new DateOnly(2026, 12, 23), WorkedOutAtText = "6:02 AM CST", Wells = wells, Things = cards.Sum(x => x.Count),
        Limits = new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 90, PercentUnderTarget = 20 }, Cards = cards.ToList()
    };

    private static TodayDto Busy() => Today(212,
        Card("down-now", 6, 1, Line("Mesa Verde Unit # 5", "Rod part", "12.4 days", marked: true), Line("Cottonwood Draw # 12", "Stuck pump", "3.5 days")),
        Card("no-gauge", 4, 0, Line("Mesa Verde Central", "Tank 2, Tank 3", "2 tanks")),
        Card("tests-overdue", 9, 7, Line("Cottonwood Draw # 4", null, "never tested")),
        Card("under-target", 3, 0, Line("Juniper Flat # 2", null, "31% under")),
        Card("units-due", 3, 2, Line("Juniper Flat # 9", null, "due Dec 1")),
        Card("failed-again", 0));

    [Fact]
    public void Today_says_how_much_there_is_in_its_subject()
    {
        var mail = MailMessages.Today(Busy(), "Caprock Ridge Energy", Site, MyMail);

        mail.Subject.ShouldBe("Today at Caprock Ridge Energy: 25 things across 212 wells");
        mail.Summary.ShouldBe("25 things across 212 wells");
        mail.IsEmpty.ShouldBeFalse();

        var one = MailMessages.Today(Today(1, Card("down-now", 1, 0, Line("Mesa # 1", null, "0.4 days"))), "Caprock", Site, MyMail);
        one.Subject.ShouldBe("Today at Caprock: 1 thing across 1 well");

        var none = MailMessages.Today(Today(212, Card("down-now", 0), Card("no-gauge", 0)), "Caprock", Site, MyMail);
        none.Subject.ShouldBe("Today at Caprock: nothing to show");
        none.Summary.ShouldBe("nothing to show");
        none.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Today_in_plain_text_carries_every_card_the_person_has()
    {
        var mail = MailMessages.Today(Busy(), "Caprock Ridge Energy", Site, MyMail);

        mail.Text.ShouldBe(string.Join("\n",
            "Wednesday, December 23, 2026 · worked out at 6:02 AM CST",
            "",
            "6 Down now",
            "Wells that are down, longest first.",
            "  Mesa Verde Unit # 5 · Rod part: 12.4 days (over 7 days)",
            "  Cottonwood Draw # 12 · Stuck pump: 3.5 days",
            "  and 1 more",
            "",
            "4 No gauge yesterday",
            "Tanks and meters in use with no entry for Dec 22.",
            "  Mesa Verde Central · Tank 2, Tank 3: 2 tanks",
            "",
            "9 Well tests overdue",
            "Producing wells not tested in 90 days, or never.",
            "  Cottonwood Draw # 4: never tested",
            "  and 7 more",
            "",
            "3 Under target",
            "Oil over the last seven days more than 20% below target.",
            "  Juniper Flat # 2: 31% under",
            "",
            "3 Pumping units due",
            "Units due an inspection, most overdue first.",
            "  Juniper Flat # 9: due Dec 1",
            "  and 2 more",
            "",
            "0 Failed again",
            "Wells that failed in the last 30 days within 90 days of the time before.",
            "  Nothing to show.",
            "",
            "Open Today in WellStrap: https://caprock.app.example.com/app/",
            "",
            "Caprock Ridge Energy · sent by WellStrap because you scheduled it.",
            "Change or stop it in My mail: https://caprock.app.example.com/app/my-mail"));
    }

    [Fact]
    public void Today_in_HTML_has_the_same_facts_and_only_the_cards_given()
    {
        var mail = MailMessages.Today(Today(40, Card("down-now", 2, 1, Line("Mesa Verde Unit # 5", "Rod part", "12.4 days", marked: true))), "Caprock", Site, MyMail);

        mail.Html.ShouldStartWith("<!doctype html>");
        mail.Html.ShouldContain("Wednesday, December 23, 2026");
        mail.Html.ShouldContain("worked out at 6:02 AM CST");
        mail.Html.ShouldContain(">Down now<");
        mail.Html.ShouldContain("Wells that are down, longest first.");
        mail.Html.ShouldContain("Mesa Verde Unit # 5 · Rod part");
        mail.Html.ShouldContain(">over 7 days<");
        mail.Html.ShouldContain("12.4 days");
        mail.Html.ShouldContain("and 1 more");
        mail.Html.ShouldContain($"<a href=\"{Site}\"");
        mail.Html.ShouldContain("Open Today in WellStrap");
        mail.Html.ShouldContain($"<a href=\"{MyMail}\"");
        mail.Html.ShouldContain("sent by WellStrap because you scheduled it.");
        mail.Html.ShouldNotContain("No gauge yesterday");
        mail.Html.ShouldNotContain("Nothing to show.");
        // Mail programs drop style sheets and scripts.
        mail.Html.ShouldNotContain("<style");
        mail.Html.ShouldNotContain("<script");
        mail.Html.ShouldNotContain("class=");
    }

    private static ReportColumnDto Column(string label, ColumnType type = ColumnType.Text, int decimals = 0, bool total = false) =>
        new() { Key = label.ToLowerInvariant(), Label = label, Type = type, Decimals = decimals, Total = total };

    private static ReportResultDto Failures(ReportDates dates = ReportDates.Range, int shown = 2, int rows = 2) => new()
    {
        Info = new ReportInfoDto
        {
            Key = "failures", Title = "Failures", GroupLabel = null,
            Columns = { Column("What failed"), Column("Last"), Column("Failures", ColumnType.Integer, total: true), Column("Days down", ColumnType.Number, 1, total: true), Column("Month", ColumnType.Month), Column("Again") }
        },
        RanAtText = "Dec 21, 2026 6:01 AM CST", Dates = dates,
        From = dates == ReportDates.None ? null : new DateOnly(2026, 12, 14), To = dates == ReportDates.None ? null : new DateOnly(2026, 12, 20),
        FiltersText = dates == ReportDates.None ? "Route: North Loop" : "Dec 14 to Dec 20, 2026 · Route: North Loop",
        Groups =
        {
            new ReportGroupDto
            {
                Rows =
                {
                    new ReportRowDto { Cells = new object?[] { "Rods", new DateOnly(2026, 12, 15), 1234, 2.5m, new DateOnly(2026, 12, 1), true } },
                    new ReportRowDto { Cells = new object?[] { "Pump", null, 2, null, null, false }, Note = "est." }
                }
            }
        },
        Totals = new object?[] { null, null, 1236, 2.5m, null, null }, RowCount = rows, ShownCount = shown, CutOff = rows > shown
    };

    [Theory]
    [InlineData(ReportDates.Range, "2026-12-14", "2026-12-20", "Failures, Dec 14 to Dec 20, 2026 · Caprock")]
    [InlineData(ReportDates.Range, "2026-12-20", "2026-12-20", "Failures, Dec 20, 2026 · Caprock")]
    [InlineData(ReportDates.Day, "2026-12-20", "2026-12-20", "Failures, Dec 20, 2026 · Caprock")]
    [InlineData(ReportDates.AsOf, "2026-12-21", "2026-12-21", "Failures, as of Dec 21, 2026 · Caprock")]
    [InlineData(ReportDates.MonthRange, "2026-11-01", "2026-11-30", "Failures, Nov 2026 · Caprock")]
    [InlineData(ReportDates.None, null, null, "Failures · Caprock")]
    public void A_report_names_itself_its_dates_and_the_organization(ReportDates dates, string? from, string? to, string subject)
    {
        var result = Failures(dates);
        result.From = from == null ? null : DateOnly.Parse(from);
        result.To = to == null ? null : DateOnly.Parse(to);

        MailMessages.Report(result, "Caprock", ReportAddress, MyMail).Subject.ShouldBe(subject);
    }

    [Fact]
    public void A_report_in_plain_text_has_its_lines_and_totals()
    {
        var mail = MailMessages.Report(Failures(), "Caprock Ridge Energy", ReportAddress, MyMail);

        mail.Summary.ShouldBe("2 lines");
        mail.IsEmpty.ShouldBeFalse();
        mail.Text.ShouldBe(string.Join("\n",
            "Failures",
            "Dec 14 to Dec 20, 2026 · Route: North Loop",
            "2 lines · run Dec 21, 2026 6:01 AM CST",
            "",
            "What failed | Last | Failures | Days down | Month | Again",
            "Rods | Dec 15, 2026 | 1,234 | 2.5 | Dec 2026 | Yes",
            "Pump |  | 2 |  |  | No (est.)",
            "Total |  | 1,236 | 2.5 |  | ",
            "",
            $"Open the full report in WellStrap: {ReportAddress}",
            "",
            "Caprock Ridge Energy · sent by WellStrap because you scheduled it.",
            $"Change or stop it in My mail: {MyMail}"));
    }

    [Fact]
    public void A_report_past_fifty_lines_says_how_many_more_and_totals_them_all()
    {
        var mail = MailMessages.Report(Failures(shown: 50, rows: 73), "Caprock", ReportAddress, MyMail);

        mail.Summary.ShouldBe("73 lines");
        mail.Text.ShouldContain("73 lines · run");
        mail.Text.ShouldContain("and 23 more lines\nTotal |  | 1,236");
        mail.Html.ShouldContain("and 23 more lines");
        MailMessages.Report(Failures(shown: 50, rows: 51), "Caprock", ReportAddress, MyMail).Text.ShouldContain("and 1 more line\n");
        MailMessages.Report(Failures(shown: 1, rows: 1), "Caprock", ReportAddress, MyMail).Summary.ShouldBe("1 line");
    }

    [Fact]
    public void A_report_with_groups_heads_each_and_one_with_nothing_says_so()
    {
        var grouped = Failures();
        grouped.Info.GroupLabel = "Lease";
        grouped.Groups[0].Heading = "Arroyo State";
        grouped.Groups[0].Subtotals = new object?[] { null, null, 1236, 2.5m, null, null };
        var mail = MailMessages.Report(grouped, "Caprock", ReportAddress, MyMail);
        mail.Text.ShouldContain("\nLease: Arroyo State\nRods | ");
        mail.Text.ShouldContain("\nSubtotal |  | 1,236 | 2.5 |  | \nTotal |");
        mail.Html.ShouldContain("Arroyo State");

        var empty = Failures(shown: 0, rows: 0);
        empty.Groups.Clear();
        empty.Totals = null;
        var none = MailMessages.Report(empty, "Caprock", ReportAddress, MyMail);
        none.Summary.ShouldBe("No lines");
        none.IsEmpty.ShouldBeTrue();
        none.Text.ShouldContain("\nNo lines.\n");
        none.Text.ShouldNotContain("Total");
        none.Html.ShouldContain("No lines.");
    }

    [Fact]
    public void A_report_in_HTML_is_a_table_with_a_button_to_the_full_report()
    {
        var result = Failures();
        result.Notes.Add("1 well has no interest entered.");
        var mail = MailMessages.Report(result, "Caprock", ReportAddress, MyMail);

        mail.Html.ShouldContain(">What failed</th>");
        mail.Html.ShouldContain(">Rods</td>");
        mail.Html.ShouldContain(">1,234</td>");
        mail.Html.ShouldContain(">Dec 15, 2026</td>");
        mail.Html.ShouldContain(">Total</td>");
        mail.Html.ShouldContain("1 well has no interest entered.");
        mail.Html.ShouldContain("href=\"https://caprock.app.example.com/app/reports/failures?from=2026-12-14&amp;to=2026-12-20&amp;run=1\"");
        mail.Html.ShouldContain("Open the full report in WellStrap");
        mail.Html.ShouldContain($"<a href=\"{MyMail}\"");
        mail.Text.ShouldContain("1 well has no interest entered.");
    }

    [Fact]
    public void Names_are_encoded_in_HTML_and_plain_in_text()
    {
        const string bad = "<script>alert(1)</script> & Sons";
        var today = MailMessages.Today(Today(1, Card("down-now", 1, 0, Line(bad, bad, bad))), bad, Site, MyMail);
        var failures = Failures();
        failures.Info.Title = bad;
        failures.FiltersText = bad;
        failures.Groups[0].Rows[0].Cells[0] = bad;
        failures.Groups[0].Rows[0].Note = bad;
        failures.Notes.Add(bad);
        var report = MailMessages.Report(failures, bad, ReportAddress, MyMail);

        foreach (var mail in new[] { today, report })
        {
            mail.Html.ShouldNotContain("<script>");
            mail.Html.ShouldContain("&lt;script&gt;alert(1)&lt;/script&gt; &amp; Sons");
            mail.Text.ShouldContain(bad);
            mail.Text.ShouldNotContain("&lt;");
            mail.Subject.ShouldContain(bad);
        }
    }

    [Fact]
    public void An_address_names_the_tenants_own_host()
    {
        TenantAddress.Root("https://app.example.com", "{0}.app.example.com", "caprock").ShouldBe("https://caprock.app.example.com/app/");
        TenantAddress.Root("http://localhost:44355/", "{0}.dev.localhost:44355", "caprock").ShouldBe("http://caprock.dev.localhost:44355/app/");
        // A site with no tenant hosts has the one address.
        TenantAddress.Root("https://app.example.com", null, "caprock").ShouldBe("https://app.example.com/app/");

        var lease = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var choices = new RunReportDto { Key = "failures", LeaseId = lease, Option = "open & shut" };
        TenantAddress.Report("https://caprock.app.example.com/app/", choices, ReportDates.Range, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20))
            .ShouldBe($"https://caprock.app.example.com/app/reports/failures?from=2026-12-14&to=2026-12-20&leaseId={lease:D}&option=open%20%26%20shut&run=1");
        TenantAddress.Report("https://caprock.app.example.com/app/", new RunReportDto { Key = "well-list" }, ReportDates.None, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21))
            .ShouldBe("https://caprock.app.example.com/app/reports/well-list?run=1");
        TenantAddress.Report("https://caprock.app.example.com/app/", new RunReportDto { Key = "down-wells" }, ReportDates.AsOf, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21))
            .ShouldBe("https://caprock.app.example.com/app/reports/down-wells?to=2026-12-21&run=1");
        TenantAddress.Report("https://caprock.app.example.com/app/", new RunReportDto { Key = "monthly" }, ReportDates.MonthRange, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))
            .ShouldBe("https://caprock.app.example.com/app/reports/monthly?from=2026-11-01&to=2026-11-01&run=1");
        TenantAddress.MyMail("https://caprock.app.example.com/app/").ShouldBe("https://caprock.app.example.com/app/my-mail");
    }
}

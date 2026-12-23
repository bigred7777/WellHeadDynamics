using System;
using Shouldly;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.ScheduledMail;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>The days a report covers when it is mailed: the period just ended, by how often it goes.</summary>
public class ReportPeriodTests
{
    private static DateOnly D(int month, int day, int year = 2026) => new(year, month, day);

    [Theory]
    // A range: yesterday; the seven days to yesterday; last month.
    [InlineData(ReportDates.Range, MailFrequency.Daily, "2026-12-21", "2026-12-20", "2026-12-20")]
    [InlineData(ReportDates.Range, MailFrequency.Weekly, "2026-12-21", "2026-12-14", "2026-12-20")]
    [InlineData(ReportDates.Range, MailFrequency.Monthly, "2027-01-01", "2026-12-01", "2026-12-31")]
    [InlineData(ReportDates.Range, MailFrequency.Monthly, "2026-03-01", "2026-02-01", "2026-02-28")]
    // One day's figures: yesterday's, however often.
    [InlineData(ReportDates.Day, MailFrequency.Daily, "2026-12-21", "2026-12-20", "2026-12-20")]
    [InlineData(ReportDates.Day, MailFrequency.Weekly, "2026-12-21", "2026-12-20", "2026-12-20")]
    // As things stand on the day it is sent.
    [InlineData(ReportDates.AsOf, MailFrequency.Daily, "2026-12-21", "2026-12-21", "2026-12-21")]
    [InlineData(ReportDates.AsOf, MailFrequency.Monthly, "2027-01-01", "2027-01-01", "2027-01-01")]
    [InlineData(ReportDates.None, MailFrequency.Weekly, "2026-12-21", "2026-12-21", "2026-12-21")]
    // Whole months: the month yesterday was in.
    [InlineData(ReportDates.MonthRange, MailFrequency.Daily, "2026-12-21", "2026-12-01", "2026-12-31")]
    [InlineData(ReportDates.MonthRange, MailFrequency.Daily, "2027-01-01", "2026-12-01", "2026-12-31")]
    [InlineData(ReportDates.MonthRange, MailFrequency.Monthly, "2027-01-01", "2026-12-01", "2026-12-31")]
    public void A_mailed_report_covers_the_period_just_ended(ReportDates dates, MailFrequency frequency, string sentOn, string from, string to)
    {
        ReportPeriod.For(dates, frequency, DateOnly.Parse(sentOn)).ShouldBe((DateOnly.Parse(from), DateOnly.Parse(to)));
    }

    [Theory]
    [InlineData(ReportDates.Range, MailFrequency.Daily, "Covers the day before it is sent.")]
    [InlineData(ReportDates.Range, MailFrequency.Weekly, "Covers the seven days before the day it is sent.")]
    [InlineData(ReportDates.Range, MailFrequency.Monthly, "Covers last month.")]
    [InlineData(ReportDates.Day, MailFrequency.Weekly, "Covers the day before it is sent.")]
    [InlineData(ReportDates.AsOf, MailFrequency.Daily, "As things stand on the day it is sent.")]
    [InlineData(ReportDates.None, MailFrequency.Daily, "As things stand when it is sent.")]
    [InlineData(ReportDates.MonthRange, MailFrequency.Daily, "Covers the month the day before falls in.")]
    [InlineData(ReportDates.MonthRange, MailFrequency.Monthly, "Covers last month.")]
    public void It_says_what_it_covers(ReportDates dates, MailFrequency frequency, string words)
    {
        ReportPeriod.InWords(dates, frequency).ShouldBe(words);
    }
}

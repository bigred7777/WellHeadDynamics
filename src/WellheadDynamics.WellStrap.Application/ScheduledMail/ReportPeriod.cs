using System;
using WellheadDynamics.WellStrap.Reports;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// The days a report covers when it is mailed. A schedule keeps a report's choices and not its dates:
/// each message covers the period that has just ended, by the kind of dates the report takes and how
/// often it goes.
/// </summary>
public static class ReportPeriod
{
    public static (DateOnly From, DateOnly To) For(ReportDates dates, MailFrequency frequency, DateOnly sentOn)
    {
        var yesterday = sentOn.AddDays(-1);
        switch (dates)
        {
            case ReportDates.Range when frequency == MailFrequency.Weekly:
                return (sentOn.AddDays(-7), yesterday);
            case ReportDates.Range when frequency == MailFrequency.Monthly:
            case ReportDates.MonthRange:
                // Sent on the 1st, the month yesterday was in is last month.
                var first = new DateOnly(yesterday.Year, yesterday.Month, 1);
                return (first, first.AddMonths(1).AddDays(-1));
            case ReportDates.Range:
            case ReportDates.Day:
                return (yesterday, yesterday);
            default:
                return (sentOn, sentOn);
        }
    }

    public static string InWords(ReportDates dates, MailFrequency frequency) => dates switch
    {
        ReportDates.Range when frequency == MailFrequency.Weekly => "Covers the seven days before the day it is sent.",
        ReportDates.Range when frequency == MailFrequency.Monthly => "Covers last month.",
        ReportDates.MonthRange when frequency == MailFrequency.Monthly => "Covers last month.",
        ReportDates.MonthRange => "Covers the month the day before falls in.",
        ReportDates.Range or ReportDates.Day => "Covers the day before it is sent.",
        ReportDates.AsOf => "As things stand on the day it is sent.",
        _ => "As things stand when it is sent."
    };
}

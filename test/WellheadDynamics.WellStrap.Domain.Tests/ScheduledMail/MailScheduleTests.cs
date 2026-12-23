using System;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>When a scheduled mail is due, on the tenant's own clock.</summary>
public class MailScheduleTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static DateTime At(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);

    private static readonly MailSchedule Weekdays6 = new(MailFrequency.Daily, 6, MailDays.Weekdays);
    private static readonly MailSchedule Monday6 = new(MailFrequency.Weekly, 6, MailDays.Monday);
    private static readonly MailSchedule First6 = new(MailFrequency.Monthly, 6, MailDays.None);

    // December 2026: the 18th is a Friday, the 21st a Monday.
    [Fact]
    public void A_weekday_mail_is_last_due_on_the_latest_weekday_at_its_hour()
    {
        Weekdays6.LatestSlot(At(2026, 12, 19, 9), Chicago).ShouldBe(At(2026, 12, 18, 6));
        Weekdays6.LatestSlot(At(2026, 12, 20, 23, 59), Chicago).ShouldBe(At(2026, 12, 18, 6));
        Weekdays6.LatestSlot(At(2026, 12, 21, 5, 59), Chicago).ShouldBe(At(2026, 12, 18, 6));
        Weekdays6.LatestSlot(At(2026, 12, 21, 6), Chicago).ShouldBe(At(2026, 12, 21, 6));
        Weekdays6.LatestSlot(At(2026, 12, 21, 18), Chicago).ShouldBe(At(2026, 12, 21, 6));
    }

    [Fact]
    public void A_weekly_mail_is_due_on_its_day_and_a_monthly_one_on_the_first()
    {
        Monday6.LatestSlot(At(2026, 12, 23, 12), Chicago).ShouldBe(At(2026, 12, 21, 6));
        Monday6.LatestSlot(At(2026, 12, 21, 5, 59), Chicago).ShouldBe(At(2026, 12, 14, 6));
        First6.LatestSlot(At(2026, 12, 23, 12), Chicago).ShouldBe(At(2026, 12, 1, 6));
        First6.LatestSlot(At(2027, 1, 1, 5, 59), Chicago).ShouldBe(At(2026, 12, 1, 6));
        First6.LatestSlot(At(2027, 1, 1, 6), Chicago).ShouldBe(At(2027, 1, 1, 6));
    }

    [Fact]
    public void The_next_time_is_the_first_one_after_now()
    {
        Weekdays6.NextSlot(At(2026, 12, 18, 6), Chicago).ShouldBe(At(2026, 12, 21, 6));
        Weekdays6.NextSlot(At(2026, 12, 18, 5, 59), Chicago).ShouldBe(At(2026, 12, 18, 6));
        Monday6.NextSlot(At(2026, 12, 23, 12), Chicago).ShouldBe(At(2026, 12, 28, 6));
        First6.NextSlot(At(2026, 12, 23, 12), Chicago).ShouldBe(At(2027, 1, 1, 6));
        new MailSchedule(MailFrequency.Daily, 0, MailDays.Every).NextSlot(At(2026, 12, 31, 0), Chicago).ShouldBe(At(2027, 1, 1, 0));
    }

    [Fact]
    public void A_daily_mail_on_no_day_is_never_due()
    {
        var never = new MailSchedule(MailFrequency.Daily, 6, MailDays.None);

        never.LatestSlot(At(2026, 12, 23, 12), Chicago).ShouldBeNull();
        never.NextSlot(At(2026, 12, 23, 12), Chicago).ShouldBeNull();
    }

    /// <summary>On March 8, 2026 the clock in Chicago goes from 1:59 to 3:00: there is no 2 AM.</summary>
    [Fact]
    public void An_hour_the_clock_skips_is_due_at_the_next_hour()
    {
        var two = new MailSchedule(MailFrequency.Daily, 2, MailDays.Every);

        two.LatestSlot(At(2026, 3, 8, 1, 59), Chicago).ShouldBe(At(2026, 3, 7, 2));
        two.LatestSlot(At(2026, 3, 8, 3), Chicago).ShouldBe(At(2026, 3, 8, 3));
        two.NextSlot(At(2026, 3, 7, 12), Chicago).ShouldBe(At(2026, 3, 8, 3));
        two.LatestSlot(At(2026, 3, 9, 2), Chicago).ShouldBe(At(2026, 3, 9, 2));
    }

    /// <summary>On November 1, 2026 the clock in Chicago shows 1:00 to 1:59 twice. The mail is one slot.</summary>
    [Fact]
    public void An_hour_the_clock_repeats_is_one_slot()
    {
        var one = new MailSchedule(MailFrequency.Daily, 1, MailDays.Every);

        one.LatestSlot(At(2026, 11, 1, 1, 0), Chicago).ShouldBe(At(2026, 11, 1, 1));
        one.LatestSlot(At(2026, 11, 1, 1, 30), Chicago).ShouldBe(At(2026, 11, 1, 1));
        one.LatestSlot(At(2026, 11, 1, 2, 30), Chicago).ShouldBe(At(2026, 11, 1, 1));
        one.NextSlot(At(2026, 11, 1, 1, 30), Chicago).ShouldBe(At(2026, 11, 2, 1));
    }

    [Theory]
    [InlineData(MailFrequency.Daily, 6, MailDays.Weekdays, "Weekdays at 6:00 AM")]
    [InlineData(MailFrequency.Daily, 5, MailDays.Every, "Every day at 5:00 AM")]
    [InlineData(MailFrequency.Daily, 0, MailDays.Monday | MailDays.Wednesday | MailDays.Friday, "Mon, Wed and Fri at 12:00 AM")]
    [InlineData(MailFrequency.Daily, 12, MailDays.Saturday | MailDays.Sunday, "Sat and Sun at 12:00 PM")]
    [InlineData(MailFrequency.Daily, 23, MailDays.Tuesday, "Tue at 11:00 PM")]
    [InlineData(MailFrequency.Weekly, 6, MailDays.Monday, "Weekly, Monday at 6:00 AM")]
    [InlineData(MailFrequency.Monthly, 13, MailDays.None, "Monthly, on the 1st at 1:00 PM")]
    public void A_schedule_reads_as_words(MailFrequency frequency, int hour, MailDays days, string words)
    {
        new MailSchedule(frequency, hour, days).InWords().ShouldBe(words);
    }

    [Theory]
    [InlineData(MailFrequency.Daily, 6, MailDays.Weekdays, null)]
    [InlineData(MailFrequency.Daily, 24, MailDays.Weekdays, "HourOutOfRange")]
    [InlineData(MailFrequency.Daily, -1, MailDays.Weekdays, "HourOutOfRange")]
    [InlineData(MailFrequency.Daily, 6, MailDays.None, "NoDay")]
    [InlineData(MailFrequency.Weekly, 6, MailDays.None, "NoDay")]
    [InlineData(MailFrequency.Weekly, 6, MailDays.Monday | MailDays.Tuesday, "OneDay")]
    [InlineData(MailFrequency.Weekly, 6, MailDays.Sunday, null)]
    [InlineData(MailFrequency.Monthly, 6, MailDays.None, null)]
    public void A_schedule_says_what_is_wrong_with_it(MailFrequency frequency, int hour, MailDays days, string? wrong)
    {
        new MailSchedule(frequency, hour, days).Problem().ShouldBe(wrong);
    }
}

using System;
using System.Linq;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Production;

public class InterestRulesTests
{
    private static readonly Interests First = new(0.875m, 0.7175m, 0.7175m);
    private static readonly Interests Second = new(0.75m, 0.615m, 0.615m);
    private static readonly DateOnly Mar2 = new(2024, 3, 2);
    private static readonly DateOnly Sep1 = new(2026, 9, 1);

    // Given newest first on purpose: the rules do not rely on the order they are handed.
    private static readonly InterestEntry[] Entries = { new(Sep1, Second), new(Mar2, First) };

    [Fact]
    public void The_interests_on_a_day_are_those_of_the_latest_entry_on_or_before_it()
    {
        InterestRules.On(Entries, Mar2.AddDays(-1)).ShouldBe(InterestRules.None);
        InterestRules.On(Entries, Mar2).ShouldBe(First);
        InterestRules.On(Entries, Sep1.AddDays(-1)).ShouldBe(First);
        InterestRules.On(Entries, Sep1).ShouldBe(Second);
        InterestRules.On(Entries, new DateOnly(2030, 1, 1)).ShouldBe(Second);
        InterestRules.On(Array.Empty<InterestEntry>(), Sep1).ShouldBe(InterestRules.None);

        InterestRules.InForce(Entries, Sep1.AddDays(-1))!.From.ShouldBe(Mar2);
        InterestRules.InForce(Entries, Mar2.AddDays(-1)).ShouldBeNull();
    }

    [Fact]
    public void An_entry_with_nothing_in_it_means_not_known_from_that_day()
    {
        var entries = new[] { new InterestEntry(Mar2, First), new InterestEntry(Sep1, InterestRules.None) };
        InterestRules.On(entries, Sep1.AddDays(-1)).ShouldBe(First);
        InterestRules.On(entries, Sep1).ShouldBe(InterestRules.None);
    }

    [Fact]
    public void The_first_change_within_a_range_is_the_earliest_entry_after_its_first_day()
    {
        InterestRules.FirstChangeWithin(Entries, new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 30)).ShouldBe(Sep1);
        // An entry on the range's first day is what the range starts with, not a change inside it.
        InterestRules.FirstChangeWithin(Entries, Sep1, new DateOnly(2026, 9, 30)).ShouldBeNull();
        InterestRules.FirstChangeWithin(Entries, new DateOnly(2026, 8, 1), Sep1).ShouldBe(Sep1);
        InterestRules.FirstChangeWithin(Entries, new DateOnly(2026, 8, 1), Sep1.AddDays(-1)).ShouldBeNull();
        // A range that starts before the first entry: interests begin inside it.
        InterestRules.FirstChangeWithin(Entries, new DateOnly(2024, 1, 1), new DateOnly(2027, 1, 1)).ShouldBe(Mar2);
    }

    [Fact]
    public void Net_across_a_change_is_each_part_at_its_own_interests()
    {
        // The mockup: 12 barrels of oil, 24 MCF and 6 barrels of water a day through August and September 2026.
        var days = Enumerable.Range(0, 61).Select(i => new DateOnly(2026, 8, 1).AddDays(i))
            .Select(day => new DayFigures(new Volumes(12, 6, 24), new Volumes(10, null, null), InterestRules.On(Entries, day))).ToList();

        var range = NetRules.Period(days);

        (range.Gross.Oil, range.Gross.Water, range.Gross.Gas).ShouldBe((732m, 366m, 1464m));
        (NetRules.Round2(range.Net.Oil), NetRules.Round2(range.Net.Water), NetRules.Round2(range.Net.Gas)).ShouldBe((488.31m, 297.75m, 976.62m));
        // One interest for the whole range would have given 450.18 or 525.21.
        // A net target goes by the same day's interests as the volume it is set against.
        // 31 days of 10 at 71.75% and 30 at 61.5%: 222.425 and 184.5.
        NetRules.Round2(range.NetTarget.Oil).ShouldBe(406.93m);
        range.Known.ShouldBe(Second);
    }

    [Fact]
    public void Days_before_the_first_entry_are_blank_and_the_rest_still_add_up()
    {
        var entries = new[] { new InterestEntry(new DateOnly(2026, 8, 11), new Interests(1, 0.5m, null)) };
        var days = Enumerable.Range(0, 20).Select(i => new DateOnly(2026, 8, 1).AddDays(i))
            .Select(day => new DayFigures(new Volumes(10, 10, 10), null, InterestRules.On(entries, day))).ToList();

        var range = NetRules.Period(days);

        (range.Gross.Oil, range.Net.Oil, range.Net.Water).ShouldBe((200m, 50m, 100m));
        // Net gas was never entered: blank, and known to be blank.
        range.Net.Gas.ShouldBeNull();
        range.Known.ShouldBe(new Interests(1, 0.5m, null));
        NetRules.NetTotal(range.Net.Gas, range.Known.NetGas).ShouldBeNull();
        NetRules.NetTotal(range.Net.Oil, range.Known.NetOil).ShouldBe(50m);

        // Wholly before the first entry: everything net is blank.
        var before = NetRules.Period(days.Take(10));
        (before.Net.Oil, before.Net.Water, before.Net.Gas).ShouldBe(((decimal?)null, (decimal?)null, (decimal?)null));
        before.Known.ShouldBe(InterestRules.None);
    }

    [Fact]
    public void One_set_of_interests_for_every_day_is_still_a_way_to_ask()
    {
        var days = new[] { new DayFigures(new Volumes(10, 10, 10), null), new DayFigures(new Volumes(20, 20, 20), null) };
        var range = NetRules.Period(days, new Interests(1, 0.5m, 0.25m));
        (range.Net.Oil, range.Net.Water, range.Net.Gas).ShouldBe((15m, 30m, 7.5m));
        range.Known.ShouldBe(new Interests(1, 0.5m, 0.25m));
    }
}

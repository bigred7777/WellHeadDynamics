using System;
using System.Linq;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Domain.Wells;

public class CompletionInterestTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly Interests First = new(0.875m, 0.7175m, 0.7175m);
    private static readonly Interests Second = new(0.75m, 0.615m, 0.615m);

    private static Completion NewCompletion() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, null);

    private static string? Refused(Action act) => Should.Throw<BusinessException>(act).Code;

    [Fact]
    public void A_completion_keeps_its_interests_by_date()
    {
        var completion = NewCompletion();
        completion.Interests.ShouldBeEmpty();

        var first = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2024, 3, 2), First, null, Today);
        var second = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2026, 9, 1), Second, "Farmout.", Today);

        completion.Interests.Count.ShouldBe(2);
        (first.EffectiveDate, first.ToInterests(), first.Comments).ShouldBe((new DateOnly(2024, 3, 2), First, null));
        (second.ToInterests(), second.Comments, second.CompletionId).ShouldBe((Second, "Farmout.", completion.Id));
        var entries = completion.Interests.Select(x => new InterestEntry(x.EffectiveDate, x.ToInterests())).ToList();
        InterestRules.On(entries, new DateOnly(2026, 8, 31)).ShouldBe(First);
        InterestRules.On(entries, Today).ShouldBe(Second);
    }

    [Fact]
    public void An_entry_cannot_be_in_the_future_share_a_date_or_go_outside_nought_to_one()
    {
        var completion = NewCompletion();
        completion.RecordInterest(Guid.NewGuid(), new DateOnly(2024, 3, 2), First, null, Today);

        Refused(() => completion.RecordInterest(Guid.NewGuid(), Today.AddDays(1), Second, null, Today)).ShouldBe("WellStrap:Completions:InterestFutureDate");
        Refused(() => completion.RecordInterest(Guid.NewGuid(), new DateOnly(2024, 3, 2), Second, null, Today)).ShouldBe("WellStrap:Completions:InterestDuplicateDate");
        Refused(() => completion.RecordInterest(Guid.NewGuid(), Today, new Interests(1.01m, null, null), null, Today)).ShouldBe("WellStrap:Completions:InterestOutOfRange");
        Refused(() => completion.RecordInterest(Guid.NewGuid(), Today, new Interests(null, -0.1m, null), null, Today)).ShouldBe("WellStrap:Completions:InterestOutOfRange");
        Refused(() => completion.RecordInterest(Guid.NewGuid(), Today, new Interests(null, null, 2m), null, Today)).ShouldBe("WellStrap:Completions:InterestOutOfRange");
        completion.Interests.Count.ShouldBe(1);

        // Today is allowed, the ends of the range are allowed, and all three may be empty.
        completion.RecordInterest(Guid.NewGuid(), Today, new Interests(1, 0, null), null, Today);
        completion.RecordInterest(Guid.NewGuid(), Today.AddDays(-1), InterestRules.None, null, Today);
    }

    [Fact]
    public void An_entry_can_be_corrected_and_moved_past_another_but_not_onto_one()
    {
        var completion = NewCompletion();
        var first = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2024, 3, 2), First, null, Today);
        var second = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2026, 9, 1), Second, null, Today);

        completion.CorrectInterest(first.Id, new DateOnly(2024, 3, 2), new Interests(0.8m, 0.7m, 0.6m), "Was mistyped.", Today);
        (first.ToInterests(), first.Comments).ShouldBe((new Interests(0.8m, 0.7m, 0.6m), "Was mistyped."));

        // Moved to after the other entry: the dates decide the order, so it is now the one in force.
        completion.CorrectInterest(first.Id, new DateOnly(2026, 10, 1), First, null, Today);
        var entries = completion.Interests.Select(x => new InterestEntry(x.EffectiveDate, x.ToInterests())).ToList();
        InterestRules.On(entries, Today).ShouldBe(First);
        InterestRules.On(entries, new DateOnly(2026, 9, 15)).ShouldBe(Second);

        Refused(() => completion.CorrectInterest(first.Id, second.EffectiveDate, First, null, Today)).ShouldBe("WellStrap:Completions:InterestDuplicateDate");
        Refused(() => completion.CorrectInterest(first.Id, Today.AddDays(1), First, null, Today)).ShouldBe("WellStrap:Completions:InterestFutureDate");
        Refused(() => completion.CorrectInterest(first.Id, new DateOnly(2026, 10, 1), new Interests(3, null, null), null, Today)).ShouldBe("WellStrap:Completions:InterestOutOfRange");
        Should.Throw<Volo.Abp.Domain.Entities.EntityNotFoundException>(() => completion.CorrectInterest(Guid.NewGuid(), Today, First, null, Today));
    }

    [Fact]
    public void Entries_can_be_deleted_down_to_none()
    {
        var completion = NewCompletion();
        var first = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2024, 3, 2), First, null, Today);
        var second = completion.RecordInterest(Guid.NewGuid(), new DateOnly(2026, 9, 1), Second, null, Today);

        completion.RemoveInterest(second.Id);
        completion.RemoveInterest(first.Id);

        completion.Interests.ShouldBeEmpty();
        Should.Throw<Volo.Abp.Domain.Entities.EntityNotFoundException>(() => completion.RemoveInterest(first.Id));
    }
}

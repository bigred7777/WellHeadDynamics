using System;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Domain.Wells;

public class CompletionTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly AssignmentValues Values = new(Guid.NewGuid());

    private static Completion NewCompletion() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, null);

    [Fact]
    public void Current_is_the_assignment_with_the_latest_effective_date()
    {
        var completion = NewCompletion();
        completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 3, 1), Values, Today);
        completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 9, 15), Values, Today);
        completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 6, 1), Values, Today);

        completion.Current.EffectiveDate.ShouldBe(new DateOnly(2026, 9, 15));
    }

    [Fact]
    public void Two_assignments_on_the_same_date_are_refused()
    {
        var completion = NewCompletion();
        completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 3, 1), Values, Today);
        Should.Throw<BusinessException>(() =>
                completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 3, 1), Values, Today))
            .Code.ShouldBe("WellStrap:Completions:DuplicateEffectiveDate");
    }

    [Fact]
    public void Effective_date_after_today_is_refused()
    {
        var completion = NewCompletion();
        Should.Throw<BusinessException>(() =>
                completion.RecordChange(Guid.NewGuid(), Today.AddDays(1), Values, Today))
            .Code.ShouldBe("WellStrap:Completions:FutureEffectiveDate");
        completion.RecordChange(Guid.NewGuid(), Today, Values, Today);
    }

    [Fact]
    public void Correcting_an_entry_onto_another_entrys_date_is_refused()
    {
        var completion = NewCompletion();
        completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 3, 1), Values, Today);
        var second = completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 6, 1), Values, Today);

        Should.Throw<BusinessException>(() =>
                completion.CorrectAssignment(second.Id, new DateOnly(2026, 3, 1), Values, Today))
            .Code.ShouldBe("WellStrap:Completions:DuplicateEffectiveDate");

        completion.CorrectAssignment(second.Id, new DateOnly(2026, 6, 1), Values with { Comments = "fixed" }, Today);
        second.Comments.ShouldBe("fixed");
    }

    [Fact]
    public void The_last_assignment_cannot_be_removed()
    {
        var completion = NewCompletion();
        var first = completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 3, 1), Values, Today);
        var second = completion.RecordChange(Guid.NewGuid(), new DateOnly(2026, 6, 1), Values, Today);

        completion.RemoveAssignment(second.Id);
        Should.Throw<BusinessException>(() => completion.RemoveAssignment(first.Id))
            .Code.ShouldBe("WellStrap:Completions:LastAssignment");
    }
}

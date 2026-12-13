using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

public class IndexUseTests
{
    [Fact]
    public void The_difference_between_two_readings_is_what_the_work_did()
    {
        var before = new[] { new IndexUse.Row("IX_B", 10, 2), new IndexUse.Row("IX_A", 5, 0) };
        var after = new[] { new IndexUse.Row("IX_B", 14, 2), new IndexUse.Row("IX_A", 5, 1), new IndexUse.Row("IX_New", 3, 0) };

        IndexUse.Between(before, after).ShouldBe(new[]
        {
            new IndexUse.Row("IX_A", 0, 1), new IndexUse.Row("IX_B", 4, 0), new IndexUse.Row("IX_New", 3, 0),
        });
    }
}

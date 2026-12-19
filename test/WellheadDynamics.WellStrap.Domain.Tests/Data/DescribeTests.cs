using System;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>What the upgrade and the check print for an error from a database server.</summary>
public class DescribeTests
{
    [Fact]
    public void The_innermost_reason_is_given()
    {
        MigrationReport.Describe(new Exception("outer", new Exception("Cannot open database."))).ShouldBe("Cannot open database.");
    }

    /// <summary>On some systems a refused connection's innermost error reads "Success", which says nothing.</summary>
    [Theory]
    [InlineData("Success")]
    [InlineData("")]
    [InlineData("  ")]
    public void An_innermost_reason_that_says_nothing_gives_way_to_the_one_around_it(string inner)
    {
        MigrationReport.Describe(new Exception("The server was not found.", new Exception(inner))).ShouldBe("The server was not found.");
    }

    [Fact]
    public void A_reason_that_speaks_of_a_password_is_withheld()
    {
        MigrationReport.Describe(new Exception("Login failed. Password=hunter2")).ShouldBe(MigrationReport.NotShown);
        MigrationReport.Describe(new Exception("outer", new Exception("Server=a;Pwd=hunter2"))).ShouldBe(MigrationReport.NotShown);
    }
}

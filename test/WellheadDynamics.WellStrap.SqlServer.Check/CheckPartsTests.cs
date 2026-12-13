using System;
using System.Collections.Generic;
using System.IO;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>The parts of the check that need no database. These always run.</summary>
public class CheckPartsTests
{
    private const string Secret = "Server=db.example.test;Database=WellStrapCheck;User Id=someone;Password=hunter2;TrustServerCertificate=True";

    private static CheckSettings Read(params (string Name, string? Value)[] set)
    {
        var values = new Dictionary<string, string?>();
        foreach (var (name, value) in set)
        {
            values[name] = value;
        }

        return CheckSettings.Read(name => values.GetValueOrDefault(name));
    }

    [Fact]
    public void With_nothing_set_there_is_nothing_to_do()
    {
        var settings = Read();
        (settings.ConnectionString, settings.OnSqlite, settings.ShouldRun).ShouldBe((null, false, false));
        settings.Wells.ShouldBe(30_000);
    }

    [Fact]
    public void The_owners_variable_names_the_server_and_the_database()
    {
        var settings = Read((CheckSettings.ConnectionVariable, Secret));
        (settings.ConnectionString, settings.ShouldRun, settings.OnSqlite).ShouldBe((Secret, true, false));
        settings.DatabaseName.ShouldBe("WellStrapCheck");

        // "Initial Catalog" is the same thing by another name.
        Read((CheckSettings.ConnectionVariable, "Server=.;Initial Catalog=Scratch 1;Trusted_Connection=True")).DatabaseName.ShouldBe("Scratch 1");
        // Blank counts as not set.
        Read((CheckSettings.ConnectionVariable, "  ")).ShouldRun.ShouldBeFalse();
    }

    [Fact]
    public void A_connection_string_with_no_database_is_refused_in_words()
    {
        var refused = Should.Throw<InvalidOperationException>(() => Read((CheckSettings.ConnectionVariable, "Server=.;Trusted_Connection=True")));
        refused.Message.ShouldContain("Database=");
        refused.Message.ShouldNotContain("Server=.");
    }

    [Fact]
    public void The_builders_switch_runs_the_parts_that_need_no_sql_server()
    {
        var settings = Read((CheckSettings.SqliteVariable, "1"));
        (settings.ShouldRun, settings.OnSqlite, settings.ConnectionString).ShouldBe((true, true, null));
        // The owner's variable wins when both are set.
        Read((CheckSettings.SqliteVariable, "1"), (CheckSettings.ConnectionVariable, Secret)).OnSqlite.ShouldBeFalse();
    }

    [Theory]
    [InlineData("2000", 2000, false)]
    [InlineData("200", 200, false)]
    [InlineData("199", 30_000, true)]
    [InlineData("lots", 30_000, true)]
    [InlineData("-5", 30_000, true)]
    [InlineData("", 30_000, false)]
    public void The_size_can_be_set_and_a_size_that_makes_no_sense_is_put_right_and_said(string given, int wells, bool noted)
    {
        var settings = Read((CheckSettings.SqliteVariable, "1"), (CheckSettings.WellsVariable, given));
        settings.Wells.ShouldBe(wells);
        (settings.SizeNote != null).ShouldBe(noted);
    }

    private static CheckResult Sample()
    {
        var result = new CheckResult(Secret);
        result.Passed("Refuse or create", "The database did not exist.");
        result.Passed("Migrate to before DatedInterests");
        result.Failed("Old-shape data", new InvalidOperationException($"Login failed for {Secret} at db.example.test"));
        result.NotRun("Migrate to the end");
        result.Measure("Route of 40 wells: the scope", TimeSpan.FromMilliseconds(41), 122);
        result.Measure("Route of 40 wells: the scope, asked again", TimeSpan.Zero, 0);
        result.Index("IX_WsCompletionAssignments_RouteId", 3, 0);
        return result;
    }

    [Fact]
    public void The_result_says_what_passed_failed_and_was_not_run_in_order()
    {
        var settings = Read((CheckSettings.ConnectionVariable, Secret), (CheckSettings.WellsVariable, "lots"));
        var text = Sample().Text(settings, "Microsoft SQL Server 2022 (RTM)", new DateTime(2026, 12, 13, 9, 30, 0));

        text.ShouldContain("WellStrap SQL Server check");
        text.ShouldContain("Database: WellStrapCheck");
        text.ShouldContain("Server version: Microsoft SQL Server 2022 (RTM)");
        text.ShouldContain("Wells: 30,000");
        text.ShouldContain(settings.SizeNote!);
        var lines = text.Split('\n');
        var steps = Array.FindAll(lines, x => x.StartsWith("  [", StringComparison.Ordinal));
        steps.Length.ShouldBe(4);
        steps[0].ShouldStartWith("  [passed]  Refuse or create");
        steps[0].ShouldContain("The database did not exist.");
        steps[2].ShouldStartWith("  [FAILED]  Old-shape data");
        steps[3].ShouldStartWith("  [not run] Migrate to the end");
        text.ShouldContain("Result: FAILED");

        // A measurement that read nothing is a measurement, not a failure.
        text.ShouldContain("Route of 40 wells: the scope, asked again");
        text.ShouldContain("0.041");
        text.ShouldContain("IX_WsCompletionAssignments_RouteId");
        Sample().AllPassed.ShouldBeFalse();
    }

    [Fact]
    public void The_result_never_holds_the_connection_string_or_its_parts()
    {
        var text = Sample().Text(Read((CheckSettings.ConnectionVariable, Secret)), null, DateTime.Now);

        text.ShouldNotContain("hunter2");
        text.ShouldNotContain("someone");
        text.ShouldNotContain("db.example.test");
        text.ShouldNotContain("Password");
        text.ShouldContain("(connection string)");
        text.ShouldContain("Server version: not read");
    }

    [Fact]
    public void A_run_with_nothing_failed_says_passed_and_is_written_to_a_file()
    {
        var result = new CheckResult(null);
        result.Passed("Large tenant", "2,000 wells");
        result.AllPassed.ShouldBeTrue();

        var directory = Path.Combine(Path.GetTempPath(), "wellstrap-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = result.Write(directory, Read((CheckSettings.SqliteVariable, "1")), null, DateTime.Now);
            Path.GetFileName(path).ShouldBe("sql-server-check-result.txt");
            File.ReadAllText(path).ShouldContain("Result: passed");
            File.ReadAllText(path).ShouldContain("Database: (the test database, not SQL Server)");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void The_fact_is_skipped_unless_one_of_the_variables_is_set()
    {
        SqlServerFactAttribute.SkipReason(Read()).ShouldNotBeNull();
        SqlServerFactAttribute.SkipReason(Read()).ShouldContain(CheckSettings.ConnectionVariable);
        SqlServerFactAttribute.SkipReason(Read((CheckSettings.SqliteVariable, "1"))).ShouldBeNull();
        SqlServerFactAttribute.SkipReason(Read((CheckSettings.ConnectionVariable, Secret))).ShouldBeNull();
    }

    [Fact]
    public async System.Threading.Tasks.Task After_a_step_fails_the_rest_are_not_run_and_the_result_shows_how_far_it_got()
    {
        var result = new CheckResult(Secret);
        var steps = new StepRunner(result);
        var ran = new List<string>();

        (await steps.RunAsync("one", () => { ran.Add("one"); return System.Threading.Tasks.Task.FromResult<string?>("fine"); })).ShouldBeTrue();
        (await steps.RunAsync("two", () => throw new InvalidOperationException("no good"))).ShouldBeFalse();
        (await steps.RunAsync("three", () => { ran.Add("three"); return System.Threading.Tasks.Task.FromResult<string?>(null); })).ShouldBeFalse();

        ran.ShouldBe(new[] { "one" });
        steps.Stopped.ShouldBeTrue();
        var text = result.Text(Read((CheckSettings.ConnectionVariable, Secret)), null, DateTime.Now);
        text.ShouldContain("[passed]  one: fine");
        text.ShouldContain("[FAILED]  two: InvalidOperationException: no good");
        text.ShouldContain("[not run] three");
        result.AllPassed.ShouldBeFalse();
    }

    [Fact]
    public async System.Threading.Tasks.Task Stopped_before_it_began_nothing_is_run()
    {
        var result = new CheckResult(null);
        var steps = new StepRunner(result);
        steps.Stop();
        (await steps.RunAsync("one", () => throw new InvalidOperationException("must not be called"))).ShouldBeFalse();
        result.AnyFailed.ShouldBeFalse();
        result.AllPassed.ShouldBeFalse();
    }

    [Fact]
    public async System.Threading.Tasks.Task A_step_nothing_later_depends_on_fails_without_stopping_the_rest()
    {
        var result = new CheckResult(null);
        var steps = new StepRunner(result);
        (await steps.RunAsync("side", () => throw new InvalidOperationException("no"), laterStepsNeedIt: false)).ShouldBeFalse();
        (await steps.RunAsync("next", () => System.Threading.Tasks.Task.FromResult<string?>(null))).ShouldBeTrue();
        steps.Stopped.ShouldBeFalse();
        result.AnyFailed.ShouldBeTrue();
        result.AllPassed.ShouldBeFalse();
    }
}

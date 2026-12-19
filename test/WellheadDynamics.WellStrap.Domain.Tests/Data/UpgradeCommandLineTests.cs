using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>
/// The upgrade command changes databases unless told to check. A mistyped word must never be
/// taken for "no word at all".
/// </summary>
public class UpgradeCommandLineTests
{
    private static UpgradeCommandLine Parse(params string[] args) => UpgradeCommandLine.Parse(args);

    [Fact]
    public void With_nothing_it_upgrades()
    {
        Parse().ShouldBe(new UpgradeCommandLine(UpgradeCommandMode.Upgrade, null));
    }

    [Theory]
    [InlineData("--check")]
    [InlineData("--CHECK")]
    [InlineData("--check", "--Check")]
    [InlineData("--ConnectionStrings:Default=x", "--check")]
    [InlineData("--check", "--ConnectionStrings:Default", "Server=a;Database=b")]
    [InlineData("--environment", "Production", "--check")]
    public void Asked_to_check_it_checks(params string[] args)
    {
        Parse(args).Mode.ShouldBe(UpgradeCommandMode.Check);
    }

    [Theory]
    [InlineData("--ConnectionStrings:Default", "x")]
    [InlineData("--ConnectionStrings:Default=x")]
    [InlineData("Seed__AdminPassword=x")]
    [InlineData("/Seed:AdminPassword=x")]
    [InlineData("--environment", "Production")]
    [InlineData("--contentRoot", "C:\\somewhere")]
    public void A_setting_is_not_a_word_it_does_not_know(params string[] args)
    {
        Parse(args).ShouldBe(new UpgradeCommandLine(UpgradeCommandMode.Upgrade, null));
    }

    [Theory]
    [InlineData("--chekc", "--chekc")]
    [InlineData("check", "check")]
    [InlineData("-check", "-check")]
    [InlineData("--check-only", "--check-only")]
    [InlineData("--dry-run", "--dry-run")]
    [InlineData("--check|oops", "oops")]
    [InlineData("--ConnectionStrings:Default", "--ConnectionStrings:Default")]
    public void Anything_else_is_refused_by_name(string given, string named)
    {
        var line = Parse(given.Split('|'));

        line.Mode.ShouldBe(UpgradeCommandMode.Refused);
        line.Refusal.ShouldBe($"'{named}' is not something this command knows. Use --check to check without changing anything, or no argument to upgrade.");
    }

    [Fact]
    public void A_refusal_never_repeats_a_value()
    {
        var line = Parse("--ConnectionStrings:Default", "Server=a;Password=hunter2", "Password=hunter2;oops");

        // The last word has an equals sign, so it is taken as a setting; nothing is refused and nothing repeated.
        line.Mode.ShouldBe(UpgradeCommandMode.Upgrade);

        Parse("--chekc", "Password=hunter2").Refusal!.ShouldNotContain("hunter2");
    }
}

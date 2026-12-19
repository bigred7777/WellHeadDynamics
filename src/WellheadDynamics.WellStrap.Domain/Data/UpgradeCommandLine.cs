using System;

namespace WellheadDynamics.WellStrap.Data;

public enum UpgradeCommandMode
{
    /// <summary>Upgrade every database. What the command does when given nothing.</summary>
    Upgrade,

    /// <summary>Look at every database and change none.</summary>
    Check,

    /// <summary>A word was given that the command does not know. Nothing is opened.</summary>
    Refused
}

/// <summary>
/// What the upgrade command was asked to do. The command changes databases unless told to check,
/// so a mistyped word is refused and never taken for no word at all. Settings given on the
/// command line (<c>--Name:Part value</c>, <c>Name=value</c>) are not its business and pass.
/// </summary>
public record UpgradeCommandLine(UpgradeCommandMode Mode, string? Refusal)
{
    public const string Check = "--check";

    public static UpgradeCommandLine Parse(string[] args)
    {
        var mode = UpgradeCommandMode.Upgrade;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (string.Equals(arg, Check, StringComparison.OrdinalIgnoreCase))
            {
                mode = UpgradeCommandMode.Check;
                continue;
            }

            if (arg.Contains('='))
            {
                continue;
            }

            if (IsSettingName(arg) && i + 1 < args.Length)
            {
                // Its value is the next word, whatever that is.
                i++;
                continue;
            }

            // Only ever a word with no equals sign in it, so never a setting's value.
            return new UpgradeCommandLine(
                UpgradeCommandMode.Refused,
                $"'{arg}' is not something this command knows. Use {Check} to check without changing anything, or no argument to upgrade.");
        }

        return new UpgradeCommandLine(mode, null);
    }

    private static bool IsSettingName(string arg)
    {
        if (!arg.StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        var name = arg.Substring(2);
        return name.Contains(':')
               || name.Equals("environment", StringComparison.OrdinalIgnoreCase)
               || name.Equals("contentRoot", StringComparison.OrdinalIgnoreCase);
    }
}

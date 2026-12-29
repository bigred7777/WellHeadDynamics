using System;
using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.SignIn;

/// <summary>
/// How many times a minute one network address may send the sign-in form or ask for a password
/// reset link, counted together. One setting: a whole number, 20 unless set, and 0 for no limit.
/// </summary>
public static class SignInTries
{
    public const string SettingName = "SignIn:TriesPerMinutePerAddress";
    public const int Usual = 20;

    /// <summary>In the address of a page a refused try is sent back to, so the page can say why.</summary>
    public const string WaitQuery = "tries";

    public const string WaitValue = "wait";

    /// <summary>
    /// The limit in force. A setting that is not a whole number of 0 or more does not stop the site:
    /// the usual limit is used, and the problem comes back in words for the log.
    /// </summary>
    public static (int Limit, string? Problem) PerMinute(IConfiguration configuration)
    {
        var raw = configuration[SettingName];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (Usual, null);
        }

        return int.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
            ? (limit, null)
            : (Usual, $"{SettingName} is \"{raw}\", which is not a whole number of 0 or more. The limit is {Usual} a minute.");
    }

    /// <summary>True for sending either form. Looking at the pages, and everything else on the site, is not a try.</summary>
    public static bool Counted(string method, string? path)
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var where = (path ?? "").TrimEnd('/');
        return where.Equals("/Account/Login", StringComparison.OrdinalIgnoreCase)
            || where.Equals("/Account/ForgotPassword", StringComparison.OrdinalIgnoreCase);
    }
}

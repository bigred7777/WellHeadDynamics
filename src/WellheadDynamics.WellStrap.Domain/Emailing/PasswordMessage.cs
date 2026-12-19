using System;
using System.Net;

namespace WellheadDynamics.WellStrap.Emailing;

public sealed record ComposedMessage(string Subject, string Html, string Text);

/// <summary>
/// The one message the product sends: the link for a forgotten password. Short, in both forms,
/// with no pictures and nothing that reports back. The words here are the words sent.
/// </summary>
public static class PasswordMessage
{
    public const string Subject = "Choose a new WellStrap password";
    public const string TestSubject = "WellStrap can send mail";

    /// <summary>What a host-side user's account is said to be at.</summary>
    public const string HostSide = "WellStrap";

    /// <summary>How long the link works. The message says so, so the two are kept together.</summary>
    public static readonly TimeSpan ResetTokensLast = TimeSpan.FromHours(2);

    private const string Lasts = "2 hours";

    public static ComposedMessage Compose(string userName, string organization, string link)
    {
        var text = string.Join("\n",
            $"Hello {userName},",
            "",
            $"Someone asked for a new password for your account at {organization}.",
            "If that was you, open this address to choose one:",
            "",
            link,
            "",
            $"The link works for {Lasts} and only once.",
            "",
            "If you did not ask for this, ignore this message. Your password stays as it is.",
            "",
            $"Sent by WellStrap for {organization}. This address does not take replies.");

        string H(string value) => WebUtility.HtmlEncode(value);
        var html = Page(
            $"<p style=\"margin:0 0 16px\">Hello {H(userName)},</p>"
            + $"<p style=\"margin:0 0 16px\">Someone asked for a new password for your account at <b>{H(organization)}</b>. If that was you, choose one here:</p>"
            + $"<p style=\"margin:0 0 20px\"><a href=\"{H(link)}\" style=\"display:inline-block;background:#1d4ed8;color:#ffffff;text-decoration:none;font-weight:600;padding:11px 20px;border-radius:6px\">Choose a new password</a></p>"
            + $"<p style=\"margin:0 0 12px;color:#64748b;font-size:13px\">The link works for {Lasts} and only once. If the button does not work, copy this address into your browser:<br><span style=\"word-break:break-all\">{H(link)}</span></p>"
            + "<p style=\"margin:0;color:#64748b;font-size:13px\">If you did not ask for this, ignore this message. Your password stays as it is.</p>",
            $"Sent by WellStrap for {H(organization)}. This address does not take replies.");

        return new ComposedMessage(Subject, html, text);
    }

    /// <summary>What the host administrator is sent from the Email page.</summary>
    public static ComposedMessage Test(string siteUrl)
    {
        var sentence = $"This is the test message you asked for from the Email page at {siteUrl}. Mail from this site is working.";
        return new ComposedMessage(TestSubject, Page($"<p style=\"margin:0\">{WebUtility.HtmlEncode(sentence)}</p>", "Sent by WellStrap."), sentence);
    }

    private static string Page(string body, string footer) =>
        "<!doctype html><html><body style=\"margin:0;padding:24px;background:#f8fafc;font-family:Segoe UI,Helvetica,Arial,sans-serif;color:#0f172a;font-size:15px;line-height:1.55\">"
        + "<div style=\"max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:8px\">"
        + $"<div style=\"padding:28px 32px\">{body}</div>"
        + $"<div style=\"border-top:1px solid #e2e8f0;padding:14px 32px;color:#64748b;font-size:12px\">{footer}</div>"
        + "</div></body></html>";
}

using System;
using Volo.Abp;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>What a message may be: plain text, trimmed, with its line breaks kept, and not too long.</summary>
public static class MessageText
{
    public static string Checked(string? text)
    {
        var clean = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (clean.Length == 0)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.Empty);
        }

        if (clean.Length > MessagingConsts.MaxTextLength)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.TooLong).WithData("Max", MessagingConsts.MaxTextLength.ToString("N0"));
        }

        return clean;
    }

    /// <summary>
    /// When a message is taken to have been sent: now, or a moment after the conversation's last when
    /// the clock has not moved since, so that the messages of a conversation always have an order.
    /// </summary>
    public static DateTime After(DateTime? last, DateTime now) =>
        last is { } before && now <= before ? before.AddMilliseconds(1) : now;
}

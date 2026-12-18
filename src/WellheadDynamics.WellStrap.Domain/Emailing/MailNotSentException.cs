using System;

namespace WellheadDynamics.WellStrap.Emailing;

public enum MailFaultKind
{
    /// <summary>The key, or the user name and password, was not accepted.</summary>
    KeyOrSignInRefused,

    /// <summary>It will not send mail from the site's from address.</summary>
    FromRefused,

    /// <summary>It will not send to that address.</summary>
    RecipientRefused,

    /// <summary>No connection could be made at all.</summary>
    CouldNotReach,

    /// <summary>It was reached and did not finish in the time allowed.</summary>
    TookTooLong,

    Other
}

/// <summary>
/// A message was not sent. <see cref="Said"/> is what the service or server answered, word for
/// word, for whoever looks after the site. It never holds a key or a password, and neither does
/// anything else on this exception: the fault it came from is not kept.
/// </summary>
public class MailNotSentException : Exception
{
    public MailNotSentException(MailFaultKind kind, string said)
        : base($"The message was not sent ({kind}). {said}")
    {
        Kind = kind;
        Said = said;
    }

    public MailFaultKind Kind { get; }

    public string Said { get; }
}

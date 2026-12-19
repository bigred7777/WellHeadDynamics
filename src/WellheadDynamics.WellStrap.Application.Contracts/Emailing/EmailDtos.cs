namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// How the site sends mail, for whoever looks after it. It says that a key or password is there
/// and never what it is.
/// </summary>
public class EmailStatusDto
{
    public bool IsSetUp { get; set; }

    /// <summary>"SendGrid" or "Smtp"; null when the site sends no mail.</summary>
    public string? Provider { get; set; }

    /// <summary>The mail service: whether a key was given.</summary>
    public bool HasKey { get; set; }

    /// <summary>A mail server: its name, port, the security in effect, and what it is signed in to as.</summary>
    public string? Server { get; set; }

    public int? Port { get; set; }

    public string? Security { get; set; }

    public string? UserName { get; set; }

    public bool HasPassword { get; set; }

    /// <summary>The from line, as a mail program shows it.</summary>
    public string? From { get; set; }

    public bool SendsPasswordInTheClear { get; set; }

    /// <summary>The caller's own address, where a test message would go. Null when their account has none.</summary>
    public string? YourAddress { get; set; }
}

public class EmailTestResultDto
{
    public bool Sent { get; set; }

    public string? To { get; set; }

    /// <summary>Why not, as one of the kinds of fault. Null when sent.</summary>
    public string? Kind { get; set; }

    /// <summary>What the service or server answered, word for word. Null when sent.</summary>
    public string? Said { get; set; }
}

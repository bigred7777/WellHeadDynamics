using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Someone of the tenant, as Messages names them.</summary>
public class PersonDto
{
    public Guid Id { get; set; }

    /// <summary>First and last name where the account has them, otherwise the sign-in name.</summary>
    public string Name { get; set; } = "";

    public string RolesText { get; set; } = "";

    /// <summary>False for someone removed, made inactive, or who no longer holds Messages.</summary>
    public bool CanBeWritten { get; set; }
}

public class ConversationSummaryDto
{
    public Guid Id { get; set; }
    public PersonDto Person { get; set; } = new();

    /// <summary>The start of the last message, on one line.</summary>
    public string LastText { get; set; } = "";

    public bool LastIsMine { get; set; }
    public string LastAtText { get; set; } = "";
    public int Unread { get; set; }
}

public class MessagesListDto
{
    /// <summary>The caller's conversation with support, which heads the list whether or not anything has been written.</summary>
    public SupportSummaryDto Support { get; set; } = new();

    /// <summary>Newest first.</summary>
    public List<ConversationSummaryDto> Conversations { get; set; } = new();
}

public class MessageDto
{
    public Guid Id { get; set; }
    public bool Mine { get; set; }
    public string Text { get; set; } = "";

    /// <summary>The time of day by the organization's clock, as "9:42 AM".</summary>
    public string AtText { get; set; } = "";

    /// <summary>"Today", "Yesterday", or the date in words; the same for every message of one day.</summary>
    public string DayText { get; set; } = "";
}

public class ConversationDto
{
    public Guid Id { get; set; }
    public PersonDto Person { get; set; } = new();

    /// <summary>Oldest first.</summary>
    public List<MessageDto> Messages { get; set; } = new();

    public bool HasEarlier { get; set; }
}

public class SendMessageDto
{
    public Guid ToUserId { get; set; }
    public string Text { get; set; } = "";
}

using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Messaging;

public class SendTextDto
{
    public string Text { get; set; } = "";
}

/// <summary>
/// One message between a person and support. It says who an answer is from in words only: the
/// person is never given the account of whoever answered.
/// </summary>
public class SupportMessageDto
{
    public Guid Id { get; set; }

    /// <summary>On the reader's own side: the person's messages for the person, support's answers for support.</summary>
    public bool Mine { get; set; }

    /// <summary>For an answer: "Support · Dana" to the person, "Dana" in the inbox. Null for what the person wrote.</summary>
    public string? From { get; set; }

    public string Text { get; set; } = "";
    public string AtText { get; set; } = "";
    public string DayText { get; set; } = "";
}

/// <summary>A person's conversation with support, as the person sees it.</summary>
public class SupportConversationDto
{
    /// <summary>Oldest first.</summary>
    public List<SupportMessageDto> Messages { get; set; } = new();

    public bool HasEarlier { get; set; }
}

/// <summary>Support's line at the head of a person's conversations. It is there before anything has been written.</summary>
public class SupportSummaryDto
{
    public string LastText { get; set; } = "";
    public bool LastIsMine { get; set; }

    /// <summary>"Support · Dana" when the last message is an answer.</summary>
    public string? LastFrom { get; set; }

    public string LastAtText { get; set; } = "";
    public int Unread { get; set; }
}

public class SupportInboxRowDto
{
    public Guid Id { get; set; }
    public string PersonName { get; set; } = "";
    public string OrganizationName { get; set; } = "";
    public string LastText { get; set; } = "";

    /// <summary>The first name of whoever answered last; null when the last message is the person's.</summary>
    public string? LastFrom { get; set; }

    public string LastAtText { get; set; } = "";
    public bool IsWaiting { get; set; }

    /// <summary>The person's messages this support person has not read.</summary>
    public int Unread { get; set; }
}

public class SupportInboxDto
{
    /// <summary>How many conversations wait for an answer.</summary>
    public int Waiting { get; set; }

    /// <summary>Those waiting first, the longest wait first; then the rest, newest first.</summary>
    public List<SupportInboxRowDto> Conversations { get; set; } = new();
}

/// <summary>One conversation as support sees it, headed with who is asking as they were when they last wrote.</summary>
public class SupportThreadDto
{
    public Guid Id { get; set; }
    public string PersonName { get; set; } = "";
    public string OrganizationName { get; set; } = "";
    public string RolesText { get; set; } = "";
    public string Address { get; set; } = "";
    public bool IsWaiting { get; set; }
    public List<SupportMessageDto> Messages { get; set; } = new();
    public bool HasEarlier { get; set; }
}

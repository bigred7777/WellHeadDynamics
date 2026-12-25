namespace WellheadDynamics.WellStrap.Messaging;

public static class MessagingConsts
{
    public const int MaxTextLength = 2000;

    /// <summary>How many messages one person may send inside a minute, over every conversation they have.</summary>
    public const int MaxPerMinute = 20;

    /// <summary>How many messages are read at a time, newest first.</summary>
    public const int PageSize = 50;

    /// <summary>How much of a conversation's last message its line in the list shows.</summary>
    public const int PreviewLength = 80;

    public const int MaxNameLength = 256;
}

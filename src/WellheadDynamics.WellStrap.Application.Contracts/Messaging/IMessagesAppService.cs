using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Messages, for one person of a tenant: what they have written and been written, and nobody else's.</summary>
public interface IMessagesAppService : IApplicationService
{
    Task<MessagesListDto> GetListAsync();

    /// <summary>The people the caller can write to, by any part of their name.</summary>
    Task<List<PersonDto>> GetPeopleAsync(string? filter);

    /// <summary>The latest messages of a conversation, or those before one of its messages. Opening the latest reads them.</summary>
    Task<ConversationDto> GetAsync(Guid id, Guid? before);

    /// <summary>
    /// What has come since a message, oldest first. It may repeat messages of the few seconds before,
    /// in case two were sent at once; they are told apart by their ids. It reads nothing.
    /// </summary>
    Task<List<MessageDto>> GetNewAsync(Guid id, Guid? after);

    Task<int> GetUnreadCountAsync();

    Task<ConversationDto> SendAsync(SendMessageDto input);

    Task MarkReadAsync(Guid id);

    /// <summary>The caller's conversation with support: its latest messages, or those before one of them. Empty until they write.</summary>
    Task<SupportConversationDto> GetSupportAsync(Guid? before);

    Task<List<SupportMessageDto>> GetSupportNewAsync(Guid? after);

    Task<SupportConversationDto> SendToSupportAsync(SendTextDto input);

    Task MarkSupportReadAsync();
}

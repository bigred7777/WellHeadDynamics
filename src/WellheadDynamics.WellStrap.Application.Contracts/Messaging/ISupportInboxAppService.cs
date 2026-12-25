using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>
/// The one inbox of everyone who answers support, on the host side. It reads and answers the
/// conversations people have begun; nothing here begins one.
/// </summary>
public interface ISupportInboxAppService : IApplicationService
{
    Task<SupportInboxDto> GetListAsync();

    /// <summary>The latest messages of a conversation, or those before one of its messages. Opening the latest reads them for the caller.</summary>
    Task<SupportThreadDto> GetAsync(Guid id, Guid? before);

    /// <summary>What has come since a message, oldest first; it may repeat the few seconds before. It reads nothing.</summary>
    Task<List<SupportMessageDto>> GetNewAsync(Guid id, Guid? after);

    Task<int> GetWaitingCountAsync();

    Task<SupportThreadDto> AnswerAsync(Guid id, SendTextDto input);

    Task MarkReadAsync(Guid id);
}

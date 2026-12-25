using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Holds one person to so many messages a minute, over everything they send.</summary>
public class SendingLimit : DomainService
{
    private readonly IRepository<Message, Guid> _messages;

    public SendingLimit(IRepository<Message, Guid> messages)
    {
        _messages = messages;
    }

    public virtual async Task CheckAsync(Guid sender)
    {
        var since = Clock.Now.AddMinutes(-1);
        var sent = await _messages.CountAsync(x => x.SenderId == sender && x.SentUtc > since);
        if (sent >= MessagingConsts.MaxPerMinute)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.TooFast);
        }
    }
}

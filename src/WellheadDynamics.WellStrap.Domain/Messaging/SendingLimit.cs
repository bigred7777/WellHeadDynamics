using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Holds one person to so many messages a minute, over everything they send: to people and to support alike.</summary>
public class SendingLimit : DomainService
{
    private readonly IRepository<Message, Guid> _messages;
    private readonly IRepository<SupportMessage, Guid> _support;

    public SendingLimit(IRepository<Message, Guid> messages, IRepository<SupportMessage, Guid> support)
    {
        _messages = messages;
        _support = support;
    }

    public virtual async Task CheckAsync(Guid sender)
    {
        var since = Clock.Now.AddMinutes(-1);
        var sent = await _messages.CountAsync(x => x.SenderId == sender && x.SentUtc > since);
        // What goes to support, or comes from it, is kept with the host and counted there.
        using (CurrentTenant.Change(null))
        {
            sent += await _support.CountAsync(x => x.SenderId == sender && x.SentUtc > since);
        }

        if (sent >= MessagingConsts.MaxPerMinute)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.TooFast);
        }
    }
}

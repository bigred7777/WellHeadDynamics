using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>When a person's account is deleted, what they had scheduled goes with it. The record of what was sent stays.</summary>
public class ScheduledMailOfADeletedUser : ILocalEventHandler<EntityDeletedEventData<IdentityUser>>, ITransientDependency
{
    private readonly IRepository<ScheduledMailing, Guid> _mails;

    public ScheduledMailOfADeletedUser(IRepository<ScheduledMailing, Guid> mails) => _mails = mails;

    public virtual async Task HandleEventAsync(EntityDeletedEventData<IdentityUser> eventData)
    {
        var userId = eventData.Entity.Id;
        await _mails.DeleteAsync(x => x.UserId == userId);
    }
}

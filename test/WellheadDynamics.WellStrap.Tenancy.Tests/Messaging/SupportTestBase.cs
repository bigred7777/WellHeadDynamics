using System;
using System.Threading.Tasks;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Messaging;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>People of tenants writing to support, and host users answering.</summary>
public abstract class SupportTestBase : MessagingTestBase
{
    protected ISupportInboxAppService Inbox => GetRequiredService<ISupportInboxAppService>();

    /// <summary>A host user who answers support.</summary>
    protected async Task<Guid> SupportPersonAsync(string userName, string? first = null, string? last = null)
    {
        using (CurrentTenant.Change(null))
        {
            return await WithUnitOfWorkAsync(async () =>
            {
                var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@wellhead.example", tenantId: null) { Name = first, Surname = last };
                await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
                return user.Id;
            });
        }
    }

    /// <summary>Runs on the host side as this host user.</summary>
    protected async Task<T> AsSupportAsync<T>(Guid hostUser, Func<Task<T>> call)
    {
        using (CurrentTenant.Change(null))
        {
            return await WithUnitOfWorkAsync(() => AsAsync(hostUser, call));
        }
    }

    protected Task AsSupportAsync(Guid hostUser, Func<Task> call) => AsSupportAsync(hostUser, async () =>
    {
        await call();
        return true;
    });

    /// <summary>A person of the tenant writes to support, in work of their own.</summary>
    protected async Task<SupportConversationDto> AskAsync(Guid tenant, Guid person, string text)
    {
        SupportConversationDto? result = null;
        await InTenantAsync(tenant, async () => result = await AsAsync(person, () => Service.SendToSupportAsync(new SendTextDto { Text = text })));
        return result!;
    }

    protected async Task<T> AsPersonAsync<T>(Guid tenant, Guid person, Func<Task<T>> call)
    {
        T result = default!;
        await InTenantAsync(tenant, async () => result = await AsAsync(person, call));
        return result;
    }

    protected async Task<Guid> PersonOfAsync(Guid tenant, string userName, string? first = null, string? last = null, string? role = "Pumper")
    {
        var id = Guid.Empty;
        await InTenantAsync(tenant, async () => id = await PersonAsync(userName, first, last, role));
        return id;
    }

    /// <summary>What the host keeps of this person's conversation with support; null when they have never written.</summary>
    protected Task<SupportConversation?> KeptAsync(Guid tenant, Guid person) =>
        WithUnitOfWorkAsync(() => GetRequiredService<SupportManager>().OfPersonAsync(tenant, person));
}

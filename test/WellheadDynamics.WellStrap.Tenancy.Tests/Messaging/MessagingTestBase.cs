using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using WellheadDynamics.WellStrap.Messaging;
using WellheadDynamics.WellStrap.Permissions;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>People of a tenant with real accounts and roles, and calls made as one of them.</summary>
public abstract class MessagingTestBase : WellsTestBase
{
    protected IMessagesAppService Service => GetRequiredService<IMessagesAppService>();

    /// <summary>Monday December 21, 2026 at 9:40 in the morning in Chicago.</summary>
    protected static readonly DateTime Monday = new(2026, 12, 21, 15, 40, 0, DateTimeKind.Utc);

    protected async Task<Guid> ChicagoTenantAsync(string name, WellheadDynamics.WellStrap.Tenants.TenantTier tier = WellheadDynamics.WellStrap.Tenants.TenantTier.Shared)
    {
        var id = await NewTenantAsync(name, tier);
        await SetZoneAsync(id, "America/Chicago");
        return id;
    }

    /// <summary>A person of the current tenant. With no role they hold nothing, and so cannot be written to.</summary>
    protected async Task<Guid> PersonAsync(string userName, string? first = null, string? last = null, string? role = "Pumper", bool active = true)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@example.test", CurrentTenant.Id) { Name = first, Surname = last };
        user.SetIsActive(active);
        if (role != null)
        {
            var found = await GetRequiredService<IIdentityRoleRepository>().FindByNormalizedNameAsync(role.ToUpperInvariant())
                ?? throw new InvalidOperationException(role);
            user.AddRole(found.Id);
        }

        await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
        return user.Id;
    }

    protected async Task<T> AsAsync<T>(Guid userId, Func<Task<T>> call)
    {
        var claims = new List<Claim> { new(AbpClaimTypes.UserId, userId.ToString()), new(AbpClaimTypes.UserName, "someone") };
        if (CurrentTenant.Id != null)
        {
            claims.Add(new Claim(AbpClaimTypes.TenantId, CurrentTenant.Id.Value.ToString()));
        }

        using (GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))))
        {
            return await call();
        }
    }

    protected Task AsAsync(Guid userId, Func<Task> call) => AsAsync(userId, async () =>
    {
        await call();
        return true;
    });

    protected Task<ConversationDto> SayAsync(Guid from, Guid to, string text) =>
        AsAsync(from, () => Service.SendAsync(new SendMessageDto { ToUserId = to, Text = text }));

    protected Task TakeMessagesFromRoleAsync(string role) =>
        GetRequiredService<IPermissionManager>().SetForRoleAsync(role, WellStrapPermissions.Messages, false);
}

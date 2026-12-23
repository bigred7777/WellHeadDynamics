using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Claims;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// Lets work done with nobody signed in be done as one person: what they may see and do decides
/// what it finds, exactly as if they had asked for it themselves.
/// </summary>
public class AsUser : ITransientDependency
{
    private readonly Volo.Abp.Identity.IdentityUserManager _users;
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _principals;
    private readonly ICurrentPrincipalAccessor _accessor;

    public AsUser(Volo.Abp.Identity.IdentityUserManager users, IUserClaimsPrincipalFactory<IdentityUser> principals, ICurrentPrincipalAccessor accessor)
    {
        _users = users;
        _principals = principals;
        _accessor = accessor;
    }

    /// <summary>The person, in the current tenant; null when there is no such account or it is not active.</summary>
    public virtual async Task<IdentityUser?> FindAsync(Guid userId)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        return user is { IsActive: true } ? user : null;
    }

    /// <summary>
    /// Until what is returned is disposed, the current user is this person, with the roles they have
    /// now: what signing in would give. Awaited apart from <see cref="PrincipalAsync"/> on purpose: a
    /// change of user made inside an awaited method is undone when that method returns.
    /// </summary>
    public virtual IDisposable Become(ClaimsPrincipal principal) => _accessor.Change(principal);

    public virtual Task<ClaimsPrincipal> PrincipalAsync(IdentityUser user) => _principals.CreateAsync(user);
}

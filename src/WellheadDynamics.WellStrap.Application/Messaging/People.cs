using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using WellheadDynamics.WellStrap.Permissions;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>
/// The people of the current tenant as Messages knows them: what each is called, and whether they can
/// be written to. Someone can be when their account is there and active and they hold Messages, through a
/// role or on their own. It goes by what is granted, not by who is asking.
/// </summary>
public class People : ITransientDependency
{
    /// <summary>The most accounts of one tenant looked through for New.</summary>
    private const int MaxAccounts = 2000;

    private const string RoleProvider = "R";
    private const string UserProvider = "U";

    private readonly IIdentityUserRepository _users;
    private readonly IIdentityRoleRepository _roles;
    private readonly IRepository<PermissionGrant, Guid> _grants;
    private readonly IDataFilter<Volo.Abp.ISoftDelete> _removed;

    public People(IIdentityUserRepository users, IIdentityRoleRepository roles, IRepository<PermissionGrant, Guid> grants, IDataFilter<Volo.Abp.ISoftDelete> removed)
    {
        _users = users;
        _roles = roles;
        _grants = grants;
        _removed = removed;
    }

    /// <summary>What an account is called: its first and last name where it has either, otherwise its sign-in name.</summary>
    public static string NameOf(string? first, string? last, string userName)
    {
        var name = string.Join(' ', new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        return name.Length > 0 ? name : userName;
    }

    /// <summary>Everyone the caller can write to, by any part of their name, in the order of their names.</summary>
    public virtual async Task<List<PersonDto>> WritableAsync(Guid me, string? filter, int max)
    {
        var holders = await HoldersAsync();
        var users = await _users.GetListAsync(maxResultCount: MaxAccounts, includeDetails: true);
        var part = filter?.Trim();
        return users
            .Where(x => x.Id != me)
            .Select(x => Describe(x, holders))
            .Where(x => x.Person.CanBeWritten)
            .Where(x => string.IsNullOrEmpty(part)
                || x.Person.Name.Contains(part, StringComparison.OrdinalIgnoreCase)
                || x.UserName.Contains(part, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Person)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id)
            .Take(max)
            .ToList();
    }

    /// <summary>These people, whoever of them the tenant has ever had: someone removed keeps the name they had.</summary>
    public virtual async Task<Dictionary<Guid, PersonDto>> NamedAsync(IEnumerable<Guid> ids)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<Guid, PersonDto>();
        }

        var holders = await HoldersAsync();
        using (_removed.Disable())
        {
            return (await _users.GetListByIdsAsync(wanted, includeDetails: true)).ToDictionary(x => x.Id, x => Describe(x, holders).Person);
        }
    }

    public virtual async Task<PersonDto?> FindAsync(Guid id) => (await NamedAsync(new[] { id })).GetValueOrDefault(id);

    /// <summary>The caller as support is told of them: their name, roles and address at this moment.</summary>
    public virtual async Task<Asker> AskerAsync(Guid tenantId, Guid me, string organization)
    {
        var user = await _users.GetAsync(me, includeDetails: true);
        var person = Describe(user, await HoldersAsync()).Person;
        return new Asker(tenantId, me, person.Name, organization, person.RolesText, user.Email ?? "");
    }

    /// <summary>Someone the tenant has no record of at all.</summary>
    public static PersonDto Unknown(Guid id) => new() { Id = id, Name = "Someone no longer here", CanBeWritten = false };

    private sealed record Holders(Dictionary<Guid, string> RoleNames, HashSet<string> Roles, HashSet<Guid> Users);

    private async Task<Holders> HoldersAsync()
    {
        var grants = await _grants.GetListAsync(x => x.Name == WellStrapPermissions.Messages);
        var roles = (await _roles.GetListAsync()).ToDictionary(x => x.Id, x => x.Name);
        return new Holders(
            roles,
            grants.Where(x => x.ProviderName == RoleProvider).Select(x => x.ProviderKey).ToHashSet(StringComparer.OrdinalIgnoreCase),
            grants.Where(x => x.ProviderName == UserProvider).Select(x => Guid.TryParse(x.ProviderKey, out var id) ? id : Guid.Empty).ToHashSet());
    }

    private static (PersonDto Person, string UserName) Describe(IdentityUser user, Holders holders)
    {
        var roles = user.Roles.Select(x => holders.RoleNames.GetValueOrDefault(x.RoleId)).Where(x => x != null).Select(x => x!).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        var holds = holders.Users.Contains(user.Id) || roles.Any(holders.Roles.Contains);
        return (new PersonDto
        {
            Id = user.Id,
            Name = NameOf(user.Name, user.Surname, user.UserName),
            RolesText = string.Join(", ", roles),
            CanBeWritten = !user.IsDeleted && user.IsActive && holds
        }, user.UserName);
    }
}

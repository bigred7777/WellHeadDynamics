using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Access;

/// <summary>Limits users to part of the tenant. Managing it needs the permission to edit users.</summary>
[Authorize]
public class UserAccessAppService : WellStrapAppService, IUserAccessAppService
{
    private static readonly AccessKind[] Kinds =
    {
        AccessKind.Operator, AccessKind.Lease, AccessKind.Route, AccessKind.Battery, AccessKind.Foreman, AccessKind.Superintendent,
        AccessKind.AreaOffice, AccessKind.Engineer, AccessKind.WellGroup, AccessKind.Status, AccessKind.Well
    };

    /// <summary>How many wells a search for wells to name gives at most.</summary>
    public const int MostWellsFound = 20;

    private readonly IRepository<UserAccess, Guid> _users;
    private readonly IRepository<UserAccessAssignment, Guid> _assigned;
    private readonly IIdentityUserRepository _identityUsers;
    private readonly IRepository<Operator, Guid> _operators;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly AccessScope _scope;

    public UserAccessAppService(
        IRepository<UserAccess, Guid> users,
        IRepository<UserAccessAssignment, Guid> assigned,
        IIdentityUserRepository identityUsers,
        IRepository<Operator, Guid> operators,
        IRepository<Lease, Guid> leases,
        IRepository<Battery, Guid> batteries,
        IRepository<ListItem, Guid> items,
        IRepository<Well, Guid> wells,
        IRepository<CompletionStatus, Guid> statuses,
        AccessScope scope)
    {
        _users = users;
        _assigned = assigned;
        _identityUsers = identityUsers;
        _operators = operators;
        _leases = leases;
        _batteries = batteries;
        _items = items;
        _wells = wells;
        _statuses = statuses;
        _scope = scope;
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<ListResultDto<UserAccessSummaryDto>> GetListAsync()
    {
        var limited = (await _users.GetListAsync(x => x.IsLimited)).Select(x => x.UserId).ToList();
        var counts = (await _assigned.GetListAsync(x => limited.Contains(x.UserId)))
            .GroupBy(x => x.UserId).ToDictionary(x => x.Key, x => x.GroupBy(a => a.Kind).ToDictionary(k => k.Key, k => k.Count()));
        int Count(Guid userId, AccessKind kind) => counts.TryGetValue(userId, out var by) && by.TryGetValue(kind, out var n) ? n : 0;
        return new ListResultDto<UserAccessSummaryDto>(limited.Select(x => new UserAccessSummaryDto
        {
            UserId = x,
            IsLimited = true,
            Operators = Count(x, AccessKind.Operator),
            Leases = Count(x, AccessKind.Lease),
            Routes = Count(x, AccessKind.Route),
            Batteries = Count(x, AccessKind.Battery),
            Foremen = Count(x, AccessKind.Foreman),
            Superintendents = Count(x, AccessKind.Superintendent),
            AreaOffices = Count(x, AccessKind.AreaOffice),
            Engineers = Count(x, AccessKind.Engineer),
            WellGroups = Count(x, AccessKind.WellGroup),
            Statuses = Count(x, AccessKind.Status),
            Wells = Count(x, AccessKind.Well)
        }).ToList());
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<UserAccessDto> GetAsync(Guid id)
    {
        await CheckUserAsync(id);
        var selection = await _scope.OfUserAsync(id);
        return new UserAccessDto
        {
            UserId = id,
            IsLimited = selection.IsLimited,
            OperatorIds = selection.Of(AccessKind.Operator).ToList(),
            LeaseIds = selection.Of(AccessKind.Lease).ToList(),
            RouteIds = selection.Of(AccessKind.Route).ToList(),
            BatteryIds = selection.Of(AccessKind.Battery).ToList(),
            ForemanIds = selection.Of(AccessKind.Foreman).ToList(),
            SuperintendentIds = selection.Of(AccessKind.Superintendent).ToList(),
            AreaOfficeIds = selection.Of(AccessKind.AreaOffice).ToList(),
            EngineerIds = selection.Of(AccessKind.Engineer).ToList(),
            WellGroupIds = selection.Of(AccessKind.WellGroup).ToList(),
            StatusIds = selection.Of(AccessKind.Status).ToList(),
            WellIds = selection.Of(AccessKind.Well).ToList(),
            Wells = await NamedWellsAsync(selection.Of(AccessKind.Well))
        };
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<UserAccessDto> UpdateAsync(Guid id, UserAccessDto input)
    {
        await CheckUserAsync(id);
        if (CurrentUser.Id == id)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Access.NotYourOwn);
        }

        var wanted = Pairs(input);
        await CheckTargetsAsync(wanted);

        var access = await _users.FirstOrDefaultAsync(x => x.UserId == id);
        if (access == null)
        {
            await _users.InsertAsync(new UserAccess(GuidGenerator.Create(), id, CurrentTenant.Id) { IsLimited = input.IsLimited }, autoSave: true);
        }
        else
        {
            access.IsLimited = input.IsLimited;
            await _users.UpdateAsync(access, autoSave: true);
        }

        var stored = await _assigned.GetListAsync(x => x.UserId == id);
        var gone = stored.Where(x => !wanted.Contains((x.Kind, x.TargetId))).ToList();
        var have = stored.Select(x => (x.Kind, x.TargetId)).ToHashSet();
        if (gone.Count > 0)
        {
            await _assigned.DeleteManyAsync(gone, autoSave: true);
        }

        var added = wanted.Where(x => !have.Contains(x))
            .Select(x => new UserAccessAssignment(GuidGenerator.Create(), id, x.Kind, x.Id, CurrentTenant.Id)).ToList();
        if (added.Count > 0)
        {
            await _assigned.InsertManyAsync(added, autoSave: true);
        }

        return await GetAsync(id);
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<AccessPreviewDto> PreviewAsync(UserAccessDto input)
    {
        var selection = new AccessSelection(input.IsLimited, AccessScope.Group(Pairs(input)));
        var wells = await _scope.VisibleWellIdsAsync(selection);
        var batteries = await _scope.VisibleBatteryIdsAsync(selection);
        return new AccessPreviewDto
        {
            Wells = wells?.Count ?? (int)await _wells.GetCountAsync(),
            Batteries = batteries?.Count ?? (int)await _batteries.GetCountAsync()
        };
    }

    public async Task<MyAccessDto> GetMineAsync()
    {
        var selection = await _scope.CurrentAsync();
        var result = new MyAccessDto { IsLimited = selection.IsLimited };
        if (!selection.IsLimited)
        {
            return result;
        }

        foreach (var kind in Kinds)
        {
            var ids = selection.Of(kind);
            if (ids.Count == 0)
            {
                continue;
            }

            var names = kind switch
            {
                AccessKind.Operator => (await _operators.GetListAsync(x => ids.Contains(x.Id))).Select(x => x.Name),
                AccessKind.Lease => (await _leases.GetListAsync(x => ids.Contains(x.Id))).Select(x => x.Name),
                AccessKind.Battery => (await _batteries.GetListAsync(x => ids.Contains(x.Id))).Select(x => x.Name),
                AccessKind.Status => (await _statuses.GetListAsync(x => ids.Contains(x.Id))).Select(x => x.Name),
                // Their own wells: named in full, since the note has no lease column to put beside them.
                AccessKind.Well => (await WellsAsync((await _wells.GetQueryableAsync()).Where(x => ids.Contains(x.Id)), int.MaxValue))
                    .Select(x => $"{x.LeaseName} # {x.Name}"),
                _ => (await _items.GetListAsync(x => ids.Contains(x.Id))).Select(x => x.Name)
            };
            result.Assigned.AddRange(names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => new AccessNameDto { Kind = kind, Name = x }));
        }

        return result;
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<ListResultDto<AccessWellDto>> GetWellsAsync(string? filter)
    {
        var text = filter?.Trim() ?? "";
        if (text.Length < 2)
        {
            return new ListResultDto<AccessWellDto>(new List<AccessWellDto>());
        }

        // The well list's own search, so that what is found here is what the Wells page would find.
        var (_, rows) = await LazyServiceProvider.LazyGetRequiredService<IWellListQuery>().GetAsync(
            new WellListFilter(text, OnlyWellIds: await _scope.VisibleWellIdsAsync()), WellListSort.LeaseName, false, 0, MostWellsFound);
        return new ListResultDto<AccessWellDto>(
            rows.Select(x => new AccessWellDto { Id = x.Id, Name = x.WellNumber, LeaseName = x.LeaseName }).ToList());
    }

    /// <summary>The wells named in someone's access, for showing: with a name where the reader can see the well themselves.</summary>
    private async Task<List<AccessWellDto>> NamedWellsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
        {
            return new List<AccessWellDto>();
        }

        var idList = ids.ToList();
        var seen = await WellsAsync((await VisibleWellsAsync()).Where(x => idList.Contains(x.Id)), int.MaxValue);
        var known = seen.Select(x => x.Id).ToHashSet();
        return seen.Concat(idList.Where(x => !known.Contains(x)).OrderBy(x => x).Select(x => new AccessWellDto { Id = x })).ToList();
    }

    /// <summary>The wells the caller can see themselves.</summary>
    private async Task<IQueryable<Well>> VisibleWellsAsync()
    {
        var wells = await _wells.GetQueryableAsync();
        var visible = await _scope.VisibleWellIdsAsync();
        return visible == null ? wells : wells.Where(x => visible.Contains(x.Id));
    }

    /// <summary>Wells with their lease's name, by lease and then number.</summary>
    private async Task<List<AccessWellDto>> WellsAsync(IQueryable<Well> wells, int atMost)
    {
        var leases = await _leases.GetQueryableAsync();
        var query = wells.Join(leases, w => w.LeaseId, l => l.Id, (w, l) => new AccessWellDto { Id = w.Id, Name = w.WellNumber, LeaseName = l.Name })
            .OrderBy(x => x.LeaseName).ThenBy(x => x.Name).Take(atMost);
        return await AsyncExecuter.ToListAsync(query);
    }

    private async Task CheckUserAsync(Guid id)
    {
        if (await _identityUsers.FindAsync(id) == null)
        {
            throw new EntityNotFoundException(typeof(IdentityUser), id);
        }
    }

    private static HashSet<(AccessKind Kind, Guid Id)> Pairs(UserAccessDto input)
    {
        var pairs = new HashSet<(AccessKind, Guid)>();
        void Add(AccessKind kind, List<Guid>? ids) => pairs.UnionWith((ids ?? new List<Guid>()).Select(x => (kind, x)));
        Add(AccessKind.Operator, input.OperatorIds);
        Add(AccessKind.Lease, input.LeaseIds);
        Add(AccessKind.Route, input.RouteIds);
        Add(AccessKind.Battery, input.BatteryIds);
        Add(AccessKind.Foreman, input.ForemanIds);
        Add(AccessKind.Superintendent, input.SuperintendentIds);
        Add(AccessKind.AreaOffice, input.AreaOfficeIds);
        Add(AccessKind.Engineer, input.EngineerIds);
        Add(AccessKind.WellGroup, input.WellGroupIds);
        Add(AccessKind.Status, input.StatusIds);
        Add(AccessKind.Well, input.WellIds);
        return pairs;
    }

    /// <summary>Everything assigned must be a record of this tenant, of the kind it is assigned as.</summary>
    private async Task CheckTargetsAsync(HashSet<(AccessKind Kind, Guid Id)> wanted)
    {
        foreach (var kind in Kinds)
        {
            var ids = wanted.Where(x => x.Kind == kind).Select(x => x.Id).ToList();
            if (ids.Count == 0)
            {
                continue;
            }

            var found = kind switch
            {
                AccessKind.Operator => await _operators.CountAsync(x => ids.Contains(x.Id)),
                AccessKind.Lease => await _leases.CountAsync(x => ids.Contains(x.Id)),
                AccessKind.Battery => await _batteries.CountAsync(x => ids.Contains(x.Id)),
                AccessKind.Route => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.Route),
                AccessKind.Foreman => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.Foreman),
                AccessKind.Superintendent => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.Superintendent),
                AccessKind.AreaOffice => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.AreaOffice),
                AccessKind.Engineer => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.Engineer),
                AccessKind.WellGroup => await _items.CountAsync(x => ids.Contains(x.Id) && x.Kind == ListKind.WellGroup),
                AccessKind.Status => await _statuses.CountAsync(x => ids.Contains(x.Id)),
                AccessKind.Well => await _wells.CountAsync(x => ids.Contains(x.Id)),
                _ => 0
            };
            if (found != ids.Count)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Access.UnknownAssignment);
            }
        }
    }
}

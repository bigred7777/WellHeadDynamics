using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>
/// What a selection reaches, worked out the plain way: every completion and every history row is read
/// and sorted out in memory. This is how the product did it through stage 17, kept here word for word
/// as the answer the faster method must give. The five kinds stage 26 added are worked out the same
/// plain way: from the row in force, from the well's own group, and from the wells named.
/// </summary>
internal static class ReferenceReach
{
    public static async Task<(HashSet<Guid> Wells, HashSet<Guid> Batteries, HashSet<Guid> Leases)> ReachAsync(
        IServiceProvider services, AccessSelection selection, DateOnly today)
    {
        var allWells = await services.GetRequiredService<IRepository<Well, Guid>>().GetListAsync();
        var allLeases = await services.GetRequiredService<IRepository<Lease, Guid>>().GetListAsync();
        var allBatteries = await services.GetRequiredService<IRepository<Battery, Guid>>().GetListAsync();
        var allCompletions = await services.GetRequiredService<IRepository<Completion, Guid>>().GetListAsync();
        var allHistory = await services.GetRequiredService<IRepository<CompletionAssignment, Guid>>().GetListAsync();

        var wells = new HashSet<Guid>();
        var batteries = new HashSet<Guid>(selection.Of(AccessKind.Battery));
        var leases = new HashSet<Guid>(selection.Of(AccessKind.Lease));
        var operators = selection.Of(AccessKind.Operator);
        var routes = selection.Of(AccessKind.Route);
        leases.UnionWith(allLeases.Where(x => operators.Contains(x.OperatorId)).Select(x => x.Id));
        if (selection.IsEmpty)
        {
            return (wells, batteries, leases);
        }

        wells.UnionWith(allWells.Where(x => leases.Contains(x.LeaseId)).Select(x => x.Id));
        wells.UnionWith(allWells.Where(x => x.WellGroupId != null && selection.Of(AccessKind.WellGroup).Contains(x.WellGroupId.Value)).Select(x => x.Id));
        wells.UnionWith(allWells.Where(x => selection.Of(AccessKind.Well).Contains(x.Id)).Select(x => x.Id));

        var current = allHistory.Where(x => x.EffectiveDate <= today)
            .GroupBy(x => x.CompletionId).ToDictionary(x => x.Key, x => x.OrderByDescending(a => a.EffectiveDate).First());
        var wellOf = allCompletions.ToDictionary(x => x.Id, x => x.WellId);
        foreach (var (completionId, now) in current)
        {
            if ((Names(selection, now.RouteId, now.BatteryId, now.ForemanId, now.SuperintendentId) || NamesMore(selection, now)) && wellOf.TryGetValue(completionId, out var wellId))
            {
                wells.Add(wellId);
            }
        }

        batteries.UnionWith(allBatteries
            .Where(x => (x.RouteId != null && routes.Contains(x.RouteId.Value)) || operators.Contains(x.OperatorId)).Select(x => x.Id));
        foreach (var (completionId, now) in current)
        {
            if (now.BatteryId != null && wellOf.TryGetValue(completionId, out var wellId) && wells.Contains(wellId))
            {
                batteries.Add(now.BatteryId.Value);
            }
        }

        leases.UnionWith(allWells.Where(x => wells.Contains(x.Id)).Select(x => x.LeaseId));
        return (wells, batteries, leases);
    }

    private static bool Names(AccessSelection selection, Guid? routeId, Guid? batteryId, Guid? foremanId, Guid? superintendentId) =>
        (routeId != null && selection.Of(AccessKind.Route).Contains(routeId.Value))
        || (batteryId != null && selection.Of(AccessKind.Battery).Contains(batteryId.Value))
        || (foremanId != null && selection.Of(AccessKind.Foreman).Contains(foremanId.Value))
        || (superintendentId != null && selection.Of(AccessKind.Superintendent).Contains(superintendentId.Value));

    private static bool NamesMore(AccessSelection selection, CompletionAssignment now) =>
        (now.AreaOfficeId != null && selection.Of(AccessKind.AreaOffice).Contains(now.AreaOfficeId.Value))
        || (now.EngineerId != null && selection.Of(AccessKind.Engineer).Contains(now.EngineerId.Value))
        || selection.Of(AccessKind.Status).Contains(now.StatusId);
}

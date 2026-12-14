using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;

namespace WellheadDynamics.WellStrap.Wells;

[Authorize(WellStrapPermissions.Wells.Default)]
public partial class WellsAppService : WellStrapAppService, IWellsAppService
{
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<Wellbore, Guid> _wellbores;
    private readonly IRepository<Completion, Guid> _completions;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Operator, Guid> _operators;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly IRepository<CompletionClass, Guid> _classes;
    private readonly IRepository<LiftType, Guid> _liftTypes;
    private readonly WellManager _wellManager;
    private readonly CompletionManager _completionManager;

    public WellsAppService(
        IRepository<Well, Guid> wells,
        IRepository<Wellbore, Guid> wellbores,
        IRepository<Completion, Guid> completions,
        IRepository<Lease, Guid> leases,
        IRepository<Operator, Guid> operators,
        IRepository<Battery, Guid> batteries,
        IRepository<ListItem, Guid> items,
        IRepository<CompletionStatus, Guid> statuses,
        IRepository<CompletionClass, Guid> classes,
        IRepository<LiftType, Guid> liftTypes,
        WellManager wellManager,
        CompletionManager completionManager)
    {
        _wells = wells;
        _wellbores = wellbores;
        _completions = completions;
        _leases = leases;
        _operators = operators;
        _batteries = batteries;
        _items = items;
        _statuses = statuses;
        _classes = classes;
        _liftTypes = liftTypes;
        _wellManager = wellManager;
        _completionManager = completionManager;
    }

    private WellDetailCleaner Cleaner => LazyServiceProvider.GetRequiredService<WellDetailCleaner>();

    /// <summary>
    /// A completion's status, class and battery over time decide which battery's production it shares
    /// and whether it gets any: every change to that history has the batteries it touches allocated again.
    /// </summary>
    private AllocationTriggers Allocation => LazyServiceProvider.GetRequiredService<AllocationTriggers>();

    private static List<Guid> BatteriesOf(Completion completion) =>
        completion.Assignments.Where(x => x.BatteryId != null).Select(x => x.BatteryId!.Value).Distinct().ToList();

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> CreateAsync(CreateWellDto input)
    {
        // Everything is checked before anything is written, so a refusal leaves nothing behind.
        var well = await _wellManager.CreateAsync(input.LeaseId, input.WellNumber, input.ApiNumber);
        await ApplyAsync(well, input);
        var wellbore = well.Wellbores.Single();
        Apply(wellbore, input.Wellbore);

        var completion = await _completionManager.CreateAsync(
            well, wellbore.Id, input.Completion.Name, input.Assignment.EffectiveDate, ToValues(input.Assignment));
        await ApplyAsync(completion, input.Completion);
        FirstInterests(completion, input.Completion, input.Assignment.EffectiveDate);
        if (!await Scope.WouldSeeAsync(well, new[] { completion }))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Access.OutsideYourAccess);
        }

        await _wells.InsertAsync(well, autoSave: true);
        await _completions.InsertAsync(completion, autoSave: true);
        await Allocation.AssignmentsChangedAsync(completion.Id, input.Assignment.EffectiveDate, Array.Empty<Guid>());
        return await BuildAsync(well, new[] { completion });
    }

    public async Task<WellOverviewDto> GetAsync(Guid id)
    {
        return await BuildAsync(await Scope.WellAsync(id));
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> UpdateAsync(Guid id, UpdateWellDto input)
    {
        var well = await Scope.WellAsync(id);
        await _wellManager.MoveToLeaseAsync(well, input.LeaseId);
        await _wellManager.ChangeIdentityAsync(well, input.WellNumber, input.ApiNumber);
        await ApplyAsync(well, input);
        await CheckStaysAsync(well, input.ConfirmLeavesAccess);
        await _wells.UpdateAsync(well, autoSave: true);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Delete)]
    public async Task DeleteAsync(Guid id)
    {
        var well = await Scope.WellAsync(id);
        var completions = await _completions.GetListAsync(x => x.WellId == id, includeDetails: false);
        var batteries = await Allocation.BatteriesOfAsync(completions.Select(x => x.Id).ToList());
        await Cleaner.DeleteForWellAsync(id, completions.Select(x => x.Id));
        await _completions.DeleteManyAsync(completions, autoSave: true);
        await _wellbores.DeleteManyAsync(well.Wellbores.ToList(), autoSave: true);
        await _wells.DeleteAsync(well, autoSave: true);
        await LazyServiceProvider.GetRequiredService<WellheadDynamics.WellStrap.Access.AccessCleaner>().RemoveAsync(WellheadDynamics.WellStrap.Access.AccessKind.Well, id);
        await Allocation.BatteriesChangedAsync(batteries, DateOnly.MinValue);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> AddWellboreAsync(Guid id, SaveWellboreDto input)
    {
        var well = await Scope.WellAsync(id);
        var wellbore = well.AddWellbore(GuidGenerator.Create());
        Apply(wellbore, input);
        well.SetWellboreParent(wellbore.Id, input.ParentWellboreId);
        await _wellbores.InsertAsync(wellbore, autoSave: true);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> UpdateWellboreAsync(Guid id, Guid wellboreId, SaveWellboreDto input)
    {
        var well = await Scope.WellAsync(id);
        Apply(well.GetWellbore(wellboreId), input);
        well.SetWellboreParent(wellboreId, input.ParentWellboreId);
        await _wells.UpdateAsync(well, autoSave: true);
        return await BuildAsync(well);
    }

    /// <summary>
    /// How to find the wellbore, and nothing else about it: the two things someone in the field corrects.
    /// </summary>
    public async Task<WellOverviewDto> UpdateWellboreLocationAsync(Guid id, Guid wellboreId, SaveWellboreLocationDto input)
    {
        await CheckAnyAsync(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Edit);
        var well = await Scope.WellAsync(id);
        var wellbore = well.GetWellbore(wellboreId);
        wellbore.GeneralLocation = Clean(input.GeneralLocation);
        wellbore.DrivingDirections = Clean(input.DrivingDirections);
        await _wells.UpdateAsync(well, autoSave: true);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Delete)]
    public async Task<WellOverviewDto> DeleteWellboreAsync(Guid id, Guid wellboreId, bool confirmLeavesAccess = false)
    {
        var well = await Scope.WellAsync(id);
        var wellbore = well.GetWellbore(wellboreId);
        well.RemoveWellbore(wellboreId);
        var completions = await _completions.GetListAsync(x => x.WellboreId == wellboreId, includeDetails: false);
        await CheckStaysAsync(well, confirmLeavesAccess, without: completions.Select(x => x.Id).ToHashSet());
        var batteries = await Allocation.BatteriesOfAsync(completions.Select(x => x.Id).ToList());
        await Cleaner.DeleteForWellboreAsync(wellboreId, completions.Select(x => x.Id));
        await _completions.DeleteManyAsync(completions, autoSave: true);
        await _wellbores.DeleteAsync(wellbore, autoSave: true);
        await Allocation.BatteriesChangedAsync(batteries, DateOnly.MinValue);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> AddCompletionAsync(Guid id, Guid wellboreId, SaveCompletionDto input)
    {
        var well = await Scope.WellAsync(id);
        if (input.FirstAssignment == null)
        {
            throw new UserFriendlyException(L["WellStrap:Completions:FirstAssignmentRequired"]);
        }

        var completion = await _completionManager.CreateAsync(
            well, wellboreId, input.Name, input.FirstAssignment.EffectiveDate, ToValues(input.FirstAssignment));
        await ApplyAsync(completion, input);
        FirstInterests(completion, input, input.FirstAssignment.EffectiveDate);
        await _completions.InsertAsync(completion, autoSave: true);
        await Allocation.AssignmentsChangedAsync(completion.Id, input.FirstAssignment.EffectiveDate, Array.Empty<Guid>());
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> UpdateCompletionAsync(Guid id, Guid completionId, SaveCompletionDto input)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        await ApplyAsync(completion, input);
        await _completions.UpdateAsync(completion, autoSave: true);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Delete)]
    public async Task<WellOverviewDto> DeleteCompletionAsync(Guid id, Guid completionId, bool confirmLeavesAccess = false)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        await _completionManager.CheckCanDeleteAsync(completion);
        await CheckStaysAsync(well, confirmLeavesAccess, without: new HashSet<Guid> { completionId });
        var batteries = BatteriesOf(completion);
        await Cleaner.DeleteForCompletionAsync(completionId);
        await _completions.DeleteAsync(completionId, autoSave: true);
        await Allocation.BatteriesChangedAsync(batteries, DateOnly.MinValue);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> RecordChangeAsync(Guid id, Guid completionId, SaveAssignmentDto input)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        var batteries = BatteriesOf(completion);
        await _completionManager.RecordChangeAsync(completion, input.EffectiveDate, ToValues(input));
        await CheckStaysAsync(well, input.ConfirmLeavesAccess);
        await _completions.UpdateAsync(completion, autoSave: true);
        await Allocation.AssignmentsChangedAsync(completionId, input.EffectiveDate, batteries);
        return await BuildAsync(well);
    }

    /// <summary>
    /// A new status and nothing else: the row in force on the date is copied and only its status and
    /// comment are replaced, so the well's battery, route and people are out of the caller's reach.
    /// The change itself is the full change, with its rules about dates and its effect on allocation.
    /// </summary>
    public async Task<WellOverviewDto> ChangeStatusAsync(Guid id, Guid completionId, ChangeStatusDto input)
    {
        await CheckAnyAsync(WellStrapPermissions.Wells.Status, WellStrapPermissions.Wells.Edit);
        var (well, completion) = await GetPairAsync(id, completionId);

        var inForce = completion.Assignments.Where(x => x.EffectiveDate <= input.EffectiveDate).OrderByDescending(x => x.EffectiveDate).FirstOrDefault()
            ?? throw new BusinessException(WellStrapDomainErrorCodes.Wells.StatusBeforeFirstRecord);

        // Someone who may edit wells may set any status; someone who may only change status, those left open to them.
        if (!await LazyServiceProvider.GetRequiredService<Volo.Abp.Authorization.Permissions.IPermissionChecker>().IsGrantedAsync(WellStrapPermissions.Wells.Edit))
        {
            var status = await _statuses.FindAsync(input.StatusId);
            if (status is { StatusOnlyMaySet: false })
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Wells.StatusNotAllowed).WithData("Status", status.Name);
            }
        }

        var batteries = BatteriesOf(completion);
        await _completionManager.RecordChangeAsync(
            completion, input.EffectiveDate, inForce.ToValues() with { StatusId = input.StatusId, Comments = input.Comments });

        // A user limited by status can change a well out of their own access this way.
        await CheckStaysAsync(well, input.ConfirmLeavesAccess);
        await _completions.UpdateAsync(completion, autoSave: true);
        await Allocation.AssignmentsChangedAsync(completionId, input.EffectiveDate, batteries);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> RecordInterestAsync(Guid id, Guid completionId, SaveInterestDto input)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        completion.RecordInterest(GuidGenerator.Create(), input.EffectiveDate, ToInterests(input), input.Comments, TenantClock.Today);
        await _completions.UpdateAsync(completion, autoSave: true);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> CorrectInterestAsync(Guid id, Guid completionId, Guid entryId, SaveInterestDto input)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        completion.CorrectInterest(entryId, input.EffectiveDate, ToInterests(input), input.Comments, TenantClock.Today);
        await _completions.UpdateAsync(completion, autoSave: true);
        return await BuildAsync(well);
    }

    /// <summary>Taking an entry away is editing the completion's interests, so it takes Edit, not Delete wells.</summary>
    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> DeleteInterestAsync(Guid id, Guid completionId, Guid entryId)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        completion.RemoveInterest(entryId);
        await _completions.UpdateAsync(completion, autoSave: true);
        return await BuildAsync(well);
    }

    private static Interests ToInterests(SaveInterestDto input) => new(input.WorkingInterest, input.NetOilInterest, input.NetGasInterest);

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellOverviewDto> CorrectAssignmentAsync(
        Guid id, Guid completionId, Guid assignmentId, SaveAssignmentDto input)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        var batteries = BatteriesOf(completion);
        var was = completion.Assignments.FirstOrDefault(x => x.Id == assignmentId)?.EffectiveDate ?? input.EffectiveDate;
        await _completionManager.CorrectAsync(completion, assignmentId, input.EffectiveDate, ToValues(input));
        await CheckStaysAsync(well, input.ConfirmLeavesAccess);
        await _completions.UpdateAsync(completion, autoSave: true);
        await Allocation.AssignmentsChangedAsync(completionId, was < input.EffectiveDate ? was : input.EffectiveDate, batteries);
        return await BuildAsync(well);
    }

    [Authorize(WellStrapPermissions.Wells.Delete)]
    public async Task<WellOverviewDto> DeleteAssignmentAsync(Guid id, Guid completionId, Guid assignmentId, bool confirmLeavesAccess = false)
    {
        var (well, completion) = await GetPairAsync(id, completionId);
        var batteries = BatteriesOf(completion);
        var from = completion.Assignments.FirstOrDefault(x => x.Id == assignmentId)?.EffectiveDate;
        completion.RemoveAssignment(assignmentId);
        await CheckStaysAsync(well, confirmLeavesAccess);
        await _completions.UpdateAsync(completion, autoSave: true);
        if (from != null)
        {
            await Allocation.AssignmentsChangedAsync(completionId, from.Value, batteries);
        }
        return await BuildAsync(well);
    }

    /// <summary>
    /// Someone limited is about to save a change. If the well, as it now stands in memory, would no
    /// longer be in their access, the change is refused until they have said they know; the screen asks
    /// and sends the change again. Completions being deleted are left out of the reckoning.
    /// </summary>
    private async Task CheckStaysAsync(Well well, bool confirmed, HashSet<Guid>? without = null)
    {
        if (confirmed || !(await Scope.CurrentAsync()).IsLimited)
        {
            return;
        }

        // The repository hands back the tracked completions, so the one just changed is as changed.
        var completions = (await _completions.GetListAsync(x => x.WellId == well.Id, includeDetails: true))
            .Where(x => without == null || !without.Contains(x.Id));
        if (!await Scope.WouldSeeAsync(well, completions))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Access.WouldLeaveYourAccess);
        }
    }

    private async Task<(Well well, Completion completion)> GetPairAsync(Guid wellId, Guid completionId)
    {
        var well = await Scope.WellAsync(wellId);
        var completion = await _completions.GetAsync(completionId);
        if (completion.WellId != wellId)
        {
            throw new EntityNotFoundException(typeof(Completion), completionId);
        }

        return (well, completion);
    }

    private async Task ApplyAsync(Well well, WellFieldsDto input)
    {
        if (input.WellGroupId is { } groupId && groupId != well.WellGroupId)
        {
            var group = await _items.FindAsync(groupId);
            if (group == null || group.Kind != ListKind.WellGroup || !group.IsActive)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Wells.UnknownWellGroup);
            }
        }

        well.WellGroupId = input.WellGroupId;
        well.SetState(input.State);
        well.OfficialWellNumber = Clean(input.OfficialWellNumber);
        well.County = Clean(input.County);
        well.CompanyWellId = Clean(input.CompanyWellId);
        well.RegulatoryId = Clean(input.RegulatoryId);
        well.AuxId1 = Clean(input.AuxId1);
        well.AuxId2 = Clean(input.AuxId2);
        well.Comments = Clean(input.Comments);
    }

    private static void Apply(Wellbore wellbore, SaveWellboreDto input)
    {
        wellbore.SetCoordinates(input.Latitude, input.Longitude);
        wellbore.SetDepths(input.TotalDepth, input.PlugBackDepth);
        wellbore.Name = Clean(input.Name);
        wellbore.Section = Clean(input.Section);
        wellbore.Block = Clean(input.Block);
        wellbore.Survey = Clean(input.Survey);
        wellbore.FootageCalls = Clean(input.FootageCalls);
        wellbore.GeneralLocation = Clean(input.GeneralLocation);
        wellbore.DrivingDirections = Clean(input.DrivingDirections);
        wellbore.GroundElevation = input.GroundElevation;
        wellbore.KellyBushingHeight = input.KellyBushingHeight;
        wellbore.DepthReference = input.DepthReference;
        wellbore.KickOffPoint = input.KickOffPoint;
        wellbore.SpudDate = input.SpudDate;
        wellbore.TotalDepthDate = input.TotalDepthDate;
        wellbore.ProposedDepth = input.ProposedDepth;
        wellbore.EndOfCurve = input.EndOfCurve;
        wellbore.IsHorizontal = input.IsHorizontal;
        wellbore.Comments = Clean(input.Comments);
    }

    /// <summary>
    /// The interests given with a new completion become its first entry, dated with its first record.
    /// On a completion that exists they are not read: its interests change through their own history.
    /// </summary>
    private void FirstInterests(Completion completion, CompletionFieldsDto input, DateOnly from)
    {
        var interests = new Interests(input.WorkingInterest, input.NetOilInterest, input.NetGasInterest);
        if (interests != InterestRules.None)
        {
            completion.RecordInterest(GuidGenerator.Create(), from, interests, null, TenantClock.Today);
        }
    }

    private async Task ApplyAsync(Completion completion, CompletionFieldsDto input)
    {
        await _completionManager.SetFieldAsync(completion, input.FieldId);
        completion.Name = Clean(input.Name);
        completion.RegulatoryId = Clean(input.RegulatoryId);
        completion.RegulatoryLeaseName = Clean(input.RegulatoryLeaseName);
        completion.RegulatoryWellNumber = Clean(input.RegulatoryWellNumber);
        completion.OilGravity = input.OilGravity;
        completion.WaterSpecificGravity = input.WaterSpecificGravity;
        completion.GasSpecificGravity = input.GasSpecificGravity;
        completion.AuxId1 = Clean(input.AuxId1);
        completion.AuxId2 = Clean(input.AuxId2);
        completion.Comments = Clean(input.Comments);
    }

    private static AssignmentValues ToValues(SaveAssignmentDto x) => new(
        x.StatusId, x.ClassId, x.LiftTypeId, x.BatteryId, x.AreaOfficeId, x.SuperintendentId,
        x.ForemanId, x.EngineerId, x.RouteId, x.Comments);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Building the overview

    private async Task<WellOverviewDto> BuildAsync(Well well, IReadOnlyCollection<Completion>? completions = null)
    {
        completions ??= await _completions.GetListAsync(x => x.WellId == well.Id, includeDetails: true);

        var lease = await _leases.GetAsync(well.LeaseId);
        var op = await _operators.GetAsync(lease.OperatorId);

        var assignments = completions.SelectMany(x => x.Assignments).ToList();
        var itemIds = assignments
            .SelectMany(a => new[] { a.AreaOfficeId, a.SuperintendentId, a.ForemanId, a.EngineerId, a.RouteId })
            .Concat(completions.Select(c => c.FieldId))
            .Append(well.WellGroupId)
            .Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var items = (await _items.GetListAsync(x => itemIds.Contains(x.Id)))
            .ToDictionary(x => x.Id, x => new NamedRef { Id = x.Id, Name = x.Name, IsActive = x.IsActive });

        var statuses = (await _statuses.GetListAsync())
            .ToDictionary(x => x.Id, x => new NamedRef { Id = x.Id, Name = x.Name, IsActive = x.IsActive, Code = x.Code });
        var classes = (await _classes.GetListAsync())
            .ToDictionary(x => x.Id, x => new NamedRef { Id = x.Id, Name = x.Name, IsActive = x.IsActive, Code = x.Code });
        var lifts = (await _liftTypes.GetListAsync())
            .ToDictionary(x => x.Id, x => new NamedRef { Id = x.Id, Name = x.Name, IsActive = x.IsActive, Code = x.Code });
        var batteryIds = assignments.Where(a => a.BatteryId != null).Select(a => a.BatteryId!.Value).Distinct().ToList();
        var batteryRows = await _batteries.GetListAsync(x => batteryIds.Contains(x.Id));
        var batteries = batteryRows.ToDictionary(x => x.Id, x => new NamedRef { Id = x.Id, Name = x.Name, IsActive = x.IsActive });
        var closed = batteryRows.Where(x => x.ClosedThrough != null).ToDictionary(x => x.Id);

        NamedRef? Ref(Dictionary<Guid, NamedRef> source, Guid? id) =>
            id != null && source.TryGetValue(id.Value, out var found) ? found : null;

        AssignmentDto MapAssignment(CompletionAssignment a) => new()
        {
            Id = a.Id,
            EffectiveDate = a.EffectiveDate,
            Status = Ref(statuses, a.StatusId)!,
            Class = Ref(classes, a.ClassId),
            LiftType = Ref(lifts, a.LiftTypeId),
            Battery = Ref(batteries, a.BatteryId),
            AreaOffice = Ref(items, a.AreaOfficeId),
            Superintendent = Ref(items, a.SuperintendentId),
            Foreman = Ref(items, a.ForemanId),
            Engineer = Ref(items, a.EngineerId),
            Route = Ref(items, a.RouteId),
            Comments = a.Comments
        };

        var today = TenantClock.Today;

        CompletionDto MapCompletion(Completion c)
        {
            var history = c.Assignments.OrderByDescending(a => a.EffectiveDate).Select(MapAssignment).ToList();
            var inForce = c.Interests.Where(x => x.EffectiveDate <= today).MaxBy(x => x.EffectiveDate);
            // The battery, of those this completion has flowed to, that gauging is closed furthest through.
            var closedFurthest = c.Assignments.Where(a => a.BatteryId != null && closed.ContainsKey(a.BatteryId.Value))
                .Select(a => closed[a.BatteryId!.Value]).DistinctBy(x => x.Id).OrderByDescending(x => x.ClosedThrough).ThenBy(x => x.Name).FirstOrDefault();
            return new CompletionDto
            {
                Id = c.Id,
                Number = c.Number,
                Name = c.Name,
                FieldId = c.FieldId,
                Field = Ref(items, c.FieldId),
                RegulatoryId = c.RegulatoryId,
                RegulatoryLeaseName = c.RegulatoryLeaseName,
                RegulatoryWellNumber = c.RegulatoryWellNumber,
                WorkingInterest = inForce?.Working,
                NetOilInterest = inForce?.NetOil,
                NetGasInterest = inForce?.NetGas,
                InterestsSince = inForce?.EffectiveDate,
                ClosedThrough = closedFurthest?.ClosedThrough,
                ClosedBatteryName = closedFurthest?.Name,
                Interests = c.Interests.OrderByDescending(x => x.EffectiveDate).Select(x => new InterestEntryDto
                {
                    Id = x.Id, EffectiveDate = x.EffectiveDate, WorkingInterest = x.Working, NetOilInterest = x.NetOil, NetGasInterest = x.NetGas,
                    Comments = x.Comments
                }).ToList(),
                OilGravity = c.OilGravity,
                WaterSpecificGravity = c.WaterSpecificGravity,
                GasSpecificGravity = c.GasSpecificGravity,
                AuxId1 = c.AuxId1,
                AuxId2 = c.AuxId2,
                Comments = c.Comments,
                Current = history[0],
                History = history
            };
        }

        var down = await LazyServiceProvider.GetRequiredService<WellEventManager>().OpenDowntimeAsync(well.Id);
        return new WellOverviewDto
        {
            DownSince = down?.DownFrom,
            DownEventId = down?.Id,
            DownSummary = down?.Summary,
            Id = well.Id,
            LeaseId = well.LeaseId,
            Lease = new NamedRef { Id = lease.Id, Name = lease.Name },
            Operator = new NamedRef { Id = op.Id, Name = op.Name, IsActive = op.IsActive },
            WellNumber = well.WellNumber,
            OfficialWellNumber = well.OfficialWellNumber,
            ApiNumber = well.ApiNumber,
            State = well.State,
            County = well.County,
            CompanyWellId = well.CompanyWellId,
            RegulatoryId = well.RegulatoryId,
            AuxId1 = well.AuxId1,
            AuxId2 = well.AuxId2,
            WellGroupId = well.WellGroupId,
            WellGroup = Ref(items, well.WellGroupId),
            Comments = well.Comments,
            Wellbores = well.Wellbores.OrderBy(x => x.Number).Select(b => new WellboreDto
            {
                Id = b.Id,
                Number = b.Number,
                Name = b.Name,
                Latitude = b.Latitude,
                Longitude = b.Longitude,
                Section = b.Section,
                Block = b.Block,
                Survey = b.Survey,
                FootageCalls = b.FootageCalls,
                GeneralLocation = b.GeneralLocation,
                DrivingDirections = b.DrivingDirections,
                GroundElevation = b.GroundElevation,
                KellyBushingHeight = b.KellyBushingHeight,
                DepthReference = b.DepthReference,
                TotalDepth = b.TotalDepth,
                PlugBackDepth = b.PlugBackDepth,
                KickOffPoint = b.KickOffPoint,
                SpudDate = b.SpudDate,
                TotalDepthDate = b.TotalDepthDate,
                ProposedDepth = b.ProposedDepth,
                ParentWellboreId = b.ParentWellboreId,
                EndOfCurve = b.EndOfCurve,
                IsHorizontal = b.IsHorizontal,
                Comments = b.Comments,
                Completions = completions.Where(c => c.WellboreId == b.Id).OrderBy(c => c.Number).Select(MapCompletion).ToList()
            }).ToList()
        };
    }
}

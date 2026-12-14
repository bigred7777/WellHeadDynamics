using WellheadDynamics.WellStrap.Access;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Regulatory;

namespace WellheadDynamics.WellStrap.Lists;

[Authorize(WellStrapPermissions.Wells.Default)]
public partial class ListsAppService : WellStrapAppService, IListsAppService
{
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly IRepository<CompletionClass, Guid> _classes;
    private readonly IRepository<LiftType, Guid> _liftTypes;
    private readonly IListUsageChecker _usage;

    public ListsAppService(
        IRepository<ListItem, Guid> items,
        IRepository<CompletionStatus, Guid> statuses,
        IRepository<CompletionClass, Guid> classes,
        IRepository<LiftType, Guid> liftTypes,
        IListUsageChecker usage)
    {
        _items = items;
        _statuses = statuses;
        _classes = classes;
        _liftTypes = liftTypes;
        _usage = usage;
    }

    // Name-only lists

    public async Task<ListResultDto<ListItemDto>> GetItemsAsync(ListKind kind, bool includeInactive = false)
    {
        var items = await _items.GetListAsync(x => x.Kind == kind && (includeInactive || x.IsActive));
        return new ListResultDto<ListItemDto>(
            items.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(Map).ToList());
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<ListItemDto> CreateItemAsync(SaveListItemDto input)
    {
        await CheckItemNameAsync(input.Kind, input.Name, null);
        var item = new ListItem(GuidGenerator.Create(), input.Kind, input.Name, CurrentTenant.Id)
        {
            IsActive = input.IsActive,
            SortOrder = input.SortOrder
        };
        await SetDispositionCodesAsync(item, input);
        await _items.InsertAsync(item);
        return Map(item);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<ListItemDto> UpdateItemAsync(Guid id, SaveListItemDto input)
    {
        var item = await _items.GetAsync(id);
        await CheckItemNameAsync(item.Kind, input.Name, id);
        item.SetName(input.Name);
        item.IsActive = input.IsActive;
        item.SortOrder = input.SortOrder;
        await SetDispositionCodesAsync(item, input);
        await _items.UpdateAsync(item);
        return Map(item);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task DeleteItemAsync(Guid id)
    {
        var item = await _items.GetAsync(id);
        ThrowIfInUse(await _usage.IsInUseAsync(item.Kind, id));
        await _items.DeleteAsync(item);

        // Users assigned to a route or a person that no longer exists lose that assignment and stay limited.
        AccessKind? kind = item.Kind switch
        {
            ListKind.Route => AccessKind.Route,
            ListKind.Foreman => AccessKind.Foreman,
            ListKind.Superintendent => AccessKind.Superintendent,
            ListKind.AreaOffice => AccessKind.AreaOffice,
            ListKind.Engineer => AccessKind.Engineer,
            ListKind.WellGroup => AccessKind.WellGroup,
            _ => null
        };
        if (kind != null)
        {
            await LazyServiceProvider.GetRequiredService<AccessCleaner>().RemoveAsync(kind.Value, id);
        }
    }

    /// <summary>
    /// A meter type keeps an oil and a gas disposition code, a run ticket disposition an oil one.
    /// What is sent is what is kept: no code sent takes the code off.
    /// </summary>
    private async Task SetDispositionCodesAsync(ListItem item, SaveListItemDto input)
    {
        var oilAllowed = item.Kind is ListKind.MeterType or ListKind.RunTicketDisposition;
        var gasAllowed = item.Kind == ListKind.MeterType;
        if ((input.OilDispositionCodeId != null && !oilAllowed) || (input.GasDispositionCodeId != null && !gasAllowed))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Regulatory.CodeNotAllowedHere);
        }

        await CheckDispositionCodeAsync(input.OilDispositionCodeId, DispositionProduct.Oil);
        await CheckDispositionCodeAsync(input.GasDispositionCodeId, DispositionProduct.Gas);
        item.OilDispositionCodeId = input.OilDispositionCodeId;
        item.GasDispositionCodeId = input.GasDispositionCodeId;
    }

    private async Task CheckDispositionCodeAsync(Guid? id, DispositionProduct product)
    {
        if (id == null)
        {
            return;
        }

        var code = await LazyServiceProvider.GetRequiredService<IRepository<DispositionCode, Guid>>().FindAsync(id.Value)
            ?? throw new BusinessException(WellStrapDomainErrorCodes.Regulatory.UnknownCode);
        if (code.Product != product)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Regulatory.WrongProduct);
        }
    }

    // Statuses

    public async Task<ListResultDto<CompletionStatusDto>> GetStatusesAsync(bool includeInactive = false)
    {
        var list = await _statuses.GetListAsync(x => includeInactive || x.IsActive);
        return new ListResultDto<CompletionStatusDto>(
            list.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(Map).ToList());
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<CompletionStatusDto> CreateStatusAsync(SaveCompletionStatusDto input)
    {
        await CheckCodedAsync(_statuses, input, null, x => x.Code, x => x.Name);
        var entity = new CompletionStatus(GuidGenerator.Create(), input.Code, input.Name, CurrentTenant.Id);
        Apply(entity, input);
        await _statuses.InsertAsync(entity);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<CompletionStatusDto> UpdateStatusAsync(Guid id, SaveCompletionStatusDto input)
    {
        var entity = await _statuses.GetAsync(id);
        await CheckCodedAsync(_statuses, input, id, x => x.Code, x => x.Name);
        entity.SetCode(input.Code);
        entity.SetName(input.Name);
        var allocationChanges = entity.IsProducing != input.IsProducing || entity.IncludeInAllocation != input.IncludeInAllocation;
        Apply(entity, input);
        await _statuses.UpdateAsync(entity, autoSave: true);
        await AllocateAgainAsync(allocationChanges);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task DeleteStatusAsync(Guid id)
    {
        ThrowIfInUse(await _usage.IsStatusInUseAsync(id));
        await _statuses.DeleteAsync(id);
        await LazyServiceProvider.GetRequiredService<AccessCleaner>().RemoveAsync(AccessKind.Status, id);
    }

    // Classes

    public async Task<ListResultDto<CompletionClassDto>> GetClassesAsync(bool includeInactive = false)
    {
        var list = await _classes.GetListAsync(x => includeInactive || x.IsActive);
        return new ListResultDto<CompletionClassDto>(
            list.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(Map).ToList());
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<CompletionClassDto> CreateClassAsync(SaveCompletionClassDto input)
    {
        await CheckCodedAsync(_classes, input, null, x => x.Code, x => x.Name);
        var entity = new CompletionClass(GuidGenerator.Create(), input.Code, input.Name, CurrentTenant.Id);
        Apply(entity, input);
        await _classes.InsertAsync(entity);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<CompletionClassDto> UpdateClassAsync(Guid id, SaveCompletionClassDto input)
    {
        var entity = await _classes.GetAsync(id);
        await CheckCodedAsync(_classes, input, id, x => x.Code, x => x.Name);
        entity.SetCode(input.Code);
        entity.SetName(input.Name);
        var allocationChanges = entity.IsProducing != input.IsProducing;
        Apply(entity, input);
        await _classes.UpdateAsync(entity, autoSave: true);
        await AllocateAgainAsync(allocationChanges);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task DeleteClassAsync(Guid id)
    {
        ThrowIfInUse(await _usage.IsClassInUseAsync(id));
        await _classes.DeleteAsync(id);
    }

    // Lift types

    public async Task<ListResultDto<LiftTypeDto>> GetLiftTypesAsync(bool includeInactive = false)
    {
        var list = await _liftTypes.GetListAsync(x => includeInactive || x.IsActive);
        return new ListResultDto<LiftTypeDto>(
            list.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(Map).ToList());
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<LiftTypeDto> CreateLiftTypeAsync(SaveLiftTypeDto input)
    {
        await CheckCodedAsync(_liftTypes, input, null, x => x.Code, x => x.Name);
        var entity = new LiftType(GuidGenerator.Create(), input.Code, input.Name, CurrentTenant.Id)
        {
            IsActive = input.IsActive,
            SortOrder = input.SortOrder
        };
        await _liftTypes.InsertAsync(entity);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task<LiftTypeDto> UpdateLiftTypeAsync(Guid id, SaveLiftTypeDto input)
    {
        var entity = await _liftTypes.GetAsync(id);
        await CheckCodedAsync(_liftTypes, input, id, x => x.Code, x => x.Name);
        entity.SetCode(input.Code);
        entity.SetName(input.Name);
        entity.IsActive = input.IsActive;
        entity.SortOrder = input.SortOrder;
        await _liftTypes.UpdateAsync(entity);
        return Map(entity);
    }

    [Authorize(WellStrapPermissions.Setup)]
    public async Task DeleteLiftTypeAsync(Guid id)
    {
        ThrowIfInUse(await _usage.IsLiftTypeInUseAsync(id));
        await _liftTypes.DeleteAsync(id);
    }

    // Helpers

    private async Task CheckItemNameAsync(ListKind kind, string name, Guid? exceptId)
    {
        var trimmed = name.Trim();
        var existing = await _items.GetListAsync(x => x.Kind == kind);
        if (existing.Any(x => x.Id != exceptId && string.Equals(x.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Lists.DuplicateName).WithData("Name", trimmed);
        }
    }

    private static async Task CheckCodedAsync<T>(
        IRepository<T, Guid> repository,
        SaveCodedEntryDto input,
        Guid? exceptId,
        Func<T, string> code,
        Func<T, string> name)
        where T : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var newCode = input.Code.Trim();
        var newName = input.Name.Trim();
        var others = (await repository.GetListAsync()).Where(x => x.Id != exceptId).ToList();
        if (others.Any(x => string.Equals(code(x), newCode, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Lists.DuplicateCode).WithData("Code", newCode.ToUpperInvariant());
        }

        if (others.Any(x => string.Equals(name(x), newName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Lists.DuplicateName).WithData("Name", newName);
        }
    }

    /// <summary>
    /// Which wells share a battery's production, and which of them count as producing, hangs on these
    /// flags: when one changes, every battery's open days are allocated again in the same save.
    /// </summary>
    private async Task AllocateAgainAsync(bool flagsChanged)
    {
        if (flagsChanged)
        {
            await LazyServiceProvider.GetRequiredService<AllocationTriggers>().FlagsChangedAsync();
        }
    }

    internal static void ThrowIfInUse(bool inUse)
    {
        if (inUse)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Lists.InUse);
        }
    }

    private static void Apply(CompletionStatus entity, SaveCompletionStatusDto input)
    {
        entity.IsProducing = input.IsProducing;
        entity.IncludeInAllocation = input.IncludeInAllocation;
        entity.InjectionReportingRequired = input.InjectionReportingRequired;
        entity.StatusOnlyMaySet = input.StatusOnlyMaySet;
        entity.IsActive = input.IsActive;
        entity.SortOrder = input.SortOrder;
    }

    private static void Apply(CompletionClass entity, SaveCompletionClassDto input)
    {
        entity.IsProducing = input.IsProducing;
        entity.IsInjection = input.IsInjection;
        entity.IsActive = input.IsActive;
        entity.SortOrder = input.SortOrder;
    }

    private static ListItemDto Map(ListItem x) => new()
    {
        Id = x.Id, Kind = x.Kind, Name = x.Name, IsActive = x.IsActive, SortOrder = x.SortOrder,
        OilDispositionCodeId = x.OilDispositionCodeId, GasDispositionCodeId = x.GasDispositionCodeId
    };

    private static CompletionStatusDto Map(CompletionStatus x) => new()
    {
        Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, SortOrder = x.SortOrder,
        IsProducing = x.IsProducing, IncludeInAllocation = x.IncludeInAllocation,
        InjectionReportingRequired = x.InjectionReportingRequired, StatusOnlyMaySet = x.StatusOnlyMaySet
    };

    private static CompletionClassDto Map(CompletionClass x) => new()
    {
        Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, SortOrder = x.SortOrder,
        IsProducing = x.IsProducing, IsInjection = x.IsInjection
    };

    private static LiftTypeDto Map(LiftType x) => new()
    {
        Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, SortOrder = x.SortOrder
    };
}

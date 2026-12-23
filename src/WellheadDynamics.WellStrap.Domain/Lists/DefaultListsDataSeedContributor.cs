using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.JobCosts;
using WellheadDynamics.WellStrap.Regulatory;
using WellheadDynamics.WellStrap.Settings;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Lists;

/// <summary>
/// Gives every tenant its starting statuses, classes and lift types.
/// An entry is added only when its code is absent, so a tenant's own changes are never overwritten.
/// </summary>
public class DefaultListsDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly IRepository<CompletionClass, Guid> _classes;
    private readonly IRepository<LiftType, Guid> _liftTypes;
    private readonly IRepository<StringType, Guid> _stringTypes;
    private readonly IRepository<ComponentType, Guid> _componentTypes;
    private readonly IRepository<PlugType, Guid> _plugTypes;
    private readonly IRepository<CementTopMethod, Guid> _cementTopMethods;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IGuidGenerator _guids;
    private readonly ICurrentTenant _currentTenant;
    private readonly ISettingManager _settings;
    private readonly WellheadDynamics.WellStrap.Wells.FailureTextConversion _failureText;
    private readonly IRepository<ExpenseItem, Guid> _expenseItems;
    private readonly IRepository<WellheadDynamics.WellStrap.Drilling.DrillingOperation, Guid> _drillingOperations;
    private readonly IRepository<DispositionCode, Guid> _dispositionCodes;

    public DefaultListsDataSeedContributor(
        IRepository<CompletionStatus, Guid> statuses,
        IRepository<CompletionClass, Guid> classes,
        IRepository<LiftType, Guid> liftTypes,
        IRepository<StringType, Guid> stringTypes,
        IRepository<ComponentType, Guid> componentTypes,
        IRepository<PlugType, Guid> plugTypes,
        IRepository<CementTopMethod, Guid> cementTopMethods,
        IRepository<ListItem, Guid> items,
        IGuidGenerator guids,
        ICurrentTenant currentTenant,
        ISettingManager settings,
        WellheadDynamics.WellStrap.Wells.FailureTextConversion failureText,
        IRepository<ExpenseItem, Guid> expenseItems,
        IRepository<WellheadDynamics.WellStrap.Drilling.DrillingOperation, Guid> drillingOperations,
        IRepository<DispositionCode, Guid> dispositionCodes)
    {
        _dispositionCodes = dispositionCodes;
        _drillingOperations = drillingOperations;
        _expenseItems = expenseItems;
        _settings = settings;
        _failureText = failureText;
        _statuses = statuses;
        _classes = classes;
        _liftTypes = liftTypes;
        _stringTypes = stringTypes;
        _componentTypes = componentTypes;
        _plugTypes = plugTypes;
        _cementTopMethods = cementTopMethods;
        _items = items;
        _guids = guids;
        _currentTenant = currentTenant;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        if (context.TenantId == null)
        {
            return;
        }

        using (_currentTenant.Change(context.TenantId))
        {
            var statusCodes = (await _statuses.GetListAsync()).Select(x => x.Code).ToHashSet();
            var order = 0;
            foreach (var (code, name, producing) in new[]
                     {
                         ("A", "Active", true),
                         ("SI", "Shut-in", false),
                         ("TA", "Temporarily abandoned", false),
                         ("PA", "Plugged and abandoned", false),
                         ("SOLD", "Sold", false)
                     })
            {
                order += 10;
                if (statusCodes.Contains(code))
                {
                    continue;
                }

                await _statuses.InsertAsync(new CompletionStatus(_guids.Create(), code, name, context.TenantId)
                {
                    IsProducing = producing,
                    // A well that is shut in or temporarily abandoned still belongs to its battery's allocation:
                    // it is listed, and gets nothing while it is down.
                    IncludeInAllocation = producing || code is "SI" or "TA",
                    SortOrder = order
                });
            }

            var classCodes = (await _classes.GetListAsync()).Select(x => x.Code).ToHashSet();
            order = 0;
            foreach (var (code, name, producing, injection) in new[]
                     {
                         ("OIL", "Oil", true, false),
                         ("GAS", "Gas", true, false),
                         ("WIW", "Water injection", false, true),
                         ("WDW", "Water disposal", false, true),
                         ("WSW", "Water supply", false, false)
                     })
            {
                order += 10;
                if (classCodes.Contains(code))
                {
                    continue;
                }

                await _classes.InsertAsync(new CompletionClass(_guids.Create(), code, name, context.TenantId)
                {
                    IsProducing = producing,
                    IsInjection = injection,
                    SortOrder = order
                });
            }

            var liftCodes = (await _liftTypes.GetListAsync()).Select(x => x.Code).ToHashSet();
            order = 0;
            foreach (var (code, name) in new[]
                     {
                         ("FLOW", "Flowing"),
                         ("ROD", "Rod pump"),
                         ("ESP", "ESP"),
                         ("GL", "Gas lift"),
                         ("PL", "Plunger lift"),
                         ("PCP", "Progressing cavity pump")
                     })
            {
                order += 10;
                if (liftCodes.Contains(code))
                {
                    continue;
                }

                await _liftTypes.InsertAsync(new LiftType(_guids.Create(), code, name, context.TenantId)
                {
                    SortOrder = order
                });
            }

            await SeedDetailListsAsync(context.TenantId);
            await SeedGaugingListsAsync(context.TenantId);
            await SeedEventListsAsync(context.TenantId.Value);
            await SeedFailureListsAsync(context.TenantId.Value);
            await SeedExpenseItemsAsync(context.TenantId.Value);
            await SeedDrillingOperationsAsync(context.TenantId.Value);
            await SeedDispositionCodesAsync(context.TenantId.Value);

            // After the failure lists are there: what was typed on events before becomes entries of them.
            await _failureText.ConvertAsync(context.TenantId.Value);
        }
    }

    /// <summary>The names offered for each kind of string. The first of each kind is the main pipe or rod.</summary>
    public static readonly (StringKind Kind, string[] Names)[] DefaultComponentTypes =
    {
        (StringKind.Casing, new[]
        {
            "Casing", "Float collar", "Float shoe", "Guide shoe", "Stage tool", "Liner hanger", "Crossover", "Casing patch", "Other"
        }),
        (StringKind.Tubing, new[]
        {
            "Tubing", "Seating nipple", "Tubing anchor", "Packer", "Mud anchor", "Perforated nipple", "Bull plug", "On-off tool",
            "Crossover", "Pump barrel", "ESP pump", "ESP motor", "ESP seal", "ESP gas separator", "Gas lift valve", "Other"
        }),
        (StringKind.Rods, new[]
        {
            "Rods", "Pony rods", "Polished rod", "Polished rod liner", "Sinker bars", "Insert pump", "Plunger", "Rod guide",
            "Shear tool", "On-off tool", "Other"
        })
    };

    public static readonly string[] DefaultPlugTypes =
    {
        "Cement plug", "Cast iron bridge plug", "Retrievable bridge plug", "Cement retainer", "Packer", "Fish", "Junk", "Fill", "Sand", "Other"
    };

    /// <summary>How the schematic draws each default component type. Anything not listed is a plain box.</summary>
    public static readonly IReadOnlyDictionary<(StringKind Kind, string Name), ComponentSymbol> DefaultComponentSymbols =
        new Dictionary<(StringKind, string), ComponentSymbol>
        {
            [(StringKind.Casing, "Casing")] = ComponentSymbol.Pipe,
            [(StringKind.Casing, "Float collar")] = ComponentSymbol.Collar,
            [(StringKind.Casing, "Float shoe")] = ComponentSymbol.Shoe,
            [(StringKind.Casing, "Guide shoe")] = ComponentSymbol.Shoe,
            [(StringKind.Casing, "Stage tool")] = ComponentSymbol.Collar,
            [(StringKind.Casing, "Liner hanger")] = ComponentSymbol.Hanger,
            [(StringKind.Casing, "Crossover")] = ComponentSymbol.Crossover,
            [(StringKind.Tubing, "Tubing")] = ComponentSymbol.Pipe,
            [(StringKind.Tubing, "Seating nipple")] = ComponentSymbol.Nipple,
            [(StringKind.Tubing, "Tubing anchor")] = ComponentSymbol.Anchor,
            [(StringKind.Tubing, "Packer")] = ComponentSymbol.Packer,
            [(StringKind.Tubing, "Mud anchor")] = ComponentSymbol.Pipe,
            [(StringKind.Tubing, "Perforated nipple")] = ComponentSymbol.Nipple,
            [(StringKind.Tubing, "Crossover")] = ComponentSymbol.Crossover,
            [(StringKind.Tubing, "Pump barrel")] = ComponentSymbol.Pump,
            [(StringKind.Tubing, "ESP pump")] = ComponentSymbol.EspPump,
            [(StringKind.Tubing, "ESP motor")] = ComponentSymbol.EspMotor,
            [(StringKind.Tubing, "ESP gas separator")] = ComponentSymbol.GasSeparator,
            [(StringKind.Rods, "Rods")] = ComponentSymbol.Pipe,
            [(StringKind.Rods, "Pony rods")] = ComponentSymbol.Pipe,
            [(StringKind.Rods, "Polished rod")] = ComponentSymbol.PolishedRod,
            [(StringKind.Rods, "Sinker bars")] = ComponentSymbol.SinkerBar,
            [(StringKind.Rods, "Insert pump")] = ComponentSymbol.Pump
        };

    /// <summary>How the schematic draws each default plug type.</summary>
    public static readonly IReadOnlyDictionary<string, PlugSymbol> DefaultPlugSymbols = new Dictionary<string, PlugSymbol>
    {
        ["Cement plug"] = PlugSymbol.CementPlug,
        ["Cast iron bridge plug"] = PlugSymbol.BridgePlug,
        ["Retrievable bridge plug"] = PlugSymbol.BridgePlug,
        ["Cement retainer"] = PlugSymbol.Retainer,
        ["Packer"] = PlugSymbol.Packer,
        ["Fish"] = PlugSymbol.Fish,
        ["Junk"] = PlugSymbol.Fish,
        ["Fill"] = PlugSymbol.Fill,
        ["Sand"] = PlugSymbol.Fill
    };

    public static readonly string[] DefaultCementTopMethods =
    {
        "Circulated", "Calculated", "Cement bond log", "Temperature survey", "Estimated"
    };

    /// <summary>What can happen to a load hauled from a tank.</summary>
    public static readonly string[] DefaultRunTicketDispositions = { "Sale", "Transfer", "Skim", "Disposal", "Other" };

    /// <summary>What work on a well is spent on, with a made-up accounting code for each.</summary>
    public static readonly (string Name, string Code)[] DefaultExpenseItems =
    {
        ("Rig time", "8310"), ("Downhole pump", "8320"), ("Rods", "8322"), ("Tubing", "8324"), ("Tubing anchor or packer", "8326"),
        ("Wellhead and surface equipment", "8330"), ("Pumping unit repair", "8332"), ("Electrical", "8334"), ("Flowline and fittings", "8336"),
        ("Chemicals", "8340"), ("Hot oil", "8342"), ("Trucking", "8350"), ("Water hauling", "8352"), ("Roustabout labour", "8360"),
        ("Wireline", "8362"), ("Cementing", "8364"), ("Rental tools", "8370"), ("Fishing tools", "8372"), ("Supervision", "8390"), ("Other", "8399")
    };

    /// <summary>What a rig's hours go on, in the order a well is drilled.</summary>
    public static readonly string[] DefaultDrillingOperations =
    {
        "Rig up and rig down", "Drilling", "Sliding", "Reaming", "Circulating", "Tripping", "Surveying", "Rig service", "Rig repair",
        "Running casing", "Cementing", "Waiting on cement", "Nipple up BOP", "Testing BOP", "Logging", "Coring", "Fishing", "Well control",
        "Waiting on orders", "Waiting on weather", "Other"
    };

    /// <summary>Where oil and gas go, as a monthly statement names it. The marked one of each product takes direct entry.</summary>
    public static readonly (DispositionProduct Product, string Code, string Name, bool TakesDirectEntry)[] DefaultDispositionCodes =
    {
        (DispositionProduct.Oil, "0", "Pipeline", false), (DispositionProduct.Oil, "1", "Truck", true),
        (DispositionProduct.Oil, "3", "Tank cleaning", false), (DispositionProduct.Oil, "4", "Circulating", false),
        (DispositionProduct.Oil, "5", "Lost", false), (DispositionProduct.Oil, "6", "Sedimentation", false),
        (DispositionProduct.Oil, "71", "Operator change", false), (DispositionProduct.Oil, "72", "Road oil", false),
        (DispositionProduct.Oil, "73", "Lease use", false), (DispositionProduct.Oil, "74", "Lost to formation", false),
        (DispositionProduct.Oil, "75", "Other", false), (DispositionProduct.Oil, "8", "Skim", false),
        (DispositionProduct.Gas, "1", "Lease or field fuel", false), (DispositionProduct.Gas, "2", "Transmission line", false),
        (DispositionProduct.Gas, "3", "Processing plant", true), (DispositionProduct.Gas, "5", "Gas lift", false),
        (DispositionProduct.Gas, "6", "Pressure maintenance", false), (DispositionProduct.Gas, "7", "Carbon black", false),
        (DispositionProduct.Gas, "8", "Underground storage", false), (DispositionProduct.Gas, "10", "Flared", false),
        (DispositionProduct.Gas, "11", "Vented", false)
    };

    /// <summary>A tenant is given the disposition codes once; they are its own afterwards.</summary>
    private async Task SeedDispositionCodesAsync(Guid tenantId)
    {
        if (await _settings.GetOrNullForTenantAsync(WellStrapSettings.DispositionCodesOffered, tenantId, fallback: false) == "true")
        {
            return;
        }

        var existing = (await _dispositionCodes.GetListAsync()).Select(x => (x.Product, x.Code.ToUpperInvariant())).ToHashSet();
        var order = 0;
        foreach (var (product, code, name, direct) in DefaultDispositionCodes)
        {
            order += 10;
            if (!existing.Contains((product, code.ToUpperInvariant())))
            {
                await _dispositionCodes.InsertAsync(
                    new DispositionCode(_guids.Create(), product, code, name, tenantId) { SortOrder = order, TakesDirectEntry = direct });
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.DispositionCodesOffered, "true");
    }

    /// <summary>A tenant is given the drilling operations once; they are its own afterwards.</summary>
    private async Task SeedDrillingOperationsAsync(Guid tenantId)
    {
        if (await _settings.GetOrNullForTenantAsync(WellStrapSettings.DrillingOperationsOffered, tenantId, fallback: false) == "true")
        {
            return;
        }

        var existing = (await _drillingOperations.GetListAsync()).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = 0;
        foreach (var name in DefaultDrillingOperations)
        {
            order += 10;
            if (!existing.Contains(name))
            {
                await _drillingOperations.InsertAsync(
                    new WellheadDynamics.WellStrap.Drilling.DrillingOperation(_guids.Create(), name, (order / 10).ToString("00"), tenantId) { SortOrder = order });
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.DrillingOperationsOffered, "true");
    }

    /// <summary>A tenant is given the expense items once; they are its own afterwards.</summary>
    private async Task SeedExpenseItemsAsync(Guid tenantId)
    {
        if (await _settings.GetOrNullForTenantAsync(WellStrapSettings.ExpenseItemsOffered, tenantId, fallback: false) == "true")
        {
            return;
        }

        var existing = (await _expenseItems.GetListAsync()).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = 0;
        foreach (var (name, code) in DefaultExpenseItems)
        {
            order += 10;
            if (!existing.Contains(name))
            {
                await _expenseItems.InsertAsync(new ExpenseItem(_guids.Create(), name, code, tenantId) { SortOrder = order });
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.ExpenseItemsOffered, "true");
    }

    /// <summary>Why a well goes down or is worked on.</summary>
    public static readonly string[] DefaultEventReasons =
    {
        "Rod part", "Tubing leak", "Pump change", "Stuck pump", "Hole in casing", "Polished rod or stuffing box", "Pumping unit repair", "Electrical",
        "Flowline leak", "Weather", "Waiting on rig", "Other"
    };

    public static readonly string[] DefaultEventStatuses = { "Waiting on orders", "Waiting on rig", "In progress", "Complete" };

    /// <summary>
    /// A tenant is given the event lists once. They are its own afterwards: an entry it deletes is not
    /// put back by a later upgrade.
    /// </summary>
    private async Task SeedEventListsAsync(Guid tenantId)
    {
        if (await _settings.GetOrNullForTenantAsync(WellStrapSettings.EventListsOffered, tenantId, fallback: false) == "true")
        {
            return;
        }

        foreach (var (kind, names) in new[] { (ListKind.EventReason, DefaultEventReasons), (ListKind.EventStatus, DefaultEventStatuses) })
        {
            var existing = (await _items.GetListAsync(x => x.Kind == kind)).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var order = 0;
            foreach (var name in names)
            {
                order += 10;
                if (!existing.Contains(name))
                {
                    await _items.InsertAsync(new ListItem(_guids.Create(), kind, name, tenantId) { SortOrder = order });
                }
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.EventListsOffered, "true");
    }

    /// <summary>The part or piece of equipment that failed. Our own words; "Other" is last.</summary>
    public static readonly string[] DefaultFailedItems =
    {
        "Rods", "Rod coupling", "Polished rod", "Pump", "Tubing", "Tubing anchor", "Packer", "Wellhead", "Flowline", "Pumping unit", "Motor",
        "Electrical", "Other"
    };

    /// <summary>Why it failed.</summary>
    public static readonly string[] DefaultFailureCauses =
    {
        "Corrosion", "Wear", "Fatigue", "Sand or solids", "Scale", "Paraffin", "Gas interference", "Mechanical damage", "Installation", "Unknown"
    };

    /// <summary>
    /// Given once, under a setting of their own so that a tenant made before these lists existed gets
    /// them on its next upgrade. An entry the tenant deletes afterwards is not put back.
    /// </summary>
    private async Task SeedFailureListsAsync(Guid tenantId)
    {
        if (await _settings.GetOrNullForTenantAsync(WellStrapSettings.FailureListsOffered, tenantId, fallback: false) == "true")
        {
            return;
        }

        foreach (var (kind, names) in new[] { (ListKind.FailedItem, DefaultFailedItems), (ListKind.FailureCause, DefaultFailureCauses) })
        {
            var existing = await _items.GetListAsync(x => x.Kind == kind);
            var has = existing.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var order = existing.Count == 0 ? 0 : existing.Max(x => x.SortOrder);
            foreach (var name in names)
            {
                order += 10;
                if (!has.Contains(name))
                {
                    await _items.InsertAsync(new ListItem(_guids.Create(), kind, name, tenantId) { SortOrder = order });
                }
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.FailureListsOffered, "true");
    }

    private async Task SeedGaugingListsAsync(Guid? tenantId)
    {
        var existing = (await _items.GetListAsync(x => x.Kind == ListKind.RunTicketDisposition)).Select(x => x.Name).ToHashSet();
        var order = 0;
        foreach (var name in DefaultRunTicketDispositions)
        {
            order += 10;
            if (!existing.Contains(name))
            {
                await _items.InsertAsync(new ListItem(_guids.Create(), ListKind.RunTicketDisposition, name, tenantId) { SortOrder = order });
            }
        }
    }

    private async Task SeedDetailListsAsync(Guid? tenantId)
    {
        var stringCodes = (await _stringTypes.GetListAsync()).Select(x => x.Code).ToHashSet();
        var order = 0;
        foreach (var (code, name, kind) in new[]
                 {
                     ("COND", "Conductor casing", StringKind.Casing),
                     ("SURF", "Surface casing", StringKind.Casing),
                     ("INT", "Intermediate casing", StringKind.Casing),
                     ("PROD", "Production casing", StringKind.Casing),
                     ("LINER", "Production liner", StringKind.Liner),
                     ("TBG", "Tubing", StringKind.Tubing),
                     ("RODS", "Rods", StringKind.Rods)
                 })
        {
            order += 10;
            if (!stringCodes.Contains(code))
            {
                await _stringTypes.InsertAsync(new StringType(_guids.Create(), code, name, kind, tenantId) { SortOrder = order });
            }
        }

        // An entry that still has its default name and no symbol gets one. This is how tenants created
        // before the schematic existed pick theirs up; a symbol the tenant chose is never overwritten.
        foreach (var existing in await _componentTypes.GetListAsync(x => x.Symbol == ComponentSymbol.Generic))
        {
            if (DefaultComponentSymbols.TryGetValue((existing.Kind, existing.Name), out var symbol))
            {
                existing.Symbol = symbol;
                await _componentTypes.UpdateAsync(existing);
            }
        }

        foreach (var existing in await _plugTypes.GetListAsync(x => x.Symbol == PlugSymbol.Generic))
        {
            if (DefaultPlugSymbols.TryGetValue(existing.Name, out var symbol))
            {
                existing.Symbol = symbol;
                await _plugTypes.UpdateAsync(existing);
            }
        }

        var components = (await _componentTypes.GetListAsync()).Select(x => (x.Kind, x.Name)).ToHashSet();
        foreach (var (kind, names) in DefaultComponentTypes)
        {
            order = 0;
            foreach (var name in names)
            {
                order += 10;
                if (!components.Contains((kind, name)))
                {
                    await _componentTypes.InsertAsync(new ComponentType(_guids.Create(), name, kind, tenantId)
                    {
                        IsMainPipe = order == 10,
                        Symbol = DefaultComponentSymbols.GetValueOrDefault((kind, name)),
                        SortOrder = order
                    });
                }
            }
        }

        var plugs = (await _plugTypes.GetListAsync()).Select(x => x.Name).ToHashSet();
        order = 0;
        foreach (var name in DefaultPlugTypes)
        {
            order += 10;
            if (!plugs.Contains(name))
            {
                await _plugTypes.InsertAsync(new PlugType(_guids.Create(), name, tenantId)
                {
                    Symbol = DefaultPlugSymbols.GetValueOrDefault(name),
                    SortOrder = order
                });
            }
        }

        var methods = (await _cementTopMethods.GetListAsync()).Select(x => x.Name).ToHashSet();
        order = 0;
        foreach (var name in DefaultCementTopMethods)
        {
            order += 10;
            if (!methods.Contains(name))
            {
                await _cementTopMethods.InsertAsync(new CementTopMethod(_guids.Create(), name, tenantId) { SortOrder = order });
            }
        }
    }
}

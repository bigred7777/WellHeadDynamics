using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>
/// No application service method is left without a decision. Every method of every service is either
/// listed here as deliberately open, with the reason, or is called as a user who is limited and has
/// nothing assigned, with the id of a real well, completion, battery or lease: it must then answer
/// "not found" for exactly that record, or an empty list. A method added later fails this test until it
/// is given one or the other.
/// </summary>
public class EveryServiceMethodTests : AccessTestBase
{
    /// <summary>Services, or single methods, that are not limited, and why.</summary>
    private static readonly Dictionary<string, string> Open = new()
    {
        ["IListsAppService.*"] = "Lookup lists (statuses, classes, routes, people): names for pickers, and Setup to change.",
        ["IOperatorsAppService.*"] = "Operator names for pickers; changing them needs Setup.",
        ["ILeasesAppService.CreateAsync"] = "Needs Setup, which is not limited.",
        ["ILeasesAppService.UpdateAsync"] = "Needs Setup, which is not limited.",
        ["ILeasesAppService.DeleteAsync"] = "Needs Setup, which is not limited.",
        ["IBatteriesAppService.CreateAsync"] = "Needs Setup, which is not limited.",
        ["IBatteriesAppService.UpdateAsync"] = "Needs Setup, which is not limited.",
        ["IBatteriesAppService.DeleteAsync"] = "Needs Setup, which is not limited.",
        ["ITenantAdminAppService.*"] = "Host-side tenant administration: no wells there.",
        ["IEmailAppService.*"] = "Host-side look at how mail is sent: no wells there.",
        ["IDemoDataAppService.*"] = "Loads demo data for the whole tenant; its own permission.",
        ["IUserAccessAppService.*"] = "Manages the limits themselves; needs the permission to edit users, or is the user's own limit.",
        ["IPartnersAppService.GetListAsync"] = "Partners' names for pickers; the count of wells is narrowed to the caller's.",
        ["IPartnersAppService.CreateAsync"] = "The tenant's list: Setup.",
        ["IPartnersAppService.UpdateAsync"] = "The tenant's list: Setup.",
        ["IPartnersAppService.DeleteAsync"] = "The tenant's list: Setup. In use on any well refuses.",
        ["IDrillingOperationsAppService.*"] = "Drilling operations: names for pickers, and Setup to change.",
        ["IRegulatoryAppService.*"] = "Takes a month, not a record's id. Held to the user's wells and batteries by RegulatoryMonthTests and RegulatoryFileTests.",
        ["IPumpingUnitsAppService.GetSuggestionsAsync"] = "Names typed on units and inspections; held to the user's wells by PumpingUnitsAccessTests.",
        ["IPumpingUnitsAppService.GetSettingsAsync"] = "The tenant's inspection interval: a number.",
        ["IPumpingUnitsAppService.UpdateSettingsAsync"] = "The tenant's inspection interval; needs Setup.",
        ["ITodayAppService.GetAsync"] = "Takes no id; TodayAccessTests.Today_counts_only_the_wells_the_user_can_see holds it to the caller's wells.",
        ["ITodayAppService.GetLimitsAsync"] = "Three numbers a tenant keeps; no wells there.",
        ["ITodayAppService.UpdateLimitsAsync"] = "Three numbers a tenant keeps; needs Setup.",
        ["IMyMailAppService.*"] = "Takes the id of a scheduled mail, never a well's or battery's. Each is the caller's own (MyMailAppServiceTests.Another_persons_mail_is_not_there), and what a message carries is held to its owner's wells by ScheduledMailAsTheOwnerTests.",
        ["IWellImportAppService.*"] = "Takes a file, never a well's or battery's id, and is refused to an account limited to part of the organization (WellImportAppServiceTests.It_needs_Setup_and_well_editing_and_an_account_with_no_limits).",
        ["IUserLocksAppService.*"] = "Takes an account's id, never a well's or battery's; an account is looked for in the caller's own tenant (UserLocksAppServiceTests.Another_tenants_account_is_not_there_to_unlock).",
        ["IMessagesAppService.*"] = "Takes a conversation's or a message's id, never a well's or battery's. A conversation is its two people's alone (MessagesAppServiceTests.A_conversation_is_not_there_for_anyone_but_its_two_people), and a person's conversation with support is theirs alone (SupportFromTheTenantTests.Each_person_has_their_own_conversation_with_support).",
        ["ISupportInboxAppService.*"] = "Host side, for holders of Support: what people wrote to support, no wells there. Refused inside a tenant (SupportInboxAppServiceTests.It_is_for_host_users_who_hold_Support).",
        ["IScheduledMailAdminAppService.*"] = "Who has scheduled what and when, and the tenant's switch; never what a message says. Needs Setup.",
        ["ITimeZoneAppService.GetAsync"] = "The tenant's time zone and what its clock says.",
        ["ITimeZoneAppService.GetChoicesAsync"] = "The names of time zones.",
        ["ITimeZoneAppService.UpdateAsync"] = "The tenant's time zone; needs Setup.",
        ["IDispositionCodesAppService.*"] = "Disposition codes: the tenant's list, for pickers, and Setup to change.",
        ["IJobCostListsAppService.*"] = "Expense items and service companies: names for pickers, and Setup to change.",
        ["IReportsAppService.*"] = "Takes a report's key, not a record's id. Every report is held to the user's access by EveryReportTests, and the list of choices by ReportsAppServiceTests.",
        ["IWellsAppService.CreateAsync"] = "Creates; refused outside one's access by its own rule (WellsAccessTests)."
    };

    /// <summary>What the parameter named <c>id</c> is, for the methods where it is not what the service's name says.</summary>
    private static readonly Dictionary<string, string> IdIs = new()
    {
        ["IWellTestsAppService.GetForWellAsync"] = "well",
        ["IWellTestsAppService.SaveAsync"] = "completion",
        ["IWellTestsAppService.DeleteAsync"] = "completion",
        ["IInjectionAppService.GetForWellAsync"] = "well",
        ["IInjectionAppService.SaveAsync"] = "completion",
        ["IInjectionAppService.DeleteAsync"] = "completion",
        ["IProductionAppService.GetForWellAsync"] = "well",
        ["IProductionAppService.GetWellMonthAsync"] = "well",
        ["IProductionAppService.GetWellHistoryAsync"] = "well",
        ["IWellEventsAppService.GetForWellAsync"] = "well",
        ["IWellEventsAppService.CreateAsync"] = "well",
        ["IWellEventsAppService.MarkDownAsync"] = "well",
        ["IJobCostsAppService.GetForWellAsync"] = "well",
        ["IPartnersAppService.GetForWellAsync"] = "well",
        ["ITargetsAppService.GetForWellAsync"] = "well",
        ["ITargetsAppService.AddToCompletionAsync"] = "completion",
        ["IPartnersAppService.AddToWellAsync"] = "well",
        ["IPartnersAppService.UpdateInWellAsync"] = "well",
        ["IPartnersAppService.RemoveFromWellAsync"] = "well",
        ["IPumpingUnitsAppService.GetForWellAsync"] = "well",
        ["IPumpingUnitsAppService.CreateAsync"] = "well",
        ["IPumpingUnitsAppService.UpdateInspectionAsync"] = "inspection",
        ["IPumpingUnitsAppService.DeleteInspectionAsync"] = "inspection"
    };

    private static readonly Dictionary<string, string> IdOfService = new()
    {
        ["IWellsAppService"] = "well", ["IWellDetailAppService"] = "well", ["IGaugingAppService"] = "battery",
        ["IBatteryEquipmentAppService"] = "battery", ["IWellTestsAppService"] = "battery", ["IProductionAppService"] = "battery",
        ["ILeasesAppService"] = "lease", ["IBatteriesAppService"] = "battery", ["IWellEventsAppService"] = "event",
        ["IJobCostsAppService"] = "event", ["IDrillingAppService"] = "event", ["IPartnersAppService"] = "well", ["ITargetsAppService"] = "target",
        ["IPumpingUnitsAppService"] = "pumpingUnit"
    };

    private static IEnumerable<(Type Service, MethodInfo Method)> Methods() =>
        typeof(IWellsAppService).Assembly.GetTypes()
            .Where(x => x.IsInterface && typeof(IApplicationService).IsAssignableFrom(x) && x.Namespace!.StartsWith("WellheadDynamics"))
            .SelectMany(x => x.GetMethods().Select(m => (x, m)));

    [Fact]
    public async Task Every_application_service_method_is_scoped_or_deliberately_open()
    {
        var tenant = await NewTenantAsync("every-method");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            var (_, injector) = await AddWellAsync(b, "2", new AssignmentValues(b.Active, b.Injection, RouteId: b.RouteId));
            await AddTankAsync(b.BatteryId, "T1");
            await TestAsync(completion, 3, 10);
            await DirectAsync(b.BatteryId, 1, 40, 0, 0);
            await InjectAsync(injector, 2, 100);
            var marked = await GetRequiredService<WellEventManager>().MarkDownAsync(well, DateTime.Now.AddHours(-30), null, null);
            var target = await GetRequiredService<WellheadDynamics.WellStrap.Production.TargetManager>()
                .AddAsync(completion, new WellheadDynamics.WellStrap.Production.TargetValues(Day(30), null, 5, null, null));
            var units = GetRequiredService<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitManager>();
            var unit = await units.CreateAsync(well, completion.Id, new WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitValues(
                Day(60), null, null, null, null, null, null, null, Array.Empty<decimal>(), null, null, null, null, null, null, null,
                Enumerable.Repeat(new WellheadDynamics.WellStrap.PumpingUnits.CounterweightValues(null, null, null), 4).ToList(),
                null, null, null, null, null, null, null, null, null, null, null));
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnit, Guid>>().InsertAsync(unit, autoSave: true);
            var inspection = await units.AddInspectionAsync(unit, new WellheadDynamics.WellStrap.PumpingUnits.InspectionValues(
                Day(2), null, null, null, null, null, null, Enumerable.Repeat(WellheadDynamics.WellStrap.PumpingUnits.PartGrade.Good, 12).ToList(), false, null));
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitInspection, Guid>>().InsertAsync(inspection, autoSave: true);
            var ids = new Dictionary<string, (Guid Id, Type Type, Guid FoundId)>
            {
                ["target"] = (target.Id, typeof(Well), well.Id),
                ["pumpingUnit"] = (unit.Id, typeof(Well), well.Id),
                ["inspection"] = (inspection.Id, typeof(Well), well.Id),
                ["event"] = (marked.Id, typeof(WellEvent), marked.Id),
                ["well"] = (well.Id, typeof(Well), well.Id),
                ["completion"] = (completion.Id, typeof(Well), well.Id),
                ["battery"] = (b.BatteryId, typeof(Battery), b.BatteryId),
                ["lease"] = (b.LeaseId, typeof(Lease), b.LeaseId)
            };
            var version = (await InjectionApp.GetSheetAsync(new GetInjectionSheetInput { Date = Day(1) })).Version;
            var user = Guid.NewGuid();
            await LimitAsync(user);

            var undecided = new List<string>();
            var wrong = new List<string>();
            var scoped = 0;
            // The lease and battery pickers are whole for a holder of Setup, so the walk is made without it;
            // the equipment methods need it, so they are walked with it.
            foreach (var (service, method) in Methods())
            {
                var name = $"{service.Name}.{method.Name}";
                if (Open.ContainsKey(name) || Open.ContainsKey($"{service.Name}.*"))
                {
                    continue;
                }

                if (!IdOfService.ContainsKey(service.Name) && service != typeof(IInjectionAppService))
                {
                    undecided.Add(name);
                    continue;
                }

                var kind = IdIs.GetValueOrDefault(name) ?? IdOfService.GetValueOrDefault(service.Name) ?? "well";
                var (id, type, foundId) = ids[kind];
                var arguments = method.GetParameters().Select(p => Argument(p, id, completion.Id, injector.Id, version)).ToArray();
                var withoutSetup = service == typeof(ILeasesAppService) || service == typeof(IBatteriesAppService);
                object? result = null;
                Exception? thrown = null;
                using (withoutSetup ? Permissions.Deny(WellStrapPermissions.Setup) : null)
                {
                    try
                    {
                        result = await AsUserAsync(user, async () =>
                        {
                            var task = (Task)method.Invoke(ServiceProvider.GetRequiredService(service), arguments)!;
                            await task;
                            return task.GetType().GetProperty("Result")?.GetValue(task);
                        });
                    }
                    catch (TargetInvocationException e)
                    {
                        thrown = e.InnerException;
                    }
                    catch (Exception e)
                    {
                        thrown = e;
                    }
                }

                scoped++;
                var hasId = method.GetParameters().Any(p => p.Name == "id");
                if (thrown is EntityNotFoundException notFound)
                {
                    // Not found for the very record that exists: only the limit can have said so.
                    var expected = hasId ? (type, foundId) : (typeof(Completion), injector.Id);
                    if (notFound.EntityType != expected.Item1 || !Equals(notFound.Id, expected.Item2))
                    {
                        wrong.Add($"{name}: not found, but for {notFound.EntityType?.Name} {notFound.Id}, not the record it was given");
                    }
                }
                else if (thrown != null)
                {
                    wrong.Add($"{name}: {thrown.GetType().Name}: {thrown.Message}");
                }
                else if (hasId || !IsEmpty(result))
                {
                    wrong.Add($"{name}: answered instead of refusing or coming back empty");
                }
            }

            undecided.ShouldBeEmpty("Neither listed as open nor walked: " + string.Join(", ", undecided));
            wrong.ShouldBeEmpty(string.Join("\n", wrong));
            scoped.ShouldBeGreaterThan(60);
        });
    }

    /// <summary>The names in the open table are real, so a renamed method cannot hide behind a stale entry.</summary>
    [Fact]
    public void The_open_list_names_methods_that_exist()
    {
        var names = Methods().SelectMany(x => new[] { $"{x.Service.Name}.{x.Method.Name}", $"{x.Service.Name}.*" }).ToHashSet();
        Open.Keys.Where(x => !names.Contains(x)).ShouldBeEmpty();
        IdIs.Keys.Where(x => !names.Contains(x)).ShouldBeEmpty();
    }

    private static bool IsEmpty(object? result) => result switch
    {
        null => true,
        IHasTotalCount paged => paged.TotalCount == 0,
        ProductionMonthDto month => month.Batteries.Count == 0,
        InjectionSheetDto sheet => sheet.Rows.Count == 0,
        _ => result.GetType().GetProperty("Items")?.GetValue(result) is ICollection { Count: 0 }
    };

    /// <summary>A value for a parameter: the record's id for <c>id</c>, and input that passes validation for the rest.</summary>
    private static object? Argument(ParameterInfo parameter, Guid id, Guid completionId, Guid injectorId, string version)
    {
        if (parameter.Name == "id")
        {
            return id;
        }

        if (parameter.ParameterType == typeof(SaveInjectionSheetDto))
        {
            // A sheet has no id of its own: it is walked with someone else's well on it.
            return new SaveInjectionSheetDto
            {
                Date = Day(1), Version = version,
                Rows = new List<SaveInjectionRowDto> { new() { CompletionId = injectorId, Date = Day(1), Reading = 5 } }
            };
        }

        return Value(parameter.ParameterType, parameter.Name ?? "", completionId);
    }

    private static object? Value(Type type, string name, Guid completionId)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        if (bare == typeof(Guid))
        {
            return name.Equals("completionId", StringComparison.OrdinalIgnoreCase) ? completionId : Guid.NewGuid();
        }

        if (bare == typeof(string))
        {
            if (name is "Sorting" or "Filter")
            {
                return null;
            }

            return name == "Month" ? $"{Day(1).Year:0000}-{Day(1).Month:00}" : name == "State" ? "NM" : "1";
        }

        if (bare == typeof(DateOnly))
        {
            return Day(1);
        }

        if (bare == typeof(bool))
        {
            return false;
        }

        if (bare.IsEnum)
        {
            return Enum.GetValues(bare).GetValue(0);
        }

        if (bare == typeof(decimal))
        {
            return 1m;
        }

        if (bare == typeof(int))
        {
            return 1;
        }

        if (bare.IsGenericType && bare.GetGenericTypeDefinition() == typeof(List<>))
        {
            return Activator.CreateInstance(bare);
        }

        if (bare.IsClass)
        {
            var value = Activator.CreateInstance(bare)!;
            foreach (var property in bare.GetProperties().Where(x => x.CanWrite && x.GetIndexParameters().Length == 0))
            {
                if (Nullable.GetUnderlyingType(property.PropertyType) != null && property.PropertyType != typeof(Guid?))
                {
                    continue;
                }

                property.SetValue(value, Value(property.PropertyType, property.Name, completionId));
            }

            return value;
        }

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}

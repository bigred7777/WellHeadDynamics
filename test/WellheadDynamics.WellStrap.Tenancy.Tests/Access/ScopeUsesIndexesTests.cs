using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.EntityFrameworkCore;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>
/// A limited user's scope asks the completion history by route, battery, foreman and superintendent.
/// Each of those columns has an index. Asked about one column at a time the database can use it;
/// asked about one column "or" another it reads the whole history instead, which is what it did
/// until stage 21. This is checked on the test database's own account of how it runs each query;
/// another database makes its own choices, which these tests cannot see.
/// </summary>
public class ScopeUsesIndexesTests : AccessTestBase
{
    private static readonly string[] Kinds = { "RouteId", "BatteryId", "ForemanId", "SuperintendentId" };

    /// <summary>The index each of the four columns has had since the history table was made.</summary>
    private static string IndexOn(string column) => $"IX_WsCompletionAssignments_{column} ";

    /// <summary>The commands that read the completion history.</summary>
    private static List<RowsRead.RecordedCommand> OfHistory(IEnumerable<RowsRead.RecordedCommand> commands) =>
        commands.Where(x => x.Text.Contains("WsCompletionAssignments", StringComparison.Ordinal)).ToList();

    /// <summary>How the database says it will run the command: one line for each step.</summary>
    private async Task<List<string>> PlanAsync(RowsRead.RecordedCommand command)
    {
        var db = await GetRequiredService<IDbContextProvider<WellStrapDbContext>>().GetDbContextAsync();
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var explain = connection.CreateCommand();
            explain.CommandText = "EXPLAIN QUERY PLAN " + command.Text;
            foreach (var (name, value) in command.Parameters)
            {
                var parameter = explain.CreateParameter();
                (parameter.ParameterName, parameter.Value) = (name, value ?? DBNull.Value);
                explain.Parameters.Add(parameter);
            }

            var steps = new List<string>();
            await using var reader = await explain.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                steps.Add(reader.GetString(3));
            }

            return steps;
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    [Fact]
    public async Task Each_kind_is_answered_from_its_own_index_and_nothing_reads_a_whole_table()
    {
        var tenant = await NewTenantAsync("scope-index");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var super = (await GetRequiredService<IListsAppService>().CreateItemAsync(new SaveListItemDto { Kind = ListKind.Superintendent, Name = "Sam Reyes" })).Id;
            var (one, _) = await AddWellAsync(b, "1", b.ActiveValues with { SuperintendentId = super });
            var (two, _) = await AddWellAsync(b, "2", new AssignmentValues(b.Active, b.Oil, b.Rod, b.Battery2Id, ForemanId: b.Foreman2Id, RouteId: b.Route2Id));

            var all = Limited(
                (AccessKind.Route, b.RouteId), (AccessKind.Battery, b.BatteryId), (AccessKind.Foreman, b.ForemanId), (AccessKind.Superintendent, super));
            HashSet<Guid>? wells = null;
            HashSet<Guid>? batteries = null;
            var asked = OfHistory(await RowsRead.Commands(async () =>
            {
                wells = await Scope.VisibleWellIdsAsync(all);
                batteries = await Scope.VisibleBatteryIdsAsync(all);
            }));

            // A well reached by all four kinds is there once; the other well by none.
            wells!.ShouldBe(new[] { one.Id });
            batteries!.ShouldBe(new[] { b.BatteryId });

            // No question picks rows by one column "or" another, which no single index can answer.
            asked.ShouldNotBeEmpty();
            asked.ShouldAllBe(x => !x.Text.Contains(" OR ", StringComparison.Ordinal));

            var plans = new List<List<string>>();
            foreach (var command in asked)
            {
                plans.Add(await PlanAsync(command));
            }

            // Every reading of a table is a search through an index; none reads a whole table.
            foreach (var plan in plans)
            {
                plan.ShouldNotContain(step => step.StartsWith("SCAN ", StringComparison.Ordinal), string.Join(" | ", plan));
            }

            // The question for the wells goes to each kind's own index.
            foreach (var column in Kinds)
            {
                plans[0].ShouldContain(step => step.Contains(IndexOn(column), StringComparison.Ordinal), $"{column}: {string.Join(" | ", plans[0])}");
            }

            // Only the kinds a user has anything assigned for are asked about.
            var routeOnly = Limited((AccessKind.Route, b.Route2Id));
            var forRoute = OfHistory(await RowsRead.Commands(async () => wells = await Scope.VisibleWellIdsAsync(routeOnly)));
            wells!.ShouldBe(new[] { two.Id });
            var routePlan = await PlanAsync(forRoute.First());
            routePlan.ShouldContain(step => step.Contains(IndexOn("RouteId"), StringComparison.Ordinal));
            foreach (var column in Kinds.Where(x => x != "RouteId"))
            {
                routePlan.ShouldNotContain(step => step.Contains(IndexOn(column), StringComparison.Ordinal));
            }

            // Leases and operators are not kinds of assignment: the history is not asked by route, foreman or superintendent.
            var byLease = OfHistory(await RowsRead.Commands(() => Scope.VisibleWellIdsAsync(Limited((AccessKind.Lease, b.LeaseId), (AccessKind.Operator, b.OperatorId)))));
            byLease.ShouldAllBe(x => !x.Text.Contains("\"RouteId\"") && !x.Text.Contains("\"ForemanId\"") && !x.Text.Contains("\"SuperintendentId\""));
        });
    }

    /// <summary>
    /// The ways added in stage 26. Area office, engineer and status are on the history and each has had
    /// an index since the table was made; the well group is on the well, indexed with its link to the list.
    /// </summary>
    [Fact]
    public async Task The_further_kinds_are_answered_from_indexes_too()
    {
        var tenant = await NewTenantAsync("scope-index-more");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var lists = GetRequiredService<IListsAppService>();
            var office = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.AreaOffice, Name = "North Office" })).Id;
            var engineer = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Engineer, Name = "Ada Brandt" })).Id;
            var group = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.WellGroup, Name = "Pilot" })).Id;
            var (one, _) = await AddWellAsync(b, "1", b.ActiveValues with { AreaOfficeId = office, EngineerId = engineer });
            var (two, _) = await AddWellAsync(b, "2", new AssignmentValues(b.ShutIn, b.Oil, b.Rod, b.Battery2Id));
            two.WellGroupId = group;
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Well, Guid>>().UpdateAsync(two, autoSave: true);

            var all = Limited(
                (AccessKind.AreaOffice, office), (AccessKind.Engineer, engineer), (AccessKind.Status, b.ShutIn),
                (AccessKind.WellGroup, group), (AccessKind.Well, one.Id));
            HashSet<Guid>? wells = null;
            var commands = await RowsRead.Commands(async () => wells = await Scope.VisibleWellIdsAsync(all));
            wells!.OrderBy(x => x).ShouldBe(new[] { one.Id, two.Id }.OrderBy(x => x));

            var history = await PlanAsync(OfHistory(commands).First());
            foreach (var column in new[] { "AreaOfficeId", "EngineerId", "StatusId" })
            {
                history.ShouldContain(step => step.Contains(IndexOn(column), StringComparison.Ordinal), $"{column}: {string.Join(" | ", history)}");
            }

            var ofWells = commands.Where(x => x.Text.Contains("FROM \"WsWells\"", StringComparison.Ordinal) && !x.Text.Contains("WsCompletionAssignments", StringComparison.Ordinal)).ToList();
            ofWells.ShouldNotBeEmpty();
            var plan = await PlanAsync(ofWells.First());
            plan.ShouldContain(step => step.Contains("IX_WsWells_WellGroupId", StringComparison.Ordinal), string.Join(" | ", plan));
            foreach (var steps in new[] { history, plan })
            {
                steps.ShouldNotContain(step => step.StartsWith("SCAN ", StringComparison.Ordinal), string.Join(" | ", steps));
            }
        });
    }
}

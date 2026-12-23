using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Reports;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports;

/// <summary>
/// No report shows a user what they may not see. Every report in the application is run three times
/// over the same tenant: by someone unlimited, when it must have something to show (so that no report
/// passes by being empty); by someone limited with nothing assigned, when it must show nothing; and by
/// someone limited to one route, when every row must be about a well or battery of theirs. A report
/// whose rows are counts cannot be checked row by row and must name the test that checks its counts.
/// A report added later is picked up here without being listed.
/// </summary>
public class EveryReportTests : ReportTestBase
{
    /// <summary>Reports whose rows are counts of several wells or batteries, and the test that holds their counts to the user's access.</summary>
    private static readonly Dictionary<string, string> Aggregates = new()
    {
        ["active-wells-by-month"] = "WellsReportsTests.Active_wells_by_month_counts_only_what_the_user_can_see",
        ["costs-by-expense-item"] = "JobCostReportsTests.Costs_by_expense_item_add_up_only_what_the_user_can_see",
        ["failures"] = "FailureReportsTests.Failures_counts_only_what_the_user_can_see",
        ["drilling-time-by-operation"] = "DrillingReportsTests.A_limited_user_sees_only_their_wells_jobs_in_every_drilling_report",
        ["regulatory-oil"] = "RegulatoryReportsTests.A_limited_user_sees_only_their_lines_in_every_regulatory_report",
        ["regulatory-gas"] = "RegulatoryReportsTests.A_limited_user_sees_only_their_lines_in_every_regulatory_report",
        ["regulatory-dispositions"] = "RegulatoryReportsTests.A_limited_user_sees_only_their_lines_in_every_regulatory_report"
    };

    private IEnumerable<Report> All => GetRequiredService<IEnumerable<Report>>();

    private Task<ReportRunner.Run> RowsAsync(Report report, World world) =>
        GetRequiredService<ReportRunner>().RowsAsync(world.InputFor(report));

    [Fact]
    public void There_are_fifty_two_reports_each_with_its_own_key()
    {
        All.Select(x => x.Key).Distinct().Count().ShouldBe(52);
        All.Count().ShouldBe(52);
        All.Select(x => x.Title).Distinct().Count().ShouldBe(52);
    }

    [Fact]
    public async Task Every_report_keeps_to_what_the_user_can_see()
    {
        var tenant = await NewTenantAsync("every-report");
        await InTenantAsync(tenant, async () =>
        {
            var world = await SeedEverythingAsync();
            var nobody = Guid.NewGuid();
            var routeOne = Guid.NewGuid();
            await LimitAsync(nobody);
            await LimitAsync(routeOne, (AccessKind.Route, world.Basics.RouteId));

            HashSet<Guid> wells = null!, batteries = null!;
            await AsUserAsync(routeOne, async () =>
            {
                var scope = GetRequiredService<AccessScope>();
                wells = (await scope.VisibleWellIdsAsync())!;
                batteries = (await scope.VisibleBatteryIdsAsync())!;
            });
            wells.ShouldNotBeEmpty();
            wells.ShouldNotContain(world.OtherWellId);

            var problems = new List<string>();
            foreach (var report in All.OrderBy(x => x.Key))
            {
                var everything = (await RowsAsync(report, world)).Rows;
                if (everything.Count == 0)
                {
                    problems.Add($"{report.Key}: shows nothing to an unlimited user, so it proves nothing here; seed something for it");
                }

                if (report.IsAggregate)
                {
                    if (!Aggregates.TryGetValue(report.Key, out var test) || GetType().Assembly.GetTypes().SelectMany(x => x.GetMethods()).All(x => $"{x.DeclaringType!.Name}.{x.Name}" != test))
                    {
                        problems.Add($"{report.Key}: its rows are counts; name in Aggregates the test that holds its counts to the user's access");
                    }

                    continue;
                }

                if (everything.Any(x => x.WellId == null && x.BatteryId == null))
                {
                    problems.Add($"{report.Key}: has rows that name neither a well nor a battery");
                }

                await AsUserAsync(nobody, async () =>
                {
                    try
                    {
                        var rows = (await RowsAsync(report, world)).Rows;
                        if (rows.Count > 0)
                        {
                            problems.Add($"{report.Key}: shows {rows.Count} rows to a user with nothing assigned");
                        }
                    }
                    catch (EntityNotFoundException)
                    {
                        // A report about one well: the well is not theirs, so it is not there.
                    }
                });

                await AsUserAsync(routeOne, async () =>
                {
                    var rows = (await RowsAsync(report, world)).Rows;
                    var outside = rows.Count(x => !(x.WellId != null && wells.Contains(x.WellId.Value)) && !(x.BatteryId != null && batteries.Contains(x.BatteryId.Value)));
                    if (outside > 0)
                    {
                        problems.Add($"{report.Key}: shows {outside} rows outside the access of a user limited to one route");
                    }

                    if (rows.Count == 0)
                    {
                        problems.Add($"{report.Key}: shows nothing to a user limited to a route that has wells");
                    }
                });
            }

            problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
        });
    }

    /// <summary>
    /// A limited user's wells are read one of two ways, by how many they are. Which way must make no
    /// difference to any report: the same rows, in the same order, about the same wells.
    /// </summary>
    [Fact]
    public async Task Every_report_gives_a_limited_user_the_same_rows_however_their_wells_are_read()
    {
        var tenant = await NewTenantAsync("every-report-read");
        await InTenantAsync(tenant, async () =>
        {
            var world = await SeedEverythingAsync();
            var routeOne = Guid.NewGuid();
            await LimitAsync(routeOne, (AccessKind.Route, world.Basics.RouteId));
            var options = GetRequiredService<Microsoft.Extensions.Options.IOptions<ReportWorldOptions>>().Value;
            options.WholeFromShare = 0;

            static string Line(ReportRow row) =>
                $"{row.WellId}|{row.BatteryId}|{row.Group}|{row.Note}|{string.Join("|", row.Cells.Select(c => c is decimal d ? d.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture) : c?.ToString()))}";

            var problems = new List<string>();
            var compared = 0;
            foreach (var report in All.OrderBy(x => x.Key))
            {
                await AsUserAsync(routeOne, async () =>
                {
                    options.ManyWells = int.MaxValue;
                    var byIds = (await RowsAsync(report, world)).Rows.Select(Line).ToList();
                    options.ManyWells = 0;
                    var byWhole = (await RowsAsync(report, world)).Rows.Select(Line).ToList();
                    compared += byIds.Count;
                    if (!byIds.SequenceEqual(byWhole))
                    {
                        problems.Add($"{report.Key}: {byIds.Count} rows by the id list, {byWhole.Count} by the whole tenant, and they differ");
                    }
                });
            }

            compared.ShouldBeGreaterThan(50);
            problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
        });
    }

    /// <summary>
    /// Records read in the ordinary way are kept under watch in case they are changed, and when the
    /// request ends every one of them is looked through for changes to save and to audit. A report
    /// changes nothing, so on a large tenant that look cost more than the report. A report's reading
    /// is therefore not put under watch at all.
    /// </summary>
    [Fact]
    public async Task Running_a_report_leaves_nothing_it_read_under_watch()
    {
        var tenant = await NewTenantAsync("every-report-untracked");
        World? world = null;
        var routeOne = Guid.NewGuid();
        await InTenantAsync(tenant, async () =>
        {
            world = await SeedEverythingAsync();
            await LimitAsync(routeOne, (AccessKind.Route, world.Basics.RouteId));
        });

        var problems = new List<string>();
        foreach (var user in new Guid?[] { null, routeOne })
        {
            // A unit of work of its own, so nothing the seeding saved is still under watch.
            await InTenantAsync(tenant, async () =>
            {
                async Task RunAllAsync()
                {
                    var db = await GetRequiredService<Volo.Abp.EntityFrameworkCore.IDbContextProvider<WellheadDynamics.WellStrap.EntityFrameworkCore.WellStrapDbContext>>().GetDbContextAsync();
                    await GetRequiredService<AccessScope>().VisibleWellIdsAsync();
                    foreach (var report in All.OrderBy(x => x.Key))
                    {
                        var before = db.ChangeTracker.Entries().Count();
                        var rows = (await RowsAsync(report, world!)).Rows;
                        var added = db.ChangeTracker.Entries().Count() - before;
                        if (added != 0)
                        {
                            problems.Add($"{report.Key} ({(user == null ? "unlimited" : "limited")}): {added} records left under watch for {rows.Count} rows");
                        }
                    }
                }

                await (user == null ? RunAllAsync() : AsUserAsync(user.Value, RunAllAsync));
            });
        }

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Report_keys_are_unique_and_plainly_written()
    {
        All.ShouldNotBeEmpty();
        All.Select(x => x.Key).ShouldBeUnique();
        foreach (var report in All)
        {
            report.Key.ShouldMatch("^[a-z]+(-[a-z]+)*$");
            report.Title.ShouldNotBeNullOrWhiteSpace();
            report.Description.ShouldEndWith(".");
            report.Columns.Select(x => x.Key).ShouldBeUnique();
            report.Columns.ShouldNotBeEmpty();
        }
    }
}

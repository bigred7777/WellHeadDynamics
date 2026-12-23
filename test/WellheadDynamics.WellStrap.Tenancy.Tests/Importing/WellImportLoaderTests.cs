using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Importing;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>A checked file of wells, added.</summary>
public class WellImportLoaderTests : ImportTestBase
{
    private IWellsAppService Wells => GetRequiredService<IWellsAppService>();
    private IRepository<Well, Guid> WellRows => GetRequiredService<IRepository<Well, Guid>>();
    private IRepository<Operator, Guid> Operators => GetRequiredService<IRepository<Operator, Guid>>();
    private IRepository<Lease, Guid> Leases => GetRequiredService<IRepository<Lease, Guid>>();
    private IRepository<Battery, Guid> Batteries => GetRequiredService<IRepository<Battery, Guid>>();
    private IRepository<ListItem, Guid> Items => GetRequiredService<IRepository<ListItem, Guid>>();
    private IRepository<WellImport, Guid> Imports => GetRequiredService<IRepository<WellImport, Guid>>();

    private async Task<(string Status, string ShutIn, string Class, string Lift)> NamesAsync(Basics b)
    {
        var world = await GetRequiredService<ImportWorldLoader>().LoadAsync();
        return (world.Statuses.Single(x => x.Id == b.Active).Name, world.Statuses.Single(x => x.Id == b.ShutIn).Name,
            world.Classes.First(x => x.IsActive).Name, world.LiftTypes.First(x => x.IsActive).Name);
    }

    private async Task<WellOverviewDto> WellAsync(string lease, string number)
    {
        var leaseId = (await Leases.GetListAsync()).Single(x => x.Name == lease).Id;
        var well = (await WellRows.GetListAsync()).Single(x => x.LeaseId == leaseId && x.WellNumber == number);
        return await Wells.GetAsync(well.Id);
    }

    [Fact]
    public async Task A_clean_file_adds_its_wells_and_everything_they_name()
    {
        var tenant = await NewTenantAsync("il-clean");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var n = await NamesAsync(b);

            var (_, record) = await LoadAsync(File(
                Row("Red Mesa Oil", "Flats Unit", "1", n.Status, "Status since=2019-03-01", "API number=42-000-00001", "Battery=Flats Battery", "Field=Flats", "Route=River",
                    "Foreman=M. Tanaka", $"Class={n.Class}", $"Lift type={n.Lift}", "Spud date=2018-11-04", "Total depth=8450", "Latitude=31.9001", "Longitude=-102.1002",
                    "Working interest=87.5", "Net oil interest=70", "Net gas interest=65", "Regulatory id=R-1", "Regulatory lease name=FLATS", "Regulatory well number=1A", "Comments=From the old list"),
                Row("red mesa oil", "FLATS UNIT", "2", n.ShutIn, "Battery=flats battery", "Route=RIVER"),
                Row("Red Mesa Oil", "Draw", "1", n.Status)), "caprock-wells.xlsx");

            // Each new thing once, under the spelling the file first gave it.
            var red = (await Operators.GetListAsync()).Single(x => x.Name == "Red Mesa Oil");
            (await Operators.GetCountAsync()).ShouldBe(2);
            (await Leases.GetListAsync(x => x.OperatorId == red.Id)).Select(x => x.Name).OrderBy(x => x).ShouldBe(new[] { "Draw", "Flats Unit" });
            var battery = (await Batteries.GetListAsync()).Single(x => x.Name == "Flats Battery");
            (battery.OperatorId, battery.IsActive).ShouldBe((red.Id, true));
            (await Batteries.GetCountAsync()).ShouldBe(3);
            var items = await Items.GetListAsync();
            items.Count(x => x.Kind == ListKind.Field && x.Name == "Flats").ShouldBe(1);
            items.Count(x => x.Kind == ListKind.Route && x.Name == "River").ShouldBe(1);
            items.Count(x => x.Kind == ListKind.Foreman && x.Name == "M. Tanaka").ShouldBe(1);

            var well = await WellAsync("Flats Unit", "1");
            (well.Operator.Name, well.Lease.Name, well.WellNumber, well.ApiNumber, well.Comments).ShouldBe(("Red Mesa Oil", "Flats Unit", "1", "4200000001", "From the old list"));
            var bore = well.Wellbores.Single();
            (bore.SpudDate, bore.TotalDepth, bore.Latitude, bore.Longitude).ShouldBe((new DateOnly(2018, 11, 4), 8450m, 31.9001m, -102.1002m));
            var completion = bore.Completions.Single();
            (completion.Field!.Name, completion.RegulatoryId, completion.RegulatoryLeaseName, completion.RegulatoryWellNumber).ShouldBe(("Flats", "R-1", "FLATS", "1A"));
            (completion.WorkingInterest, completion.NetOilInterest, completion.NetGasInterest).ShouldBe((0.875m, 0.7m, 0.65m));
            var now = completion.Current;
            (now.EffectiveDate, now.Status.Id, now.Class!.Name, now.LiftType!.Name, now.Battery!.Name, now.Route!.Name, now.Foreman!.Name)
                .ShouldBe((new DateOnly(2019, 3, 1), b.Active, n.Class, n.Lift, "Flats Battery", "River", "M. Tanaka"));

            var second = (await WellAsync("Flats Unit", "2")).Wellbores.Single().Completions.Single().Current;
            (second.Status.Id, second.EffectiveDate, second.Battery!.Id, second.Route!.Name, second.Class, second.Foreman).ShouldBe((b.ShutIn, Today, battery.Id, "River", null, null));

            (record.FileName, record.Wells, record.Operators, record.Leases, record.Batteries, record.Fields, record.Routes, record.Foremen, record.AlreadyHere)
                .ShouldBe(("caprock-wells.xlsx", 3, 1, 2, 1, 1, 1, 1, 0));
            (await Imports.GetListAsync()).Single().Id.ShouldBe(record.Id);
        });
    }

    [Fact]
    public async Task What_is_already_here_is_used_as_it_is_spelled_and_not_added_again()
    {
        var tenant = await NewTenantAsync("il-reuse");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var n = await NamesAsync(b);
            var before = (await Operators.GetCountAsync(), await Leases.GetCountAsync(), await Batteries.GetCountAsync(), await Items.GetCountAsync());
            var operatorName = (await Operators.GetAsync(b.OperatorId)).Name;

            var (_, record) = await LoadAsync(File(Row(operatorName.ToUpperInvariant(), "arroyo state", "7", n.Status, "Battery=ARROYO CENTRAL", "Route= route a ")));

            (await Operators.GetCountAsync(), await Leases.GetCountAsync(), await Batteries.GetCountAsync(), await Items.GetCountAsync()).ShouldBe(before);
            var well = await WellAsync("Arroyo State", "7");
            var now = well.Wellbores.Single().Completions.Single().Current;
            (well.Lease.Id, now.Battery!.Id, now.Route!.Id).ShouldBe((b.LeaseId, b.BatteryId, b.RouteId));
            (record.Wells, record.Operators, record.Leases, record.Batteries, record.Routes).ShouldBe((1, 0, 0, 0, 0));
        });
    }

    [Fact]
    public async Task A_well_it_makes_is_the_well_the_Add_well_page_would_make()
    {
        var tenant = await NewTenantAsync("il-same");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var n = await NamesAsync(b);
            var operatorName = (await Operators.GetAsync(b.OperatorId)).Name;
            var world = await GetRequiredService<ImportWorldLoader>().LoadAsync();

            await LoadAsync(File(Row(operatorName, "Arroyo State", "7", n.Status, "Status since=2020-01-15", "API number=4200000007", "Battery=Arroyo Central", "Route=Route A",
                $"Class={n.Class}", $"Lift type={n.Lift}", "Spud date=2018-11-04", "Total depth=8450", "Latitude=31.9", "Longitude=-102.1",
                "Working interest=100", "Net oil interest=80", "Net gas interest=80", "Regulatory id=R-7", "Comments=Same either way")));
            var byHand = await Wells.CreateAsync(new CreateWellDto
            {
                LeaseId = b.LeaseId, WellNumber = "8", ApiNumber = "4200000008", Comments = "Same either way",
                Wellbore = new SaveWellboreDto { SpudDate = new DateOnly(2018, 11, 4), TotalDepth = 8450, Latitude = 31.9m, Longitude = -102.1m },
                Completion = new CompletionFieldsDto { RegulatoryId = "R-7", WorkingInterest = 1, NetOilInterest = 0.8m, NetGasInterest = 0.8m },
                Assignment = new SaveAssignmentDto
                {
                    EffectiveDate = new DateOnly(2020, 1, 15), StatusId = b.Active, BatteryId = b.BatteryId, RouteId = b.RouteId,
                    ClassId = world.Classes.First(x => x.IsActive).Id, LiftTypeId = world.LiftTypes.First(x => x.IsActive).Id
                }
            });

            // Both read back from the database, so that neither is a copy still in memory.
            await GetRequiredService<WellheadDynamics.WellStrap.DemoData.ILoadSession>().SaveAndReleaseAsync();
            byHand = await Wells.GetAsync(byHand.Id);
            var imported = await WellAsync("Arroyo State", "7");

            // Everything but which well it is.
            static string Shape(WellOverviewDto well)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(well);
                foreach (var id in System.Text.RegularExpressions.Regex.Matches(json, "\"[Ii]d\":\"[0-9a-f-]{36}\"").Select(x => x.Value).Distinct())
                {
                    json = json.Replace(id, "\"id\":\"-\"");
                }

                return json;
            }

            foreach (var well in new[] { imported, byHand })
            {
                well.Wellbores.Single().Completions.Single().Name = null;
            }

            static string Same(string json, string number) => json.Replace($"420000000{number}", "x").Replace($"\"WellNumber\":\"{number}\"", "\"WellNumber\":\"x\"");
            var theirs = Same(Shape(byHand), "8");
            theirs.ShouldContain("\"TotalDepth\":8450");
            theirs.ShouldContain("Same either way");
            Same(Shape(imported), "7").ShouldBe(theirs);
        });
    }

    [Fact]
    public async Task The_same_file_again_adds_nothing()
    {
        var tenant = await NewTenantAsync("il-again");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var n = await NamesAsync(b);
            var rows = new[] { Row("Red Mesa Oil", "Flats Unit", "1", n.Status, "API number=42-000-00001", "Route=River"), Row("Red Mesa Oil", "Flats Unit", "2", n.Status) };
            await LoadAsync(File(rows));
            var before = (await WellRows.GetCountAsync(), await Operators.GetCountAsync(), await Leases.GetCountAsync(), await Items.GetCountAsync());

            var (outcome, record) = await LoadAsync(File(rows), new string('n', 300) + ".xlsx");

            outcome.Check.Rows.ShouldAllBe(x => x.Verdict == ImportRowVerdict.AlreadyHere);
            outcome.Ready.ShouldBeEmpty();
            (await WellRows.GetCountAsync(), await Operators.GetCountAsync(), await Leases.GetCountAsync(), await Items.GetCountAsync()).ShouldBe(before);
            (record.Wells, record.Operators, record.AlreadyHere, record.FileName.Length).ShouldBe((0, 0, 2, 260));
            (await Imports.GetCountAsync()).ShouldBe(2);
        });
    }

    [Fact]
    public async Task One_tenants_load_is_not_anothers_and_a_dedicated_tenants_is_in_its_own_database()
    {
        var shared = await NewTenantAsync("il-shared");
        var dedicated = await NewTenantAsync("il-dedicated", TenantTier.Dedicated);
        await InTenantAsync(shared, async () =>
        {
            var b = await SeedBasicsAsync();
            await LoadAsync(File(Row("Red Mesa Oil", "Flats Unit", "1", (await NamesAsync(b)).Status)));
        });
        await InTenantAsync(dedicated, async () =>
        {
            var b = await SeedBasicsAsync();
            (await WellRows.GetCountAsync()).ShouldBe(0);
            (await Operators.GetListAsync()).ShouldNotContain(x => x.Name == "Red Mesa Oil");
            var status = (await NamesAsync(b)).Status;
            await LoadAsync(File(Row("Blue Mesa Oil", "Draw", "1", status), Row("Blue Mesa Oil", "Draw", "2", status)));
        });

        await InTenantAsync(shared, async () =>
        {
            (await WellRows.GetCountAsync()).ShouldBe(1);
            (await Imports.GetCountAsync()).ShouldBe(1);
        });
        await using var connection = new SqliteConnection($"Data Source={Databases.PathFor("il-dedicated")};Mode=ReadOnly");
        await connection.OpenAsync();
        foreach (var (table, count) in new[] { ("WsWells", 2L), ("WsWellImports", 1L) })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {table}";
            ((long)(await command.ExecuteScalarAsync())!).ShouldBe(count);
        }
    }
}

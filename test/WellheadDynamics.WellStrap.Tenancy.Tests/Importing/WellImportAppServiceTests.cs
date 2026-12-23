using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Importing;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>Import wells, as the page calls it.</summary>
public class WellImportAppServiceTests : ImportTestBase
{
    private IWellImportAppService Service => GetRequiredService<IWellImportAppService>();
    private IRepository<Well, Guid> WellRows => GetRequiredService<IRepository<Well, Guid>>();
    private IRepository<Operator, Guid> Operators => GetRequiredService<IRepository<Operator, Guid>>();
    private IRepository<WellImport, Guid> Imports => GetRequiredService<IRepository<WellImport, Guid>>();
    private IRepository<CompletionStatus, Guid> Statuses => GetRequiredService<IRepository<CompletionStatus, Guid>>();

    private static IRemoteStreamContent Upload(Stream file, string name = "caprock-wells.xlsx") => new RemoteStreamContent(file, name, WellImportTemplate.ContentType);
    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    private async Task<string> StatusAsync(Basics b) => (await Statuses.GetAsync(b.Active)).Name;

    [Fact]
    public async Task Checking_says_what_it_would_do_and_writes_nothing()
    {
        var tenant = await NewTenantAsync("ia-check");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var status = await StatusAsync(b);
            var before = (await WellRows.GetCountAsync(), await Operators.GetCountAsync());

            var check = await Service.CheckAsync(Upload(File(Row("Red Mesa Oil", "Flats Unit", "1", status, "Route=River"), Row("Red Mesa Oil", "Flats Unit", "2", "Nonsense"))));

            (check.SheetName, check.RowCount, check.Good, check.Wrong, check.AlreadyHere).ShouldBe(("Wells", 2, 1, 1, 0));
            check.Rows.Select(x => (x.Row, x.Well, x.Verdict)).ShouldBe(new[] { (2, "Flats Unit # 1", ImportRowVerdict.Good), (3, "Flats Unit # 2", ImportRowVerdict.Wrong) });
            check.WouldAdd.Select(x => x.Kind).ShouldBe(new[] { "Operators", "Leases", "Routes" });
            (await WellRows.GetCountAsync(), await Operators.GetCountAsync()).ShouldBe(before);
            (await Imports.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Loading_a_clean_file_adds_it_and_the_page_lists_the_load()
    {
        var tenant = await NewTenantAsync("ia-load");
        await SetZoneAsync(tenant, "America/Chicago");
        using var clock = TestClock.At(new DateTime(2026, 12, 23, 16, 14, 0, DateTimeKind.Utc));
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var status = await StatusAsync(b);
            (await Service.GetAsync()).Loaded.ShouldBeEmpty();

            var result = await Service.LoadAsync(Upload(File(
                Row("Red Mesa Oil", "Flats Unit", "1", status, "Route=River", "Battery=Flats Battery"),
                Row("Red Mesa Oil", "Draw", "1", status, "Route=River"),
                Row((await Operators.GetAsync(b.OperatorId)).Name, "Arroyo State", "9", status))));

            result.Loaded.ShouldBeTrue();
            (result.Check.Good, result.Check.Wrong).ShouldBe((3, 0));
            (result.Record!.Wells, result.Record.FileName, result.Record.AtText, result.Record.AddedText, result.Record.AlreadyHere)
                .ShouldBe((3, "caprock-wells.xlsx", "Dec 23, 2026 · 10:14 AM", "3 wells · 1 operator · 2 leases · 1 battery · 1 route", 0));
            (await WellRows.GetCountAsync()).ShouldBe(3);

            var page = await Service.GetAsync();
            (page.MaxRows, page.MaxBytes).ShouldBe((2000, 5 * 1024 * 1024));
            page.Loaded.Single().Id.ShouldBe(result.Record.Id);
            page.Loaded.Single().Who.ShouldNotBeNullOrWhiteSpace();
        });
    }

    [Fact]
    public async Task A_file_with_a_wrong_row_loads_nothing_and_answers_with_the_check()
    {
        var tenant = await NewTenantAsync("ia-wrong");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var status = await StatusAsync(b);

            var result = await Service.LoadAsync(Upload(File(Row("Red Mesa Oil", "Flats Unit", "1", status), Row("Red Mesa Oil", "Flats Unit", "2", status, "Total depth=deep"))));

            (result.Loaded, result.Record, result.Check.Wrong).ShouldBe((false, null, 1));
            (await WellRows.GetCountAsync()).ShouldBe(0);
            (await Operators.GetListAsync()).ShouldNotContain(x => x.Name == "Red Mesa Oil");
            (await Imports.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task What_changed_between_the_check_and_the_load_is_met_afresh()
    {
        var tenant = await NewTenantAsync("ia-changed");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var status = await StatusAsync(b);
            var operatorName = (await Operators.GetAsync(b.OperatorId)).Name;
            Stream TheFile() => File(Row(operatorName, "Arroyo State", "7", status), Row(operatorName, "Arroyo State", "8", status));
            (await Service.CheckAsync(Upload(TheFile()))).Good.ShouldBe(2);

            // Someone adds one of the wells by hand meanwhile: it is left alone and the other still loads.
            await AddWellAsync(b, "7");
            var loaded = await Service.LoadAsync(Upload(TheFile()));
            (loaded.Loaded, loaded.Record!.Wells, loaded.Record.AlreadyHere).ShouldBe((true, 1, 1));
            loaded.Check.Rows.Select(x => x.Verdict).ShouldBe(new[] { ImportRowVerdict.AlreadyHere, ImportRowVerdict.Good });

            // Someone renames the status meanwhile: the row is now wrong, and nothing loads.
            Stream Another() => File(Row(operatorName, "Arroyo State", "10", status), Row(operatorName, "Arroyo State", "11", status));
            (await Service.CheckAsync(Upload(Another()))).Good.ShouldBe(2);
            var entity = await Statuses.GetAsync(b.Active);
            entity.SetName("Renamed meanwhile");
            await Statuses.UpdateAsync(entity, autoSave: true);
            var refused = await Service.LoadAsync(Upload(Another()));
            (refused.Loaded, refused.Check.Wrong).ShouldBe((false, 2));
            (await WellRows.GetCountAsync()).ShouldBe(2);

            // And a file whose wells are all here already has nothing to load, and leaves no record of a load.
            entity.SetName(status);
            await Statuses.UpdateAsync(entity, autoSave: true);
            var nothing = await Service.LoadAsync(Upload(TheFile()));
            (nothing.Loaded, nothing.Record, nothing.Check.AlreadyHere).ShouldBe((false, null, 2));
            (await Imports.GetCountAsync()).ShouldBe(1);
        });
    }

    [Fact]
    public async Task What_is_not_a_workbook_or_is_too_big_is_refused_before_anything_else()
    {
        var tenant = await NewTenantAsync("ia-refused");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var good = Row("Red Mesa Oil", "Flats Unit", "1", await StatusAsync(b));
            foreach (var call in new Func<IRemoteStreamContent, Task>[] { x => Service.CheckAsync(x), x => Service.LoadAsync(x) })
            {
                var text = new MemoryStream(Encoding.UTF8.GetBytes("Operator,Lease"));
                var big = new MemoryStream(new byte[WellImportConsts.MaxBytes + 1]);
                (await CodeAsync(() => call(Upload(text)))).ShouldBe("WellStrap:WellImport:NotAWorkbook");
                (await CodeAsync(() => call(Upload(File(good), "wells.csv")))).ShouldBe("WellStrap:WellImport:NotAWorkbook");
                (await CodeAsync(() => call(Upload(File(good), "")))).ShouldBe("WellStrap:WellImport:NotAWorkbook");
                (await CodeAsync(() => call(Upload(big)))).ShouldBe("WellStrap:WellImport:TooBig");
                (await CodeAsync(() => call(Upload(Workbooks.One("Wells", new object?[] { "Operator", "Lease" }, new object?[] { "Red Mesa Oil", "Flats" })))))
                    .ShouldBe("WellStrap:WellImport:MissingColumn");
            }

            // Capitals in the ending are no matter.
            (await Service.CheckAsync(Upload(File(good), "WELLS.XLSX"))).Good.ShouldBe(1);
            (await WellRows.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task The_template_has_this_organizations_lists()
    {
        var tenant = await NewTenantAsync("ia-template");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();

            var file = await Service.GetTemplateAsync();

            (file.FileName, file.ContentType).ShouldBe(("wellstrap-wells-template.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
            var bytes = new MemoryStream();
            await file.GetStream().CopyToAsync(bytes);
            bytes.Position = 0;
            using var book = new XLWorkbook(bytes);
            book.Worksheet("Lists").Column(1).CellsUsed().Select(x => x.GetString()).ShouldContain(await StatusAsync(b));
        });
    }

    private Func<Task>[] EveryCall() => new Func<Task>[]
    {
        () => Service.GetAsync(), () => Service.GetTemplateAsync(), () => Service.CheckAsync(Upload(File(Row("A", "B", "1", "C")))), () => Service.LoadAsync(Upload(File(Row("A", "B", "1", "C"))))
    };

    [Fact]
    public async Task It_needs_Setup_and_well_editing_and_an_account_with_no_limits()
    {
        var tenant = await NewTenantAsync("ia-who");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            foreach (var permission in new[] { WellStrapPermissions.Setup, WellStrapPermissions.Wells.Edit })
            {
                using (Permissions.Deny(permission))
                {
                    foreach (var call in EveryCall())
                    {
                        await Should.ThrowAsync<AbpAuthorizationException>(call);
                    }
                }
            }

            var limited = Guid.NewGuid();
            await LimitAsync(limited, (AccessKind.Route, b.RouteId));
            await AsUserAsync(limited, async () =>
            {
                foreach (var call in EveryCall())
                {
                    (await CodeAsync(call)).ShouldBe("WellStrap:WellImport:NotYours");
                }
            });
            (await WellRows.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task The_host_side_has_none()
    {
        foreach (var call in EveryCall())
        {
            (await CodeAsync(call)).ShouldBe("WellStrap:WellImport:TenantOnly");
        }
    }
}

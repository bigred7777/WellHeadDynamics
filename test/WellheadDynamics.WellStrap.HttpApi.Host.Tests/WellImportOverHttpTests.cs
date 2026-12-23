using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// Import wells as a browser does it: the template fetched, filled in, and sent back as a file in a
/// form. What the service does with a file is tested elsewhere; this is that a file arrives at all.
/// </summary>
public class WellImportOverHttpTests : WellStrapHostTestBase
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static MultipartFormDataContent Form(byte[] file, string name = "caprock-wells.xlsx")
    {
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue(Xlsx);
        return new MultipartFormDataContent { { part, "file", name } };
    }

    [Fact]
    public async Task The_template_comes_down_and_filled_in_goes_up_to_be_checked_and_loaded()
    {
        var tenant = (await CreateAsync("caprock", TenantTier.Shared)).Id;
        var client = ClientFor("caprock.wellstrap.test");

        var template = await client.GetAsync("/api/app/well-import/template");
        template.IsSuccessStatusCode.ShouldBeTrue(await template.Content.ReadAsStringAsync());
        template.Content.Headers.ContentType!.MediaType.ShouldBe(Xlsx);
        template.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("wellstrap-wells-template.xlsx");

        // Filled in as a person would: a status from the Lists sheet, two wells under the example.
        byte[] filled;
        using (var book = new XLWorkbook(new MemoryStream(await template.Content.ReadAsByteArrayAsync())))
        {
            var status = book.Worksheet("Lists").Cell(2, 1).GetString();
            status.ShouldNotBeNullOrWhiteSpace();
            var wells = book.Worksheet("Wells");
            foreach (var (row, number) in new[] { (3, "1"), (4, "2") })
            {
                wells.Cell(row, 1).SetValue("Red Mesa Oil");
                wells.Cell(row, 2).SetValue("Flats Unit");
                wells.Cell(row, 3).SetValue(number);
                wells.Cell(row, 4).SetValue(status);
            }

            var stream = new MemoryStream();
            book.SaveAs(stream);
            filled = stream.ToArray();
        }

        var checkedAnswer = await client.PostAsync("/api/app/well-import/check", Form(filled));
        var checkJson = await checkedAnswer.Content.ReadAsStringAsync();
        checkedAnswer.IsSuccessStatusCode.ShouldBeTrue(checkJson);
        using (var check = JsonDocument.Parse(checkJson))
        {
            (check.RootElement.GetProperty("rowCount").GetInt32(), check.RootElement.GetProperty("good").GetInt32(), check.RootElement.GetProperty("wrong").GetInt32()).ShouldBe((2, 2, 0));
            check.RootElement.GetProperty("rows")[0].GetProperty("well").GetString().ShouldBe("Flats Unit # 1");
        }

        (await CountAsync(tenant)).ShouldBe(0);

        var loadedAnswer = await client.PostAsync("/api/app/well-import/load", Form(filled));
        var loadJson = await loadedAnswer.Content.ReadAsStringAsync();
        loadedAnswer.IsSuccessStatusCode.ShouldBeTrue(loadJson);
        using (var load = JsonDocument.Parse(loadJson))
        {
            load.RootElement.GetProperty("loaded").GetBoolean().ShouldBeTrue();
            load.RootElement.GetProperty("record").GetProperty("fileName").GetString().ShouldBe("caprock-wells.xlsx");
            load.RootElement.GetProperty("record").GetProperty("addedText").GetString().ShouldBe("2 wells · 1 operator · 1 lease");
        }

        (await CountAsync(tenant)).ShouldBe(2);

        // What is not a workbook is told in the sentence, not as a server fault.
        var refused = await client.PostAsync("/api/app/well-import/check", Form("Operator,Lease"u8.ToArray()));
        ((int)refused.StatusCode).ShouldBe(403);
        (await refused.Content.ReadAsStringAsync()).ShouldContain("This is not an Excel workbook (.xlsx).");
    }

    private async Task<long> CountAsync(Guid tenant)
    {
        using var scope = Factory.Services.CreateScope();
        using (scope.ServiceProvider.GetRequiredService<ICurrentTenant>().Change(tenant))
        using (scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            return await scope.ServiceProvider.GetRequiredService<IRepository<Well, Guid>>().GetCountAsync();
        }
    }
}

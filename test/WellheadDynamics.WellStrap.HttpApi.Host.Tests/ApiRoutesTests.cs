using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// The React app calls these addresses by hand. ABP derives them from the names of the
/// application service methods, so renaming a method or a parameter moves the address;
/// this test fails when that happens.
/// </summary>
public class ApiRoutesTests : WellStrapHostTestBase
{
    [Fact]
    public async Task The_addresses_the_React_app_calls_exist()
    {
        var json = await ClientFor("wellstrap.test").GetStringAsync("/swagger/v1/swagger.json");
        using var document = JsonDocument.Parse(json);
        var actual = new HashSet<string>();
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var verb in path.Value.EnumerateObject())
            {
                actual.Add($"{verb.Name.ToUpperInvariant()} {path.Name}");
            }
        }

        var expected = new[]
        {
            "GET /api/app/operators", "POST /api/app/operators", "PUT /api/app/operators/{id}", "DELETE /api/app/operators/{id}",
            "GET /api/app/leases", "POST /api/app/leases", "PUT /api/app/leases/{id}", "DELETE /api/app/leases/{id}",
            "GET /api/app/batteries", "POST /api/app/batteries", "PUT /api/app/batteries/{id}", "DELETE /api/app/batteries/{id}",
            "GET /api/app/lists/items", "POST /api/app/lists/item", "PUT /api/app/lists/{id}/item", "DELETE /api/app/lists/{id}/item",
            "GET /api/app/lists/statuses", "POST /api/app/lists/status", "PUT /api/app/lists/{id}/status", "DELETE /api/app/lists/{id}/status",
            "GET /api/app/lists/classes", "POST /api/app/lists/class", "PUT /api/app/lists/{id}/class", "DELETE /api/app/lists/{id}/class",
            "GET /api/app/lists/lift-types", "POST /api/app/lists/lift-type", "PUT /api/app/lists/{id}/lift-type", "DELETE /api/app/lists/{id}/lift-type",
            "GET /api/app/wells", "POST /api/app/wells", "GET /api/app/wells/{id}", "PUT /api/app/wells/{id}", "DELETE /api/app/wells/{id}",
            "POST /api/app/wells/{id}/wellbore",
            "PUT /api/app/wells/{id}/wellbore/{wellboreId}", "DELETE /api/app/wells/{id}/wellbore/{wellboreId}",
            "POST /api/app/wells/{id}/completion/{wellboreId}",
            "PUT /api/app/wells/{id}/completion/{completionId}", "DELETE /api/app/wells/{id}/completion/{completionId}",
            "POST /api/app/wells/{id}/record-change/{completionId}",
            "POST /api/app/wells/{id}/change-status/{completionId}",
            "POST /api/app/wells/{id}/record-interest/{completionId}",
            "POST /api/app/wells/{id}/correct-interest", "DELETE /api/app/wells/{id}/interest",
            "POST /api/app/wells/{id}/correct-assignment", "DELETE /api/app/wells/{id}/assignment",
            "GET /api/app/lists/string-types", "POST /api/app/lists/string-type", "PUT /api/app/lists/{id}/string-type", "DELETE /api/app/lists/{id}/string-type",
            "GET /api/app/lists/component-types", "POST /api/app/lists/component-type", "PUT /api/app/lists/{id}/component-type", "DELETE /api/app/lists/{id}/component-type",
            "GET /api/app/lists/plug-types", "POST /api/app/lists/plug-type", "PUT /api/app/lists/{id}/plug-type", "DELETE /api/app/lists/{id}/plug-type",
            "GET /api/app/lists/cement-top-methods", "POST /api/app/lists/cement-top-method", "PUT /api/app/lists/{id}/cement-top-method", "DELETE /api/app/lists/{id}/cement-top-method",
            "GET /api/app/well-detail/{id}",
            "POST /api/app/well-detail/{id}/run-string", "PUT /api/app/well-detail/{id}/string/{stringId}",
            "POST /api/app/well-detail/{id}/pull-string/{stringId}", "DELETE /api/app/well-detail/{id}/string/{stringId}",
            "POST /api/app/well-detail/{id}/component/{stringId}", "PUT /api/app/well-detail/{id}/component",
            "POST /api/app/well-detail/{id}/move-component", "DELETE /api/app/well-detail/{id}/component",
            "POST /api/app/well-detail/{id}/hole-section", "PUT /api/app/well-detail/{id}/hole-section/{holeSectionId}", "DELETE /api/app/well-detail/{id}/hole-section/{holeSectionId}",
            "POST /api/app/well-detail/{id}/cement-job", "PUT /api/app/well-detail/{id}/cement-job/{cementJobId}", "DELETE /api/app/well-detail/{id}/cement-job/{cementJobId}",
            "GET /api/app/well-detail/{id}/survey/{surveyId}", "POST /api/app/well-detail/{id}/survey",
            "PUT /api/app/well-detail/{id}/survey/{surveyId}", "DELETE /api/app/well-detail/{id}/survey/{surveyId}",
            "PUT /api/app/wells/{id}/wellbore-location/{wellboreId}",
            "GET /api/app/reports",
            "GET /api/app/reports/choices",
            "POST /api/app/reports/run",
            "POST /api/app/reports/download",
            "POST /api/app/well-detail/{id}/save-survey-stations/{surveyId}", "POST /api/app/well-detail/{id}/make-survey-definitive/{surveyId}",
            "POST /api/app/well-detail/{id}/perforation", "PUT /api/app/well-detail/{id}/perforation/{perforationId}", "DELETE /api/app/well-detail/{id}/perforation/{perforationId}",
            "POST /api/app/well-detail/{id}/plug", "PUT /api/app/well-detail/{id}/plug/{plugId}", "DELETE /api/app/well-detail/{id}/plug/{plugId}",
            "POST /api/app/well-detail/{id}/formation-top", "PUT /api/app/well-detail/{id}/formation-top/{formationTopId}", "DELETE /api/app/well-detail/{id}/formation-top/{formationTopId}",
            "POST /api/app/well-detail/{id}/fluid-level", "PUT /api/app/well-detail/{id}/fluid-level/{fluidLevelId}", "DELETE /api/app/well-detail/{id}/fluid-level/{fluidLevelId}",
            "GET /api/app/demo-data/status", "POST /api/app/demo-data/load", "POST /api/app/demo-data/detail",
            "POST /api/app/demo-data/gauging", "POST /api/app/demo-data/tests", "POST /api/app/demo-data/allocations", "POST /api/app/demo-data/surveys", "POST /api/app/demo-data/events", "POST /api/app/demo-data/costs", "POST /api/app/demo-data/partners", "POST /api/app/demo-data/drilling", "POST /api/app/demo-data/regulatory", "POST /api/app/demo-data/pumping-units",
            "GET /api/app/battery-equipment/{id}",
            "POST /api/app/battery-equipment/{id}/tank", "PUT /api/app/battery-equipment/{id}/tank/{tankId}",
            "DELETE /api/app/battery-equipment/{id}/tank/{tankId}",
            "POST /api/app/battery-equipment/{id}/save-strap-table/{tankId}",
            "DELETE /api/app/battery-equipment/{id}/strap-table/{strapTableId}",
            "POST /api/app/battery-equipment/{id}/meter", "PUT /api/app/battery-equipment/{id}/meter/{meterId}",
            "DELETE /api/app/battery-equipment/{id}/meter/{meterId}",
            "GET /api/app/gauging/batteries", "GET /api/app/gauging/{id}/sheet", "POST /api/app/gauging/{id}/save-sheet",
            "POST /api/app/gauging/{id}/close", "POST /api/app/gauging/{id}/recalculate",
            "GET /api/app/well-tests/{id}/for-well", "POST /api/app/well-tests/{id}/save", "DELETE /api/app/well-tests/{id}",
            "GET /api/app/well-tests/batteries", "GET /api/app/well-tests/{id}/sheet", "POST /api/app/well-tests/{id}/save-sheet",
            "GET /api/app/injection/{id}/for-well", "POST /api/app/injection/{id}/save", "DELETE /api/app/injection/{id}",
            "GET /api/app/injection/sheet", "POST /api/app/injection/save-sheet",
            "GET /api/app/production/month", "GET /api/app/production/{id}/battery-month", "GET /api/app/production/{id}/for-well",
            "GET /api/app/production/{id}/well-month", "GET /api/app/production/{id}/well-history", "POST /api/app/production/{id}/recalculate",
            "GET /api/app/user-access", "GET /api/app/user-access/{id}", "PUT /api/app/user-access/{id}",
            "POST /api/app/user-access/preview", "GET /api/app/user-access/mine",
            "GET /api/app/user-access/wells",
            "GET /api/app/email", "POST /api/app/email/send-test",
            "GET /api/app/today", "GET /api/app/today/limits", "PUT /api/app/today/limits",
            "GET /api/app/my-mail", "POST /api/app/my-mail", "PUT /api/app/my-mail/{id}", "DELETE /api/app/my-mail/{id}", "POST /api/app/my-mail/{id}/send-now",
            "GET /api/app/well-import", "GET /api/app/well-import/template", "POST /api/app/well-import/check", "POST /api/app/well-import/load",
            "GET /api/app/scheduled-mail-admin", "POST /api/app/scheduled-mail-admin/set", "POST /api/app/scheduled-mail-admin/{id}/stop",
            "GET /api/app/user-locks", "POST /api/app/user-locks/{id}/unlock",
            "GET /api/app/messages", "GET /api/app/messages/people", "GET /api/app/messages/{id}", "GET /api/app/messages/{id}/new",
            "GET /api/app/messages/unread-count", "POST /api/app/messages/send", "POST /api/app/messages/{id}/mark-read",
            "GET /api/app/messages/support", "GET /api/app/messages/support-new", "POST /api/app/messages/send-to-support",
            "POST /api/app/messages/mark-support-read",
            "GET /api/app/support-inbox", "GET /api/app/support-inbox/{id}", "GET /api/app/support-inbox/{id}/new",
            "GET /api/app/support-inbox/waiting-count", "POST /api/app/support-inbox/{id}/answer", "POST /api/app/support-inbox/{id}/mark-read",
            "GET /api/app/job-cost-lists/expense-items", "POST /api/app/job-cost-lists/expense-item", "PUT /api/app/job-cost-lists/{id}/expense-item",
            "DELETE /api/app/job-cost-lists/{id}/expense-item",
            "GET /api/app/job-cost-lists/service-companies", "POST /api/app/job-cost-lists/service-company", "PUT /api/app/job-cost-lists/{id}/service-company",
            "DELETE /api/app/job-cost-lists/{id}/service-company",
            "GET /api/app/drilling-operations", "POST /api/app/drilling-operations", "PUT /api/app/drilling-operations/{id}", "DELETE /api/app/drilling-operations/{id}",
            "GET /api/app/disposition-codes", "POST /api/app/disposition-codes", "PUT /api/app/disposition-codes/{id}", "DELETE /api/app/disposition-codes/{id}",
            "GET /api/app/regulatory/month", "GET /api/app/regulatory/file",
            "GET /api/app/pumping-units/{id}/for-well", "POST /api/app/pumping-units/{id}", "PUT /api/app/pumping-units/{id}", "DELETE /api/app/pumping-units/{id}",
            "POST /api/app/pumping-units/{id}/take-off", "POST /api/app/pumping-units/{id}/inspection", "PUT /api/app/pumping-units/{id}/inspection",
            "DELETE /api/app/pumping-units/{id}/inspection", "GET /api/app/pumping-units/suggestions", "GET /api/app/pumping-units/settings",
            "PUT /api/app/pumping-units/settings",
            "GET /api/app/time-zone", "GET /api/app/time-zone/choices", "PUT /api/app/time-zone",
            // After "line" and "run" the id is the day's on POST and the line's or run's on PUT and DELETE.
            "GET /api/app/drilling/{id}", "GET /api/app/drilling/{id}/day/{dayId}", "PUT /api/app/drilling/{id}/day/{dayId}",
            "POST /api/app/drilling/{id}/line/{dayId}", "PUT /api/app/drilling/{id}/line/{lineId}", "DELETE /api/app/drilling/{id}/line/{lineId}",
            "POST /api/app/drilling/{id}/bit", "PUT /api/app/drilling/{id}/bit/{bitId}", "DELETE /api/app/drilling/{id}/bit/{bitId}",
            "POST /api/app/drilling/{id}/run/{dayId}", "PUT /api/app/drilling/{id}/run/{runId}", "DELETE /api/app/drilling/{id}/run/{runId}",
            "GET /api/app/well-events", "GET /api/app/well-events/{id}", "GET /api/app/well-events/{id}/for-well",
            "POST /api/app/well-events/{id}", "PUT /api/app/well-events/{id}", "PUT /api/app/well-events/{id}/field", "DELETE /api/app/well-events/{id}",
            "POST /api/app/well-events/{id}/mark-down", "POST /api/app/well-events/{id}/mark-back-on",
            "POST /api/app/well-events/{id}/day", "PUT /api/app/well-events/{id}/day/{dayId}", "DELETE /api/app/well-events/{id}/day/{dayId}",
            "GET /api/app/targets/{id}/for-well", "POST /api/app/targets/{id}/to-completion", "PUT /api/app/targets/{id}", "DELETE /api/app/targets/{id}",
            "GET /api/app/partners", "POST /api/app/partners", "PUT /api/app/partners/{id}", "DELETE /api/app/partners/{id}",
            "GET /api/app/partners/{id}/for-well", "POST /api/app/partners/{id}/to-well", "PUT /api/app/partners/{id}/in-well/{wellPartnerId}",
            "DELETE /api/app/partners/{id}/from-well/{wellPartnerId}",
            // A cost is added to a day of the event's log, so the id after "cost" is the day's on POST and the cost's on PUT and DELETE.
            "GET /api/app/job-costs/{id}", "GET /api/app/job-costs/{id}/for-well", "POST /api/app/job-costs/{id}/set-afe",
            "POST /api/app/job-costs/{id}/cost/{dayId}", "PUT /api/app/job-costs/{id}/cost/{costId}", "DELETE /api/app/job-costs/{id}/cost/{costId}",
            "POST /api/app/job-costs/{id}/copy-day"
        };

        var missing = expected.Where(x => !actual.Contains(x)).ToList();
        missing.ShouldBeEmpty(
            "Missing: " + string.Join(", ", missing) + ". Present under /api/app: " +
            string.Join(", ", actual.Where(x => x.Contains("/api/app/")).OrderBy(x => x)));
    }

    /// <summary>The gauging list and sheet are asked for by date; the app sends it in the address.</summary>
    [Fact]
    public async Task The_gauging_addresses_take_their_date_from_the_query()
    {
        var json = await ClientFor("wellstrap.test").GetStringAsync("/swagger/v1/swagger.json");
        using var document = JsonDocument.Parse(json);
        var paths = document.RootElement.GetProperty("paths");

        string[] Query(string path, string verb = "get") => paths.GetProperty(path).GetProperty(verb).GetProperty("parameters").EnumerateArray()
            .Where(x => x.GetProperty("in").GetString() == "query")
            .Select(x => x.GetProperty("name").GetString()!)
            .OrderBy(x => x)
            .ToArray();

        Query("/api/app/gauging/batteries").ShouldBe(new[] { "Date", "Filter", "RouteId" });
        Query("/api/app/gauging/{id}/sheet").ShouldBe(new[] { "Date" });
        Query("/api/app/well-tests/{id}/sheet").ShouldBe(new[] { "Date" });
        Query("/api/app/injection/sheet").ShouldBe(new[] { "Date" });
        Query("/api/app/production/month").ShouldBe(new[] { "Month" });
        Query("/api/app/production/{id}/battery-month").ShouldBe(new[] { "Month" });
        Query("/api/app/production/{id}/well-month").ShouldBe(new[] { "Month" });
        Query("/api/app/production/{id}/well-history").ShouldBe(new[] { "Range" });
        Query("/api/app/well-tests/{id}", "delete").ShouldBe(new[] { "Date" });
        Query("/api/app/injection/{id}", "delete").ShouldBe(new[] { "Date", "Product" });
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.DemoData;

/// <summary>The demo tenant has a few completions whose interests changed, on the battery whose gauging is closed.</summary>
[Collection(SharedDemoLoad.Collection)]
public class DemoInterestsTests : ProductionTestBase
{
    [Fact]
    public async Task Three_completions_have_a_second_lower_entry_inside_closed_days()
    {
        var tenant = await LoadedDemoTenantAsync();
        await InTenantAsync(tenant, async () =>
        {
            var entries = (await GetRequiredService<IRepository<CompletionInterest, Guid>>().GetListAsync()).ToLookup(x => x.CompletionId);
            var changed = entries.Where(x => x.Count() > 1).ToList();
            changed.Count.ShouldBe(3);
            entries.ShouldAllBe(x => x.Count() <= 2);

            var closed = (await GetRequiredService<IRepository<Battery, Guid>>().GetListAsync()).Single(x => x.Name == DemoGaugingPlanBuilder.ClosedCase);
            closed.ClosedThrough.ShouldNotBeNull();
            foreach (var completion in changed)
            {
                var (first, second) = (completion.OrderBy(x => x.EffectiveDate).First(), completion.OrderBy(x => x.EffectiveDate).Last());
                second.EffectiveDate.ShouldBeLessThanOrEqualTo(closed.ClosedThrough!.Value);
                second.Working!.Value.ShouldBeLessThan(first.Working!.Value);
                second.Comments.ShouldNotBeNullOrWhiteSpace();

                // What the well's overview hands the dialog for its note.
                var wellId = (await CompletionAsync(completion.Key)).WellId;
                var overview = await GetRequiredService<IWellsAppService>().GetAsync(wellId);
                var shown = overview.Wellbores.SelectMany(x => x.Completions).Single(x => x.Id == completion.Key);
                (shown.ClosedThrough, shown.ClosedBatteryName).ShouldBe((closed.ClosedThrough, closed.Name));
                (shown.Interests.Count, shown.InterestsSince).ShouldBe((2, second.EffectiveDate));
            }
        });
    }
}

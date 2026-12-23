using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells.Events;

/// <summary>What failed and why are picked from the tenant's two lists, so the same failure is one thing.</summary>
public class WellEventFailurePicksTests : WellEventTestBase
{
    private IWellEventsAppService Service => GetRequiredService<IWellEventsAppService>();
    private IListsAppService Lists => GetRequiredService<IListsAppService>();

    private static SaveWellEventDto Job(Guid? failed = null, Guid? cause = null) =>
        new() { Category = WellEventCategory.Subsurface, Summary = "Pump change", WhatFailedId = failed, FailureCauseId = cause };

    private async Task RefusedAsync(string code, string field, Func<Task> action)
    {
        var refused = await Should.ThrowAsync<BusinessException>(action);
        refused.Code.ShouldBe($"WellStrap:WellEvents:{code}");
        refused.Data["Field"].ShouldBe(field);
    }

    private async Task MakeInactiveAsync(Guid id)
    {
        var item = (await Lists.GetItemsAsync(ListKind.FailedItem, true)).Items.Concat((await Lists.GetItemsAsync(ListKind.FailureCause, true)).Items)
            .Single(x => x.Id == id);
        await Lists.UpdateItemAsync(id, new SaveListItemDto { Kind = item.Kind, Name = item.Name, IsActive = false, SortOrder = item.SortOrder });
    }

    [Fact]
    public async Task An_event_keeps_what_was_picked_and_reads_back_its_names()
    {
        var tenant = await NewTenantAsync("fp-keep");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var wear = await ItemAsync(ListKind.FailureCause, "Wear");

            var created = await Service.CreateAsync(well.Id, Job(pump, wear));
            (created.WhatFailedId, created.WhatFailedName, created.WhatFailedActive).ShouldBe((pump, "Pump", true));
            (created.FailureCauseId, created.FailureCauseName, created.FailureCauseActive).ShouldBe((wear, "Wear", true));
            created.IsFieldOnly.ShouldBeFalse();

            var cleared = await Service.UpdateAsync(created.Id, Job(pump));
            (cleared.WhatFailedName, cleared.FailureCauseId, cleared.FailureCauseName).ShouldBe(("Pump", null, null));

            var stored = await StoredEventAsync(created.Id);
            (stored.WhatFailedId, stored.FailureCauseId).ShouldBe((pump, (Guid?)null));
        });
    }

    [Fact]
    public async Task A_pick_must_be_an_entry_of_the_right_list()
    {
        var tenant = await NewTenantAsync("fp-kind");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var wear = await ItemAsync(ListKind.FailureCause, "Wear");

            await RefusedAsync("UnknownReference", "cause", () => Service.CreateAsync(well.Id, Job(pump, pump)));
            await RefusedAsync("UnknownReference", "what failed", () => Service.CreateAsync(well.Id, Job(wear, wear)));
            await RefusedAsync("UnknownReference", "what failed", () => Service.CreateAsync(well.Id, Job(Guid.NewGuid())));
            var reason = await ReasonAsync();
            await RefusedAsync("UnknownReference", "what failed", () => Service.CreateAsync(well.Id, Job(reason)));
        });
    }

    [Fact]
    public async Task Another_tenants_entry_is_not_one_of_ours()
    {
        var other = await NewTenantAsync("fp-other");
        var theirs = Guid.Empty;
        await InTenantAsync(other, async () => theirs = await ItemAsync(ListKind.FailedItem, "Pump"));

        var tenant = await NewTenantAsync("fp-ours");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            await RefusedAsync("UnknownReference", "what failed", () => Service.CreateAsync(well.Id, Job(theirs)));
        });
    }

    [Fact]
    public async Task An_inactive_entry_is_not_offered_but_stays_where_it_is()
    {
        var tenant = await NewTenantAsync("fp-inactive");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var rods = await ItemAsync(ListKind.FailedItem, "Rods");
            var wear = await ItemAsync(ListKind.FailureCause, "Wear");
            var scale = await ItemAsync(ListKind.FailureCause, "Scale");
            var had = await Service.CreateAsync(well.Id, Job(pump, wear));
            var hadOther = await Service.CreateAsync(well.Id, Job(rods, scale));
            await MakeInactiveAsync(pump);
            await MakeInactiveAsync(wear);

            // Not for a new event, nor for one that had something else.
            await RefusedAsync("InactiveReference", "what failed", () => Service.CreateAsync(well.Id, Job(pump)));
            await RefusedAsync("InactiveReference", "cause", () => Service.CreateAsync(well.Id, Job(null, wear)));
            await RefusedAsync("InactiveReference", "what failed", () => Service.UpdateAsync(hadOther.Id, Job(pump, scale)));
            await RefusedAsync("InactiveReference", "cause", () => Service.UpdateAsync(hadOther.Id, Job(rods, wear)));

            // The event that has it keeps it through any other change, and says it is no longer offered.
            var input = Job(pump, wear);
            input.Summary = "Pump change, second look";
            var kept = await Service.UpdateAsync(had.Id, input);
            (kept.Summary, kept.WhatFailedName, kept.WhatFailedActive, kept.FailureCauseName, kept.FailureCauseActive)
                .ShouldBe(("Pump change, second look", "Pump", false, "Wear", false));
        });
    }

    [Fact]
    public async Task An_entry_an_event_uses_cannot_be_deleted()
    {
        var tenant = await NewTenantAsync("fp-inuse");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var wear = await ItemAsync(ListKind.FailureCause, "Wear");
            await Service.CreateAsync(well.Id, Job(pump, wear));

            (await Should.ThrowAsync<BusinessException>(() => Lists.DeleteItemAsync(pump))).Code.ShouldBe("WellStrap:Lists:InUse");
            (await Should.ThrowAsync<BusinessException>(() => Lists.DeleteItemAsync(wear))).Code.ShouldBe("WellStrap:Lists:InUse");
            await Lists.DeleteItemAsync(await ItemAsync(ListKind.FailedItem, "Packer"));
            await Lists.DeleteItemAsync(await ItemAsync(ListKind.FailureCause, "Scale"));
        });
    }

    [Fact]
    public async Task Field_entry_leaves_the_picks_as_they_were()
    {
        var tenant = await NewTenantAsync("fp-field");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var wear = await ItemAsync(ListKind.FailureCause, "Wear");
            var input = Job(pump, wear);
            input.DownFrom = Ago(3, 8);
            var created = await Service.CreateAsync(well.Id, input);

            var after = await Service.UpdateFieldAsync(created.Id, new SaveFieldEventDto { DownFrom = Ago(3, 6), BackOn = Ago(2, 6), Comments = "Back pumping." });

            (after.WhatFailedId, after.FailureCauseId, after.BackOn).ShouldBe((pump, wear, Ago(2, 6)));
        });
    }
}

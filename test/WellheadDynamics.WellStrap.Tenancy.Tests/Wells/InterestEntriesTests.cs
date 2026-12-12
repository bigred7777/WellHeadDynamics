using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Tenancy.Access;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells;

/// <summary>Recording, correcting and deleting a completion's interests, as the well's overview shows them.</summary>
public class InterestEntriesTests : AccessTestBase
{
    private IWellsAppService Wells => GetRequiredService<IWellsAppService>();

    private static SaveInterestDto Entry(int daysAgo, decimal? working, decimal? netOil, decimal? netGas, string? comments = null) =>
        new() { EffectiveDate = Today.AddDays(-daysAgo), WorkingInterest = working, NetOilInterest = netOil, NetGasInterest = netGas, Comments = comments };

    private static CompletionDto Only(WellOverviewDto well) => well.Wellbores.Single().Completions.Single();

    [Fact]
    public async Task Interests_are_recorded_corrected_and_deleted_and_the_overview_shows_those_in_force_today()
    {
        var tenant = await NewTenantAsync("int-entries");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            var none = Only(await Wells.GetAsync(well.Id));
            (none.Interests.Count, none.WorkingInterest, none.InterestsSince).ShouldBe((0, null, null));

            await Wells.RecordInterestAsync(well.Id, completion.Id, Entry(400, 0.875m, 0.7175m, 0.7175m));
            var after = Only(await Wells.RecordInterestAsync(well.Id, completion.Id, Entry(30, 0.75m, 0.615m, null, "  Farmout.  ")));

            // Newest first; the fields at the top are today's.
            after.Interests.Select(x => x.EffectiveDate).ShouldBe(new[] { Today.AddDays(-30), Today.AddDays(-400) });
            (after.WorkingInterest, after.NetOilInterest, after.NetGasInterest, after.InterestsSince).ShouldBe((0.75m, 0.615m, null, Today.AddDays(-30)));
            after.Interests[0].Comments.ShouldBe("Farmout.");

            var corrected = Only(await Wells.CorrectInterestAsync(well.Id, completion.Id, after.Interests[0].Id, Entry(20, 0.7m, 0.6m, 0.6m)));
            (corrected.Interests[0].EffectiveDate, corrected.NetGasInterest, corrected.Interests[0].Comments).ShouldBe((Today.AddDays(-20), 0.6m, null));
            corrected.Interests.Count.ShouldBe(2);

            // Down to none.
            await Wells.DeleteInterestAsync(well.Id, completion.Id, corrected.Interests[0].Id);
            var last = Only(await Wells.GetAsync(well.Id));
            (last.WorkingInterest, last.InterestsSince).ShouldBe((0.875m, Today.AddDays(-400)));
            var empty = Only(await Wells.DeleteInterestAsync(well.Id, completion.Id, last.Interests.Single().Id));
            (empty.Interests.Count, empty.WorkingInterest, empty.InterestsSince).ShouldBe((0, null, null));
        });

        // And it was stored.
        await InTenantAsync(tenant, async () => (await GetRequiredService<IRepository<CompletionInterest, Guid>>().GetCountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task A_new_completions_interests_are_its_first_entry_and_editing_the_completion_leaves_them_alone()
    {
        var tenant = await NewTenantAsync("int-first");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var created = await Wells.CreateAsync(new CreateWellDto
            {
                LeaseId = b.LeaseId, WellNumber = "7",
                Completion = new CompletionFieldsDto { WorkingInterest = 1m, NetOilInterest = 0.8m },
                Assignment = new SaveAssignmentDto { EffectiveDate = Today.AddDays(-50), StatusId = b.Active }
            });
            var completion = Only(created);
            completion.Interests.Single().ShouldSatisfyAllConditions(
                x => x.EffectiveDate.ShouldBe(Today.AddDays(-50)),
                x => (x.WorkingInterest, x.NetOilInterest, x.NetGasInterest).ShouldBe((1m, 0.8m, null)));

            // "Edit completion" carries the fields still, and they change nothing.
            var edited = Only(await Wells.UpdateCompletionAsync(created.Id, completion.Id, new SaveCompletionDto { Name = "Lower", WorkingInterest = 0.1m }));
            (edited.Name, edited.WorkingInterest, edited.Interests.Count).ShouldBe(("Lower", 1m, 1));

            // A second completion with no interests has no entry.
            var second = await Wells.AddCompletionAsync(created.Id, created.Wellbores.Single().Id, new SaveCompletionDto
            {
                FirstAssignment = new SaveAssignmentDto { EffectiveDate = Today.AddDays(-10), StatusId = b.Active }
            });
            second.Wellbores.Single().Completions.Single(x => x.Number == 2).Interests.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task What_is_refused_is_refused_in_words_and_changes_nothing()
    {
        var tenant = await NewTenantAsync("int-refused");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            var first = Only(await Wells.RecordInterestAsync(well.Id, completion.Id, Entry(30, 1m, 0.8m, 0.8m))).Interests.Single();

            async Task<string?> RefusedAsync(Func<Task> act) => (await Should.ThrowAsync<BusinessException>(act)).Code;
            (await RefusedAsync(() => Wells.RecordInterestAsync(well.Id, completion.Id, Entry(-1, 1m, null, null)))).ShouldBe("WellStrap:Completions:InterestFutureDate");
            (await RefusedAsync(() => Wells.RecordInterestAsync(well.Id, completion.Id, Entry(30, 0.5m, null, null)))).ShouldBe("WellStrap:Completions:InterestDuplicateDate");
            (await RefusedAsync(() => Wells.CorrectInterestAsync(well.Id, completion.Id, first.Id, Entry(-1, 1m, null, null)))).ShouldBe("WellStrap:Completions:InterestFutureDate");
            await Should.ThrowAsync<EntityNotFoundException>(() => Wells.CorrectInterestAsync(well.Id, completion.Id, Guid.NewGuid(), Entry(1, 1m, null, null)));
            await Should.ThrowAsync<EntityNotFoundException>(() => Wells.DeleteInterestAsync(well.Id, completion.Id, Guid.NewGuid()));
            var (other, _) = await AddWellAsync(b, "2");
            await Should.ThrowAsync<EntityNotFoundException>(() => Wells.RecordInterestAsync(other.Id, completion.Id, Entry(1, 1m, null, null)));

            Only(await Wells.GetAsync(well.Id)).Interests.Single().WorkingInterest.ShouldBe(1m);
        });
    }

    [Fact]
    public async Task It_takes_edit_wells_and_the_well_must_be_within_reach()
    {
        var tenant = await NewTenantAsync("int-perm");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            var entry = Only(await Wells.RecordInterestAsync(well.Id, completion.Id, Entry(30, 1m, 0.8m, 0.8m))).Interests.Single();

            // Field entry and the status permission are not enough; viewing still shows them.
            using (Permissions.Deny(WellStrapPermissions.Wells.Edit, WellStrapPermissions.Wells.Delete))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => Wells.RecordInterestAsync(well.Id, completion.Id, Entry(1, 1m, null, null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Wells.CorrectInterestAsync(well.Id, completion.Id, entry.Id, Entry(30, 0.5m, null, null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Wells.DeleteInterestAsync(well.Id, completion.Id, entry.Id));
                Only(await Wells.GetAsync(well.Id)).Interests.Count.ShouldBe(1);
            }

            // Deleting an entry takes Edit, not Delete wells.
            using (Permissions.Deny(WellStrapPermissions.Wells.Delete))
            {
                await Wells.RecordInterestAsync(well.Id, completion.Id, Entry(1, 0.5m, null, null));
            }

            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, b.Route2Id));
            await AsUserAsync(user, () => Should.ThrowAsync<EntityNotFoundException>(
                () => Wells.RecordInterestAsync(well.Id, completion.Id, Entry(2, 1m, null, null))));
        });
    }

    [Fact]
    public async Task The_overview_says_how_far_gauging_is_closed_for_the_completions_batteries()
    {
        var tenant = await NewTenantAsync("int-closed");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            var open = Only(await Wells.GetAsync(well.Id));
            (open.ClosedThrough, open.ClosedBatteryName).ShouldBe((null, null));

            // The well moved from battery 1 to battery 2 ten days ago. Battery 1 is closed further than battery 2.
            await ChangeAsync(await CompletionAsync(completion.Id), 10, b.ActiveValues with { BatteryId = b.Battery2Id });
            var batteries = GetRequiredService<IRepository<Battery, Guid>>();
            async Task CloseAsync(Guid id, int daysAgo)
            {
                var battery = await batteries.GetAsync(id);
                battery.ClosedThrough = Today.AddDays(-daysAgo);
                await batteries.UpdateAsync(battery, autoSave: true);
            }

            await CloseAsync(b.Battery2Id, 40);
            await CloseAsync(b.BatteryId, 15);

            var closed = Only(await Wells.GetAsync(well.Id));
            closed.ClosedThrough.ShouldBe(Today.AddDays(-15));
            closed.ClosedBatteryName.ShouldBe((await batteries.GetAsync(b.BatteryId)).Name);
        });
    }
}

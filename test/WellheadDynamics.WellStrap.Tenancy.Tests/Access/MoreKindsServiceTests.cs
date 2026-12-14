using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>Assigning the five further kinds to a user, and what the user then meets in the product.</summary>
public class MoreKindsServiceTests : AccessTestBase
{
    private IUserAccessAppService Access => GetRequiredService<IUserAccessAppService>();

    private sealed record Field(Basics B, Guid Office, Guid Engineer, Guid Group, Guid Status, Well One, Well Two, Well Three);

    private async Task<Guid> NewUserAsync(string name)
    {
        var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@example.test", CurrentTenant.Id);
        await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
        return user.Id;
    }

    /// <summary>Well 1 under the office and engineer; well 2 has a status of its own; well 3 is in the group. All on the first lease.</summary>
    private async Task<Field> SeedAsync()
    {
        var b = await SeedBasicsAsync();
        var lists = GetRequiredService<IListsAppService>();
        var office = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.AreaOffice, Name = "North Office" })).Id;
        var engineer = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Engineer, Name = "Ada Brandt" })).Id;
        var group = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.WellGroup, Name = "Pilot" })).Id;
        var status = (await lists.CreateStatusAsync(new SaveCompletionStatusDto { Name = "To be plugged", Code = "TBP", IsActive = true })).Id;
        var (one, _) = await AddWellAsync(b, "1", b.ActiveValues with { AreaOfficeId = office, EngineerId = engineer });
        var (two, _) = await AddWellAsync(b, "2", new AssignmentValues(status, b.Oil, b.Rod, b.Battery2Id));
        var (three, _) = await AddWellAsync(b, "30", b.ActiveValues);
        three.WellGroupId = group;
        await GetRequiredService<IRepository<Well, Guid>>().UpdateAsync(three, autoSave: true);
        return new Field(b, office, engineer, group, status, one, two, three);
    }

    private static UserAccessDto Limited(Action<UserAccessDto> fill)
    {
        var dto = new UserAccessDto { IsLimited = true };
        fill(dto);
        return dto;
    }

    [Fact]
    public async Task The_five_further_kinds_are_saved_read_back_counted_and_named()
    {
        var tenant = await NewTenantAsync("mk-save");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var user = await NewUserAsync("crew");
            var wanted = Limited(x =>
            {
                x.AreaOfficeIds = new List<Guid> { f.Office };
                x.EngineerIds = new List<Guid> { f.Engineer };
                x.WellGroupIds = new List<Guid> { f.Group };
                x.StatusIds = new List<Guid> { f.Status };
                x.WellIds = new List<Guid> { f.Two.Id, f.One.Id, f.Two.Id };
            });

            var preview = await Access.PreviewAsync(wanted);
            (preview.Wells, preview.Batteries).ShouldBe((3, 2));

            await Access.UpdateAsync(user, wanted);
            var saved = await Access.GetAsync(user);
            saved.AreaOfficeIds.ShouldBe(new[] { f.Office });
            saved.EngineerIds.ShouldBe(new[] { f.Engineer });
            saved.WellGroupIds.ShouldBe(new[] { f.Group });
            saved.StatusIds.ShouldBe(new[] { f.Status });
            saved.WellIds.OrderBy(x => x).ShouldBe(new[] { f.One.Id, f.Two.Id }.OrderBy(x => x));
            saved.Wells.Select(x => (x.Id, x.Name, x.LeaseName)).ShouldBe(new[] { (f.One.Id, "1", "Arroyo State"), (f.Two.Id, "2", "Arroyo State") });

            var row = (await Access.GetListAsync()).Items.Single(x => x.UserId == user);
            (row.AreaOffices, row.Engineers, row.WellGroups, row.Statuses, row.Wells).ShouldBe((1, 1, 1, 1, 2));

            var mine = await AsUserAsync(user, () => Access.GetMineAsync());
            mine.Assigned.Select(x => (x.Kind, x.Name)).ShouldBe(new[]
            {
                (AccessKind.AreaOffice, "North Office"), (AccessKind.Engineer, "Ada Brandt"), (AccessKind.WellGroup, "Pilot"),
                (AccessKind.Status, "To be plugged"), (AccessKind.Well, "Arroyo State # 1"), (AccessKind.Well, "Arroyo State # 2")
            });
        });
    }

    [Fact]
    public async Task What_is_assigned_must_be_of_its_kind_and_of_this_tenant()
    {
        var other = await NewTenantAsync("mk-kind-other");
        Field? theirs = null;
        await InTenantAsync(other, async () => theirs = await SeedAsync());

        var tenant = await NewTenantAsync("mk-kind");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var user = await NewUserAsync("crew");

            async Task RefusedAsync(Action<UserAccessDto> fill) =>
                (await Should.ThrowAsync<BusinessException>(() => Access.UpdateAsync(user, Limited(fill)))).Code
                    .ShouldBe(WellStrapDomainErrorCodes.Access.UnknownAssignment);

            await RefusedAsync(x => x.AreaOfficeIds = new List<Guid> { f.Engineer });
            await RefusedAsync(x => x.EngineerIds = new List<Guid> { f.Office });
            await RefusedAsync(x => x.WellGroupIds = new List<Guid> { f.B.RouteId });
            await RefusedAsync(x => x.StatusIds = new List<Guid> { f.Group });
            await RefusedAsync(x => x.WellIds = new List<Guid> { f.B.LeaseId });
            await RefusedAsync(x => x.WellIds = new List<Guid> { Guid.NewGuid() });
            await RefusedAsync(x => x.WellIds = new List<Guid> { theirs!.One.Id });
            await RefusedAsync(x => x.StatusIds = new List<Guid> { theirs!.Status });
            await RefusedAsync(x => x.EngineerIds = new List<Guid> { theirs!.Engineer });

            (await Access.GetAsync(user)).IsLimited.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Wells_are_searched_for_by_name_or_number_from_two_letters_and_twenty_at_most()
    {
        var tenant = await NewTenantAsync("mk-search");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            for (var i = 0; i < 25; i++)
            {
                await AddWellAsync(f.B, $"7{i:00}", leaseId: f.B.Lease2Id);
            }

            (await Access.GetWellsAsync("")).Items.ShouldBeEmpty();
            (await Access.GetWellsAsync(" 3 ")).Items.ShouldBeEmpty();
            (await Access.GetWellsAsync("30")).Items.Select(x => (x.Id, x.Name, x.LeaseName)).ShouldBe(new[] { (f.Three.Id, "30", "Arroyo State") });

            var byLease = (await Access.GetWellsAsync("blu")).Items;
            byLease.Count.ShouldBe(20);
            byLease.ShouldAllBe(x => x.LeaseName == "Bluff Unit");
            byLease.Select(x => x.Name).ShouldBe(byLease.Select(x => x.Name).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

            (await Access.GetWellsAsync("ARROYO")).Items.Count.ShouldBe(3);
            (await Access.GetWellsAsync("zz")).Items.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task The_search_finds_only_wells_the_searcher_can_see_and_none_of_another_tenant()
    {
        var other = await NewTenantAsync("mk-search-other");
        await InTenantAsync(other, () => SeedAsync());

        var tenant = await NewTenantAsync("mk-search-limited");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            (await Access.GetWellsAsync("arroyo")).Items.Count.ShouldBe(3);

            var admin = Guid.NewGuid();
            await LimitAsync(admin, (AccessKind.Well, f.Two.Id));
            (await AsUserAsync(admin, () => Access.GetWellsAsync("arroyo"))).Items.Select(x => x.Id).ShouldBe(new[] { f.Two.Id });

            // Reading someone's access, a limited administrator is given the names only of wells they can see themselves.
            var user = await NewUserAsync("crew");
            await Access.UpdateAsync(user, Limited(x => x.WellIds = new List<Guid> { f.One.Id, f.Two.Id }));
            var read = await AsUserAsync(admin, () => Access.GetAsync(user));
            read.WellIds.Count.ShouldBe(2);
            read.Wells.Select(x => (x.Id, x.Name)).OrderBy(x => x.Name).ShouldBe(new[] { (f.One.Id, (string?)null), (f.Two.Id, "2") }.OrderBy(x => x.Item2));
        });
    }

    [Fact]
    public async Task Deleting_what_is_assigned_removes_it_and_never_widens_what_the_user_sees()
    {
        var tenant = await NewTenantAsync("mk-delete");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var lists = GetRequiredService<IListsAppService>();
            var spareOffice = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.AreaOffice, Name = "Spare Office" })).Id;
            var spareEngineer = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Engineer, Name = "Spare Engineer" })).Id;
            var spareGroup = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.WellGroup, Name = "Spare Group" })).Id;
            var spareStatus = (await lists.CreateStatusAsync(new SaveCompletionStatusDto { Name = "Spare", Code = "SP", IsActive = true })).Id;
            var (spareWell, _) = await AddWellAsync(f.B, "99");
            var user = await NewUserAsync("crew");
            await Access.UpdateAsync(user, Limited(x =>
            {
                x.AreaOfficeIds = new List<Guid> { spareOffice };
                x.EngineerIds = new List<Guid> { spareEngineer };
                x.WellGroupIds = new List<Guid> { spareGroup };
                x.StatusIds = new List<Guid> { spareStatus };
                x.WellIds = new List<Guid> { spareWell.Id };
            }));
            (await AsUserAsync(user, () => Scope.VisibleWellIdsAsync()))!.ShouldBe(new[] { spareWell.Id });

            await lists.DeleteItemAsync(spareOffice);
            await lists.DeleteItemAsync(spareEngineer);
            await lists.DeleteItemAsync(spareGroup);
            await lists.DeleteStatusAsync(spareStatus);
            await GetRequiredService<IWellsAppService>().DeleteAsync(spareWell.Id);

            var left = await Access.GetAsync(user);
            left.IsLimited.ShouldBeTrue();
            (left.AreaOfficeIds.Count + left.EngineerIds.Count + left.WellGroupIds.Count + left.StatusIds.Count + left.WellIds.Count).ShouldBe(0);
            (await AsUserAsync(user, () => Scope.VisibleWellIdsAsync()))!.ShouldBeEmpty();
        });
    }

    /// <summary>A contract crew: the wells with one status, and one well named. What they meet across the product.</summary>
    [Fact]
    public async Task A_user_limited_by_a_status_and_a_named_well_meets_only_those_wells()
    {
        var tenant = await NewTenantAsync("mk-product");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var user = await NewUserAsync("crew");
            await Access.UpdateAsync(user, Limited(x =>
            {
                x.StatusIds = new List<Guid> { f.Status };
                x.WellIds = new List<Guid> { f.Three.Id };
            }));
            var wells = GetRequiredService<IWellsAppService>();

            await AsUserAsync(user, async () =>
            {
                var list = await wells.GetListAsync(new WellListInput());
                list.Items.Select(x => x.Id).OrderBy(x => x).ShouldBe(new[] { f.Two.Id, f.Three.Id }.OrderBy(x => x));
                (await wells.GetAsync(f.Two.Id)).Id.ShouldBe(f.Two.Id);
                await Should.ThrowAsync<EntityNotFoundException>(() => wells.GetAsync(f.One.Id));

                var report = await GetRequiredService<IReportsAppService>().RunAsync(new RunReportDto { Key = "well-list" });
                report.RowCount.ShouldBe(2);
            });

            // The day well 2's status changes, it is gone for them; the named well stays whatever its status.
            var completion = (await GetRequiredService<IRepository<Completion, Guid>>().GetListAsync(x => x.WellId == f.Two.Id, includeDetails: true)).Single();
            await ChangeAsync(completion, 0, new AssignmentValues(f.B.ShutIn, f.B.Oil, f.B.Rod, f.B.Battery2Id));
            await AsUserAsync(user, async () =>
            {
                (await wells.GetListAsync(new WellListInput())).Items.Select(x => x.Id).ShouldBe(new[] { f.Three.Id });
                await Should.ThrowAsync<EntityNotFoundException>(() => wells.GetAsync(f.Two.Id));
            });
        });
    }

    /// <summary>
    /// Until stage 26 a change of status could not take a well out of anyone's access, so the
    /// status-only change did not ask. Now it can, and it asks like every other change.
    /// </summary>
    [Fact]
    public async Task A_change_of_status_that_takes_the_well_out_of_the_users_own_access_needs_saying_so()
    {
        var tenant = await NewTenantAsync("mk-leave");
        Guid user = default, wellId = default, completionId = default, shutInId = default;
        DateOnly today = default;
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            user = await NewUserAsync("crew");
            await Access.UpdateAsync(user, Limited(x => x.StatusIds = new List<Guid> { f.Status }));
            wellId = f.Two.Id;
            completionId = (await GetRequiredService<IRepository<Completion, Guid>>().GetListAsync(x => x.WellId == wellId)).Single().Id;
            shutInId = f.B.ShutIn;
            today = GetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>().Today;
        });

        // As a request, so that what a refused call leaves behind is what the product would leave.
        (await Should.ThrowAsync<BusinessException>(() => AsARequestAsync(tenant, () => AsUserAsync(user, () =>
            GetRequiredService<IWellsAppService>().ChangeStatusAsync(wellId, completionId, new ChangeStatusDto { EffectiveDate = today, StatusId = shutInId })))))
            .Code.ShouldBe(WellStrapDomainErrorCodes.Access.WouldLeaveYourAccess);

        // Nothing was saved by the refused change; said so, it is saved and the well is gone for them.
        await InTenantAsync(tenant, async () =>
        {
            var crew = user;
            var wells = GetRequiredService<IWellsAppService>();
            var mine = (await AsUserAsync(crew, () => wells.GetListAsync(new WellListInput()))).Items.Single();
            mine.StatusName.ShouldBe("To be plugged");
            var completion = new { Id = completionId };
            var shutIn = shutInId;

            await AsUserAsync(crew, async () =>
            {
                await wells.ChangeStatusAsync(mine.Id, completion.Id, new ChangeStatusDto { EffectiveDate = today, StatusId = shutIn, ConfirmLeavesAccess = true });
                (await wells.GetListAsync(new WellListInput())).Items.ShouldBeEmpty();
            });
        });
    }
}

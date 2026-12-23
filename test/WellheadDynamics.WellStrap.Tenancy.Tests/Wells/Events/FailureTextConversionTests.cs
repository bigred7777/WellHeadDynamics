using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Data;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells.Events;

/// <summary>
/// What was typed as "what failed" and "cause" before they were picked from lists. An upgrade turns
/// each into a list entry. Nothing typed may be lost.
/// </summary>
public class FailureTextConversionTests : WellEventTestBase
{
    private FailureTextConversion Conversion => GetRequiredService<FailureTextConversion>();
    private IRepository<ListItem, Guid> Items => GetRequiredService<IRepository<ListItem, Guid>>();

    private static WellEventValues Job(string summary = "Pump change") => new(WellEventCategory.Subsurface, summary);

    /// <summary>An event as one written before this stage is found: with typed text and no pick.</summary>
    private async Task<Guid> TypedAsync(Well well, int daysAgo, string? failed, string? cause = null, string? comments = null)
    {
        var e = await Events.CreateAsync(well, Job() with { WorkStarted = DateOnly.FromDateTime(DateTime.Today.AddDays(-daysAgo)), Comments = comments });
        typeof(WellEvent).GetProperty(nameof(WellEvent.WhatFailedText))!.SetValue(e, failed);
        typeof(WellEvent).GetProperty(nameof(WellEvent.FailureCauseText))!.SetValue(e, cause);
        await EventRepository.UpdateAsync(e, autoSave: true);
        return e.Id;
    }

    private async Task<ListItem[]> OfAsync(ListKind kind) => (await Items.GetListAsync(x => x.Kind == kind)).OrderBy(x => x.SortOrder).ToArray();

    private async Task<Well> WellAsync()
    {
        var b = await SeedBasicsAsync();
        return (await AddWellAsync(b, "1")).well;
    }

    [Theory]
    [InlineData("rods", "rods")]
    [InlineData("  Rod   parted \t", "Rod parted")]
    [InlineData("a\nb", "a b")]
    public void Typed_text_is_tidied(string typed, string tidy)
    {
        FailureTextConversion.Tidy(typed).ShouldBe(tidy);
    }

    [Fact]
    public async Task Three_spellings_become_one_inactive_entry()
    {
        var tenant = await NewTenantAsync("ftc-three");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            var before = (await OfAsync(ListKind.FailedItem)).Length;
            var second = await TypedAsync(well, 5, "Rod  Parted ");
            var first = await TypedAsync(well, 9, "rod parted");
            var third = await TypedAsync(well, 2, "ROD PARTED");

            (await Conversion.ConvertAsync(tenant)).ShouldBe(3);

            var entries = await OfAsync(ListKind.FailedItem);
            entries.Length.ShouldBe(before + 1);
            var made = entries.Last();
            // Named as first met, by the events' dates; after the others; and not offered until the tenant says so.
            (made.Name, made.IsActive).ShouldBe(("rod parted", false));
            foreach (var id in new[] { first, second, third })
            {
                var e = await StoredEventAsync(id);
                (e.WhatFailedId, e.WhatFailedText, e.FailureCauseId, e.FailureCauseText).ShouldBe((made.Id, null, null, null));
            }
        });
    }

    [Fact]
    public async Task Text_matching_a_starter_entry_uses_it()
    {
        var tenant = await NewTenantAsync("ftc-starter");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            var failedBefore = (await OfAsync(ListKind.FailedItem)).Length;
            var causesBefore = (await OfAsync(ListKind.FailureCause)).Length;
            var id = await TypedAsync(well, 3, "  rods ", "SAND  OR solids");

            (await Conversion.ConvertAsync(tenant)).ShouldBe(1);

            var e = await StoredEventAsync(id);
            var rods = (await OfAsync(ListKind.FailedItem)).Single(x => x.Name == "Rods");
            var sand = (await OfAsync(ListKind.FailureCause)).Single(x => x.Name == "Sand or solids");
            (e.WhatFailedId, e.FailureCauseId).ShouldBe((rods.Id, sand.Id));
            (rods.IsActive, sand.IsActive).ShouldBe((true, true));
            (await OfAsync(ListKind.FailedItem)).Length.ShouldBe(failedBefore);
            (await OfAsync(ListKind.FailureCause)).Length.ShouldBe(causesBefore);
        });
    }

    [Fact]
    public async Task The_same_words_in_the_other_list_are_another_entry()
    {
        var tenant = await NewTenantAsync("ftc-kinds");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            var id = await TypedAsync(well, 3, "Wear", "Pump");

            await Conversion.ConvertAsync(tenant);

            var e = await StoredEventAsync(id);
            var failed = await Items.GetAsync(e.WhatFailedId!.Value);
            var cause = await Items.GetAsync(e.FailureCauseId!.Value);
            (failed.Kind, failed.Name, failed.IsActive).ShouldBe((ListKind.FailedItem, "Wear", false));
            (cause.Kind, cause.Name, cause.IsActive).ShouldBe((ListKind.FailureCause, "Pump", false));
        });
    }

    [Fact]
    public async Task Running_twice_changes_nothing()
    {
        var tenant = await NewTenantAsync("ftc-twice");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            await TypedAsync(well, 3, "Insert pump", "Worn barrel");
            await Conversion.ConvertAsync(tenant);
            var failed = (await OfAsync(ListKind.FailedItem)).Select(x => (x.Id, x.Name, x.IsActive, x.SortOrder)).ToArray();
            var causes = (await OfAsync(ListKind.FailureCause)).Select(x => (x.Id, x.Name, x.IsActive, x.SortOrder)).ToArray();

            (await Conversion.ConvertAsync(tenant)).ShouldBe(0);

            (await OfAsync(ListKind.FailedItem)).Select(x => (x.Id, x.Name, x.IsActive, x.SortOrder)).ToArray().ShouldBe(failed);
            (await OfAsync(ListKind.FailureCause)).Select(x => (x.Id, x.Name, x.IsActive, x.SortOrder)).ToArray().ShouldBe(causes);
        });
    }

    [Fact]
    public async Task An_event_already_picked_keeps_its_pick_and_loses_no_words()
    {
        var tenant = await NewTenantAsync("ftc-picked");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var picked = await Events.CreateAsync(well, Job() with { WhatFailedId = pump, Comments = "As found." });
            typeof(WellEvent).GetProperty(nameof(WellEvent.WhatFailedText))!.SetValue(picked, "Insert pump, 1.5 in");
            await EventRepository.UpdateAsync(picked, autoSave: true);
            var before = (await OfAsync(ListKind.FailedItem)).Length;

            (await Conversion.ConvertAsync(tenant)).ShouldBe(1);

            var e = await StoredEventAsync(picked.Id);
            (e.WhatFailedId, e.WhatFailedText).ShouldBe((pump, null));
            e.Comments.ShouldBe("What failed, as typed: Insert pump, 1.5 in\nAs found.");
            (await OfAsync(ListKind.FailedItem)).Length.ShouldBe(before);
        });
    }

    [Fact]
    public async Task Text_too_long_for_a_name_is_cut_and_kept_in_comments()
    {
        var tenant = await NewTenantAsync("ftc-long");
        await InTenantAsync(tenant, async () =>
        {
            var well = await WellAsync();
            var failed = "Insert pump " + new string('x', 88);
            var cause = "Worn barrel " + new string('y', 88);
            failed.Length.ShouldBe(100);
            var withComments = await TypedAsync(well, 3, failed, cause, "Pump had 14 months in the hole.");
            var crowded = await TypedAsync(well, 2, failed, null, new string('c', WellConsts.MaxCommentsLength));

            await Conversion.ConvertAsync(tenant);

            var e = await StoredEventAsync(withComments);
            (await Items.GetAsync(e.WhatFailedId!.Value)).Name.ShouldBe(failed[..ListConsts.MaxNameLength]);
            (await Items.GetAsync(e.FailureCauseId!.Value)).Name.ShouldBe(cause[..ListConsts.MaxNameLength]);
            e.Comments.ShouldBe($"What failed, as typed: {failed}\nCause, as typed: {cause}\nPump had 14 months in the hole.");

            // Comments already full: what was typed is kept whole and the old comments give way at their end.
            var full = await StoredEventAsync(crowded);
            full.Comments!.Length.ShouldBe(WellConsts.MaxCommentsLength);
            full.Comments.ShouldStartWith($"What failed, as typed: {failed}\nccc");
            // Both long events share the one entry.
            full.WhatFailedId.ShouldBe(e.WhatFailedId);
        });
    }

    [Fact]
    public async Task Each_tenant_gets_its_own_entries()
    {
        var one = await NewTenantAsync("ftc-one");
        var two = await NewTenantAsync("ftc-two");
        Guid first = default, second = default;
        await InTenantAsync(one, async () => first = await TypedAsync(await WellAsync(), 3, "Gas lock"));
        await InTenantAsync(two, async () => second = await TypedAsync(await WellAsync(), 3, "Gas lock"));

        await InTenantAsync(one, async () => (await Conversion.ConvertAsync(one)).ShouldBe(1));

        Guid? entryOfOne = null;
        await InTenantAsync(one, async () =>
        {
            entryOfOne = (await StoredEventAsync(first)).WhatFailedId;
            (await Items.GetAsync(entryOfOne!.Value)).TenantId.ShouldBe(one);
        });
        await InTenantAsync(two, async () =>
        {
            // Untouched until its own turn; then an entry of its own.
            (await StoredEventAsync(second)).WhatFailedText.ShouldBe("Gas lock");
            (await OfAsync(ListKind.FailedItem)).ShouldNotContain(x => x.Name == "Gas lock");
            await Conversion.ConvertAsync(two);
            var mine = (await StoredEventAsync(second)).WhatFailedId;
            mine.ShouldNotBeNull();
            mine.ShouldNotBe(entryOfOne);
            (await Items.GetAsync(mine!.Value)).TenantId.ShouldBe(two);
        });
    }

    [Fact]
    public async Task An_upgrade_converts_every_tenant_in_its_own_database()
    {
        var shared = await NewTenantAsync("ftc-shared");
        var dedicated = await NewTenantAsync("ftc-dedicated", TenantTier.Dedicated);
        Guid inShared = default, inDedicated = default;
        await InTenantAsync(shared, async () => inShared = await TypedAsync(await WellAsync(), 3, "Gas lock"));
        await InTenantAsync(dedicated, async () => inDedicated = await TypedAsync(await WellAsync(), 3, "Gas lock"));

        (await GetRequiredService<WellStrapDbMigrationService>().MigrateAsync()).HasFailures.ShouldBeFalse();

        await InTenantAsync(shared, async () => (await StoredEventAsync(inShared)).WhatFailedId.ShouldNotBeNull());
        await InTenantAsync(dedicated, async () =>
        {
            var e = await StoredEventAsync(inDedicated);
            (e.WhatFailedId != null, e.WhatFailedText).ShouldBe((true, null));
        });

        // The dedicated tenant's entry is in its own file and not in the host's.
        SqliteConnection.ClearAllPools();
        long Count(string file)
        {
            using var connection = new SqliteConnection($"Data Source={Databases.PathFor(file)}");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM WsListItems WHERE Name = 'Gas lock'";
            return (long)command.ExecuteScalar()!;
        }

        Count("ftc-dedicated").ShouldBe(1);
        Count("host").ShouldBe(1);
    }
}

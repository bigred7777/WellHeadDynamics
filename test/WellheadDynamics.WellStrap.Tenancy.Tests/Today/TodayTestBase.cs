using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.PumpingUnits;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Today;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Tenancy.Today;

public abstract class TodayTestBase : NetTestBase
{
    protected ITodayAppService Service => GetRequiredService<ITodayAppService>();
    protected WellEventManager Events => GetRequiredService<WellEventManager>();

    protected static DateOnly Day(int daysAgo) => Today.AddDays(-daysAgo);

    protected async Task<TodayCardDto> CardAsync(string key) => (await Service.GetAsync()).Cards.Single(x => x.Key == key);

    protected static string[] Lines(TodayCardDto card) =>
        card.Lines.Select(x => $"{x.Name}{(x.What == null ? "" : " · " + x.What)} | {(x.Marked ? "MARKED " : "")}{x.Detail}").ToArray();

    protected async Task<Guid?> ItemAsync(ListKind kind, string? name) =>
        name == null ? null : (await StoredAsync<ListItem>(x => x.Kind == kind && x.Name == name)).Single().Id;

    /// <summary>A failure filed <paramref name="daysAgo"/> days ago, with no time down.</summary>
    protected async Task FailAsync(Well well, int daysAgo, string? failed, string? cause) =>
        await Events.CreateAsync(well, new WellEventValues(
            WellEventCategory.Subsurface, $"Job {daysAgo} days ago", WorkStarted: Day(daysAgo),
            WhatFailedId: await ItemAsync(ListKind.FailedItem, failed), FailureCauseId: await ItemAsync(ListKind.FailureCause, cause)));

    /// <summary>A pumping unit set on the well on a date and never inspected.</summary>
    protected async Task SetUnitAsync(Well well, Completion completion, DateOnly setOn)
    {
        var manager = GetRequiredService<PumpingUnitManager>();
        var unit = await manager.CreateAsync(well, completion.Id, new PumpingUnitValues(
            setOn, null, "Ridgeline", "Conventional", "C-228", null, null, null, Array.Empty<decimal>(), 64, 28.9m, null, null, null, null, null,
            Enumerable.Repeat(new CounterweightValues(null, null, null), 4).ToList(), MotorKind.Electric, "Ridgeline", 30, 1170, null, null, 7.5m, 36, null, null, null));
        await GetRequiredService<IRepository<PumpingUnit, Guid>>().InsertAsync(unit, autoSave: true);
    }
}

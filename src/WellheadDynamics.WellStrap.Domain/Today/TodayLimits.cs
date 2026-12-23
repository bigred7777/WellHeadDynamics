using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Today;

/// <summary>
/// The three numbers a tenant keeps that decide what the Today page marks. Each is a limit that has
/// to be passed: a well down exactly <see cref="DaysDown"/> days is not marked.
/// </summary>
public record TodayLimits(int DaysDown, int DaysBetweenTests, int PercentUnderTarget)
{
    public static TodayLimits Default => new(7, 90, 20);

    public const string DaysDownLabel = "Days down before a well is marked";
    public const string DaysBetweenTestsLabel = "Days between well tests";
    public const string PercentUnderTargetLabel = "Percent under target";

    /// <summary>Each limit's name as the Setup page shows it, with the least and most it may be.</summary>
    public static readonly (string Label, int From, int To)[] Ranges =
    {
        (DaysDownLabel, 1, 365), (DaysBetweenTestsLabel, 1, 730), (PercentUnderTargetLabel, 1, 100)
    };

    public int[] Values => new[] { DaysDown, DaysBetweenTests, PercentUnderTarget };
}

/// <summary>Reads and keeps a tenant's <see cref="TodayLimits"/>.</summary>
public class TodayLimitsReader : ITransientDependency
{
    private static readonly string[] Names =
    {
        WellStrapSettings.TodayDaysDown, WellStrapSettings.TodayDaysBetweenTests, WellStrapSettings.TodayPercentUnderTarget
    };

    private readonly ISettingManager _settings;
    private readonly ICurrentTenant _tenant;

    public TodayLimitsReader(ISettingManager settings, ICurrentTenant tenant)
    {
        _settings = settings;
        _tenant = tenant;
    }

    /// <summary>What the tenant saved; the default for any it has not saved, or that is no longer within range.</summary>
    public async Task<TodayLimits> GetAsync()
    {
        var tenantId = TenantId();
        var values = TodayLimits.Default.Values;
        for (var i = 0; i < Names.Length; i++)
        {
            var stored = await _settings.GetOrNullForTenantAsync(Names[i], tenantId, fallback: false);
            if (int.TryParse(stored, out var value) && value >= TodayLimits.Ranges[i].From && value <= TodayLimits.Ranges[i].To)
            {
                values[i] = value;
            }
        }

        return new TodayLimits(values[0], values[1], values[2]);
    }

    /// <summary>All three or none: one out of range refuses the lot.</summary>
    public async Task SetAsync(TodayLimits limits)
    {
        var tenantId = TenantId();
        var values = limits.Values;
        for (var i = 0; i < Names.Length; i++)
        {
            var (label, from, to) = TodayLimits.Ranges[i];
            if (values[i] < from || values[i] > to)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Today.LimitOutOfRange).WithData("Limit", label).WithData("From", from).WithData("To", to);
            }
        }

        for (var i = 0; i < Names.Length; i++)
        {
            await _settings.SetForTenantAsync(tenantId, Names[i], values[i].ToString());
        }
    }

    private Guid TenantId() => _tenant.Id ?? throw new BusinessException(WellStrapDomainErrorCodes.Today.TenantOnly);
}

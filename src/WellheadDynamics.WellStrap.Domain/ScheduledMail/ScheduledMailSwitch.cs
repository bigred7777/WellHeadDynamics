using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>A tenant's one switch for scheduled mail. On until someone turns it off.</summary>
public class ScheduledMailSwitch : ITransientDependency
{
    private readonly ISettingManager _settings;
    private readonly ICurrentTenant _tenant;

    public ScheduledMailSwitch(ISettingManager settings, ICurrentTenant tenant)
    {
        _settings = settings;
        _tenant = tenant;
    }

    public virtual async Task<bool> IsOnAsync() =>
        !string.Equals(await _settings.GetOrNullForTenantAsync(WellStrapSettings.ScheduledMailEnabled, TenantId(), fallback: false), "false", StringComparison.OrdinalIgnoreCase);

    public virtual async Task SetAsync(bool on) => await _settings.SetForTenantAsync(TenantId(), WellStrapSettings.ScheduledMailEnabled, on ? "true" : "false");

    private Guid TenantId() => _tenant.Id ?? throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.TenantOnly);
}

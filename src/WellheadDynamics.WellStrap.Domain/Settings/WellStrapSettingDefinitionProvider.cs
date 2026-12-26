using Volo.Abp.Settings;

namespace WellheadDynamics.WellStrap.Settings;

public class WellStrapSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        // Kept by the server for itself: not sent to browsers and not inherited from the host.
        context.Add(new SettingDefinition(WellStrapSettings.StarterRolesOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.StarterPermissionsOffered, null, isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.EventListsOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.FailureListsOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.TodayDaysDown, null, isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.TodayDaysBetweenTests, null, isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.TodayPercentUnderTarget, null, isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.ScheduledMailEnabled, null, isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.ExpenseItemsOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.DrillingOperationsOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.DispositionCodesOffered, "false", isVisibleToClients: false, isInherited: false));
        context.Add(new SettingDefinition(WellStrapSettings.PumpingUnitIntervalMonths, "12", isVisibleToClients: false, isInherited: false));
    }
}

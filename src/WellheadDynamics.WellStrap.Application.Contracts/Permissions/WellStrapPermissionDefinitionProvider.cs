using WellheadDynamics.WellStrap.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Permissions;

public class WellStrapPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(WellStrapPermissions.GroupName);

        var tenants = myGroup.AddPermission(
            WellStrapPermissions.Tenants.Default,
            L("Permission:Tenants"),
            multiTenancySide: MultiTenancySides.Host);
        tenants.AddChild(
            WellStrapPermissions.Tenants.Manage,
            L("Permission:Tenants.Manage"),
            multiTenancySide: MultiTenancySides.Host);

        var wells = myGroup.AddPermission(
            WellStrapPermissions.Wells.Default,
            L("Permission:Wells"),
            multiTenancySide: MultiTenancySides.Tenant);
        wells.AddChild(
            WellStrapPermissions.Wells.FieldEntry,
            L("Permission:Wells.FieldEntry"),
            multiTenancySide: MultiTenancySides.Tenant);
        wells.AddChild(
            WellStrapPermissions.Wells.Status,
            L("Permission:Wells.Status"),
            multiTenancySide: MultiTenancySides.Tenant);
        wells.AddChild(
            WellStrapPermissions.Wells.Edit,
            L("Permission:Wells.Edit"),
            multiTenancySide: MultiTenancySides.Tenant);
        wells.AddChild(
            WellStrapPermissions.Wells.Delete,
            L("Permission:Wells.Delete"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.Setup,
            L("Permission:Setup"),
            multiTenancySide: MultiTenancySides.Tenant);
        var gauging = myGroup.AddPermission(
            WellStrapPermissions.Gauging.Default,
            L("Permission:Gauging"),
            multiTenancySide: MultiTenancySides.Tenant);
        gauging.AddChild(
            WellStrapPermissions.Gauging.Enter,
            L("Permission:Gauging.Enter"),
            multiTenancySide: MultiTenancySides.Tenant);
        gauging.AddChild(
            WellStrapPermissions.Gauging.Close,
            L("Permission:Gauging.Close"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.Production.Default,
            L("Permission:Production"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.Reports,
            L("Permission:Reports"),
            multiTenancySide: MultiTenancySides.Tenant);
        var jobCosts = myGroup.AddPermission(
            WellStrapPermissions.JobCosts.Default,
            L("Permission:JobCosts"),
            multiTenancySide: MultiTenancySides.Tenant);
        jobCosts.AddChild(
            WellStrapPermissions.JobCosts.Edit,
            L("Permission:JobCosts.Edit"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.DemoData,
            L("Permission:DemoData"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.Messages,
            L("Permission:Messages"),
            multiTenancySide: MultiTenancySides.Tenant);
        myGroup.AddPermission(
            WellStrapPermissions.Support,
            L("Permission:Support"),
            multiTenancySide: MultiTenancySides.Host);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<WellStrapResource>(name);
    }
}

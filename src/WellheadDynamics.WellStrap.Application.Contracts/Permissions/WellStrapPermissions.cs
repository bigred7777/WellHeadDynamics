namespace WellheadDynamics.WellStrap.Permissions;

public static class WellStrapPermissions
{
    public const string GroupName = "WellStrap";

    /// <summary>Host side only.</summary>
    public static class Tenants
    {
        public const string Default = GroupName + ".Tenants";
        public const string Manage = Default + ".Manage";
    }

    /// <summary>Tenant side. See operators, leases, wells, batteries and lists.</summary>
    public static class Wells
    {
        public const string Default = GroupName + ".Wells";
        /// <summary>Fluid levels, and a wellbore's location and directions: what is measured or found in the field.</summary>
        public const string FieldEntry = Default + ".FieldEntry";

        /// <summary>Record a new status for a completion, and nothing else about the well.</summary>
        public const string Status = Default + ".Status";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    /// <summary>Tenant side. Manage operators, leases, batteries and lists.</summary>
    public const string Setup = GroupName + ".Setup";

    /// <summary>Tenant side. Daily tank gauges, meter readings and run tickets.</summary>
    public static class Gauging
    {
        /// <summary>See the battery list and the entry sheets.</summary>
        public const string Default = GroupName + ".Gauging";

        /// <summary>Add, change and delete entries on days that are not closed.</summary>
        public const string Enter = Default + ".Enter";

        /// <summary>Close a period, change entries on closed days, and recalculate a battery.</summary>
        public const string Close = Default + ".Close";
    }

    /// <summary>Tenant side. What each battery made and how it was shared among its wells.</summary>
    /// <summary>The Reports page. Each report also needs the permission for what it reports on.</summary>
    public const string Reports = GroupName + ".Reports";

    public static class Production
    {
        /// <summary>See the production views. Recalculating allocations also needs <see cref="Gauging.Close"/>.</summary>
        public const string Default = GroupName + ".Production";
    }

    /// <summary>Tenant side. What work on a well cost. Money is not for everyone who can see a well.</summary>
    public static class JobCosts
    {
        /// <summary>See cost lines, AFE amounts and every total; run the cost reports.</summary>
        public const string Default = GroupName + ".JobCosts";

        /// <summary>Add, change and delete cost lines, and set an event's AFE.</summary>
        public const string Edit = Default + ".Edit";
    }

    /// <summary>Tenant side. Load demo data into the tenant.</summary>
    public const string DemoData = GroupName + ".DemoData";

    /// <summary>Writing to the other people of one's organization, and to support.</summary>
    public const string Messages = GroupName + ".Messages";

    /// <summary>Host side: reading and answering what tenants' people write to support.</summary>
    public const string Support = GroupName + ".Support";
}

namespace WellheadDynamics.WellStrap.Settings;

public static class WellStrapSettings
{
    private const string Prefix = "WellStrap";

    /// <summary>"true" once a tenant has been given its starter roles, so they are offered only once.</summary>
    public const string StarterRolesOffered = Prefix + ".StarterRolesOffered";

    /// <summary>The permissions added to the starter roles after the roles existed, that this tenant has already been given.</summary>
    public const string StarterPermissionsOffered = Prefix + ".StarterPermissionsOffered";

    /// <summary>"true" once a tenant has been given its starting event reasons and statuses, so they are offered only once.</summary>
    public const string EventListsOffered = Prefix + ".EventListsOffered";
    public const string FailureListsOffered = Prefix + ".FailureListsOffered";
    public const string TodayDaysDown = Prefix + ".Today.DaysDown";
    public const string TodayDaysBetweenTests = Prefix + ".Today.DaysBetweenTests";
    public const string TodayPercentUnderTarget = Prefix + ".Today.PercentUnderTarget";

    /// <summary>"false" when a tenant has switched scheduled mail off; anything else, or nothing, is on.</summary>
    public const string ScheduledMailEnabled = Prefix + ".ScheduledMail.Enabled";

    /// <summary>"true" once a tenant has been given its starting expense items, so they are offered only once.</summary>
    public const string ExpenseItemsOffered = Prefix + ".ExpenseItemsOffered";

    /// <summary>"true" once a tenant has been given its starting drilling operations.</summary>
    public const string DrillingOperationsOffered = Prefix + ".DrillingOperationsOffered";

    /// <summary>How many months a pumping unit may go between inspections before it is due.</summary>
    public const string PumpingUnitIntervalMonths = Prefix + ".PumpingUnitIntervalMonths";

    /// <summary>The tenant has been given the starting disposition codes; they are its own from then on.</summary>
    public const string DispositionCodesOffered = Prefix + ".DispositionCodesOffered";
}

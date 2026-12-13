namespace WellheadDynamics.WellStrap.Reports;

/// <summary>
/// How a report run reads the wells of a user who is limited to some of them. Few wells are asked
/// for by their ids. A long list of ids is slow to ask by, so a user who has many wells, and whose
/// wells are a good share of the tenant's, has the tenant's read once and only theirs kept. Either
/// way the run holds exactly the user's wells. The figures come from measurements written down in
/// the stage 23 design.
/// </summary>
public class ReportWorldOptions
{
    /// <summary>Up to this many visible wells, the id list is always used.</summary>
    public int ManyWells { get; set; } = 2000;

    /// <summary>
    /// The share of the tenant's wells a user must see before the tenant's are read whole. Reading
    /// whole costs by the tenant's size, so below this share the id list is kept and such a user is
    /// no slower than before.
    /// </summary>
    public decimal WholeFromShare { get; set; } = 0.25m;
}

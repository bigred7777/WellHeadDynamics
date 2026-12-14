using System;
using Volo.Abp.Timing;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>A reference to another record, with the name to show for it.</summary>
public class NamedRef
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;

    /// <summary>False when the entry has been made inactive since it was chosen.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>The short code, for statuses, classes and lift types.</summary>
    public string? Code { get; set; }
}

public abstract class WellFieldsDto
{
    [Required]
    public Guid LeaseId { get; set; }

    [Required]
    [StringLength(WellConsts.MaxWellNumberLength)]
    public string WellNumber { get; set; } = null!;

    [StringLength(WellConsts.MaxOfficialWellNumberLength)]
    public string? OfficialWellNumber { get; set; }

    /// <summary>10, 12 or 14 digits; punctuation and spaces are ignored.</summary>
    [StringLength(32)]
    public string? ApiNumber { get; set; }

    [StringLength(2)]
    public string? State { get; set; }

    [StringLength(WellConsts.MaxCountyLength)]
    public string? County { get; set; }

    [StringLength(WellConsts.MaxIdLength)]
    public string? CompanyWellId { get; set; }

    [StringLength(WellConsts.MaxRegulatoryIdLength)]
    public string? RegulatoryId { get; set; }

    [StringLength(WellConsts.MaxIdLength)]
    public string? AuxId1 { get; set; }

    [StringLength(WellConsts.MaxIdLength)]
    public string? AuxId2 { get; set; }

    public Guid? WellGroupId { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

public class UpdateWellDto : WellFieldsDto
{
    /// <summary>Said by someone limited who was told the change takes the well out of their access and saved anyway.</summary>
    public bool ConfirmLeavesAccess { get; set; }
}

public class SaveWellboreDto
{
    [StringLength(WellConsts.MaxNameLength)]
    public string? Name { get; set; }

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    [StringLength(WellConsts.MaxLegalLength)]
    public string? Section { get; set; }

    [StringLength(WellConsts.MaxLegalLength)]
    public string? Block { get; set; }

    [StringLength(WellConsts.MaxLegalLength)]
    public string? Survey { get; set; }

    [StringLength(WellConsts.MaxLegalLength)]
    public string? FootageCalls { get; set; }

    [StringLength(WellConsts.MaxLocationLength)]
    public string? GeneralLocation { get; set; }

    [StringLength(WellConsts.MaxDirectionsLength)]
    public string? DrivingDirections { get; set; }

    [Range(-2000, 30000)]
    public decimal? GroundElevation { get; set; }

    [Range(0, 200)]
    public decimal? KellyBushingHeight { get; set; }

    public DepthReference? DepthReference { get; set; }

    [Range(0, 60000)]
    public decimal? TotalDepth { get; set; }

    [Range(0, 60000)]
    public decimal? PlugBackDepth { get; set; }

    [Range(0, 60000)]
    public decimal? KickOffPoint { get; set; }

    public DateOnly? SpudDate { get; set; }
    public DateOnly? TotalDepthDate { get; set; }

    [Range(0, 60000)]
    public decimal? ProposedDepth { get; set; }

    /// <summary>The wellbore of the same well this one was sidetracked from, at the kick-off point.</summary>
    public Guid? ParentWellboreId { get; set; }

    [Range(0, 60000)]
    public decimal? EndOfCurve { get; set; }

    public bool IsHorizontal { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

public class CompletionFieldsDto
{
    [StringLength(WellConsts.MaxNameLength)]
    public string? Name { get; set; }

    public Guid? FieldId { get; set; }

    [StringLength(WellConsts.MaxRegulatoryIdLength)]
    public string? RegulatoryId { get; set; }

    [StringLength(WellConsts.MaxNameLength)]
    public string? RegulatoryLeaseName { get; set; }

    [StringLength(WellConsts.MaxOfficialWellNumberLength)]
    public string? RegulatoryWellNumber { get; set; }

    public decimal? WorkingInterest { get; set; }
    public decimal? NetOilInterest { get; set; }
    public decimal? NetGasInterest { get; set; }

    [Range(0, 100)]
    public decimal? OilGravity { get; set; }

    [Range(0, 3)]
    public decimal? WaterSpecificGravity { get; set; }

    [Range(0, 3)]
    public decimal? GasSpecificGravity { get; set; }

    [StringLength(WellConsts.MaxIdLength)]
    public string? AuxId1 { get; set; }

    [StringLength(WellConsts.MaxIdLength)]
    public string? AuxId2 { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

/// <summary>A new status for a completion. It carries nothing else, so nothing else can be changed with it.</summary>
public class ChangeStatusDto
{
    public DateOnly EffectiveDate { get; set; }

    public Guid StatusId { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }

    /// <summary>Sent again with this set after the user has agreed that the well will leave their own access.</summary>
    public bool ConfirmLeavesAccess { get; set; }
}

public class SaveAssignmentDto
{
    [Required]
    public DateOnly EffectiveDate { get; set; }

    [Required]
    public Guid StatusId { get; set; }

    public Guid? ClassId { get; set; }
    public Guid? LiftTypeId { get; set; }
    public Guid? BatteryId { get; set; }
    public Guid? AreaOfficeId { get; set; }
    public Guid? SuperintendentId { get; set; }
    public Guid? ForemanId { get; set; }
    public Guid? EngineerId { get; set; }
    public Guid? RouteId { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }

    /// <summary>Said by someone limited who was told the change takes the well out of their access and saved anyway.</summary>
    public bool ConfirmLeavesAccess { get; set; }
}

/// <summary>A completion's own fields. When adding a completion, <see cref="FirstAssignment"/> is required.</summary>
public class SaveCompletionDto : CompletionFieldsDto
{
    public SaveAssignmentDto? FirstAssignment { get; set; }
}

/// <summary>A well with its first wellbore, first completion and first assignment, created together.</summary>
public class CreateWellDto : WellFieldsDto
{
    public SaveWellboreDto Wellbore { get; set; } = new();

    public CompletionFieldsDto Completion { get; set; } = new();

    [Required]
    public SaveAssignmentDto Assignment { get; set; } = null!;
}

public class AssignmentDto
{
    public Guid Id { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public NamedRef Status { get; set; } = null!;
    public NamedRef? Class { get; set; }
    public NamedRef? LiftType { get; set; }
    public NamedRef? Battery { get; set; }
    public NamedRef? AreaOffice { get; set; }
    public NamedRef? Superintendent { get; set; }
    public NamedRef? Foreman { get; set; }
    public NamedRef? Engineer { get; set; }
    public NamedRef? Route { get; set; }
    public string? Comments { get; set; }
}

public class CompletionDto : CompletionFieldsDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public NamedRef? Field { get; set; }

    /// <summary>The assignment with the latest effective date.</summary>
    public AssignmentDto Current { get; set; } = null!;

    /// <summary>Every assignment, newest first. The first one is <see cref="Current"/>.</summary>
    public List<AssignmentDto> History { get; set; } = new();

    /// <summary>
    /// The completion's interests by date, newest first. The three interest fields above are those in
    /// force today; they are read here and written only when the completion is created.
    /// </summary>
    public List<InterestEntryDto> Interests { get; set; } = new();

    /// <summary>The date of the entry in force today, or null when there is none.</summary>
    public DateOnly? InterestsSince { get; set; }

    /// <summary>
    /// The latest day gauging is closed through at any battery this completion has flowed to, and
    /// that battery's name. An entry of interests dated on or before it changes net figures for
    /// closed days, which the screen says before saving. Null when none of them is closed.
    /// </summary>
    public DateOnly? ClosedThrough { get; set; }

    public string? ClosedBatteryName { get; set; }
}

/// <summary>A completion's interests from a date, to record or to correct. Fractions from 0 to 1; any may be left out.</summary>
public class SaveInterestDto
{
    public DateOnly EffectiveDate { get; set; }

    [Range(0, 1)]
    public decimal? WorkingInterest { get; set; }

    [Range(0, 1)]
    public decimal? NetOilInterest { get; set; }

    [Range(0, 1)]
    public decimal? NetGasInterest { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

/// <summary>A completion's interests from a date, as fractions from 0 to 1.</summary>
public class InterestEntryDto
{
    public Guid Id { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public decimal? WorkingInterest { get; set; }
    public decimal? NetOilInterest { get; set; }
    public decimal? NetGasInterest { get; set; }
    public string? Comments { get; set; }
}

/// <summary>The part of a wellbore that someone in the field may correct.</summary>
public class SaveWellboreLocationDto
{
    [StringLength(WellConsts.MaxLocationLength)]
    public string? GeneralLocation { get; set; }

    [StringLength(WellConsts.MaxDirectionsLength)]
    public string? DrivingDirections { get; set; }
}

public class WellboreDto : SaveWellboreDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public List<CompletionDto> Completions { get; set; } = new();
}

public class WellOverviewDto : WellFieldsDto
{
    public Guid Id { get; set; }
    public NamedRef Lease { get; set; } = null!;
    public NamedRef Operator { get; set; } = null!;
    public NamedRef? WellGroup { get; set; }
    public List<WellboreDto> Wellbores { get; set; } = new();

    /// <summary>When the well went down, if an event says it is down now. Wall-clock time with no zone.</summary>
    [DisableDateTimeNormalization]
    public DateTime? DownSince { get; set; }

    public Guid? DownEventId { get; set; }
    public string? DownSummary { get; set; }
}

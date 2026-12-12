using System;
using System.Collections.Generic;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>
/// A fictional operator's records, described by name with no identifiers and no database access.
/// <see cref="DemoDataLoader"/> writes it into a tenant.
/// </summary>
public record DemoDataPlan(
    string OperatorName,
    List<string> Fields,
    List<string> AreaOffices,
    List<string> Superintendents,
    List<string> Foremen,
    List<string> Engineers,
    List<string> Routes,
    List<string> WellGroups,
    List<string> Batteries,
    List<DemoLease> Leases);

public record DemoLease(string Name, List<DemoWell> Wells);

public record DemoWell(
    string WellNumber,
    string? ApiNumber,
    string State,
    string County,
    string? WellGroup,
    string Comments,
    List<DemoWellbore> Wellbores);

public record DemoWellbore(
    string? Name,
    decimal? Latitude,
    decimal? Longitude,
    decimal? GroundElevation,
    decimal? KellyBushingHeight,
    DepthReference? DepthReference,
    decimal? TotalDepth,
    decimal? PlugBackDepth,
    bool IsHorizontal,
    List<DemoCompletion> Completions,
    int? ParentNumber = null,
    decimal? KickOffPoint = null);

public record DemoCompletion(
    string? Name,
    string? Field,
    decimal? WorkingInterest,
    decimal? NetOilInterest,
    List<DemoAssignment> Assignments,
    DemoInterestChange? InterestChange = null);

/// <summary>A later, different share of a completion, from a day onwards.</summary>
public record DemoInterestChange(DateOnly From, decimal WorkingInterest, decimal NetOilInterest, string Comment);

/// <summary>Statuses, classes and lift types are named by their default codes.</summary>
public record DemoAssignment(
    DateOnly EffectiveDate,
    string StatusCode,
    string? ClassCode,
    string? LiftCode,
    string? Battery,
    string? AreaOffice,
    string? Superintendent,
    string? Foreman,
    string? Engineer,
    string? Route,
    string? Comments);

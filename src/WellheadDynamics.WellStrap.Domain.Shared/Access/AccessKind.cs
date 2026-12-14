namespace WellheadDynamics.WellStrap.Access;

/// <summary>What a limited user can be assigned: each reaches the wells and batteries that belong to it today.</summary>
public enum AccessKind
{
    Operator = 1,
    Lease = 2,
    Route = 3,
    Battery = 4,
    Foreman = 5,
    Superintendent = 6,

    // Added in stage 26. Area office, engineer and status are read from a completion's record in force
    // today, like route and foreman; the well group is the well's own; a well is named outright.
    AreaOffice = 7,
    Engineer = 8,
    WellGroup = 9,
    Status = 10,
    Well = 11
}

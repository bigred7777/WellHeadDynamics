namespace WellheadDynamics.WellStrap.Lists;

/// <summary>The name-only lists a tenant manages. They share one table.</summary>
public enum ListKind
{
    Field = 1,
    AreaOffice = 2,
    Superintendent = 3,
    Foreman = 4,
    Engineer = 5,
    Route = 6,
    WellGroup = 7,
    Formation = 8,
    MeterType = 9,

    /// <summary>Companies that buy or haul what a battery produces.</summary>
    PurchaserTransporter = 10,
    RunTicketDisposition = 11,

    /// <summary>Why a well went down or was worked on.</summary>
    EventReason = 12,

    /// <summary>How far along a well event is.</summary>
    EventStatus = 13,

    /// <summary>The part or piece of equipment that failed, picked on a well event.</summary>
    FailedItem = 14,

    /// <summary>Why it failed, picked on a well event.</summary>
    FailureCause = 15
}

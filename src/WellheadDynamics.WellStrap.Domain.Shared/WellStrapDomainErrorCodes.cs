namespace WellheadDynamics.WellStrap;

public static class WellStrapDomainErrorCodes
{
    public static class Tenant
    {
        public const string ConnectionStringRequired = "WellStrap:Tenant:ConnectionStringRequired";
        public const string ConnectionStringNotAllowed = "WellStrap:Tenant:ConnectionStringNotAllowed";
        public const string ConnectionFailed = "WellStrap:Tenant:ConnectionFailed";
        public const string ProvisioningFailed = "WellStrap:Tenant:ProvisioningFailed";
    }

    public static class Lists
    {
        public const string DuplicateName = "WellStrap:Lists:DuplicateName";
        public const string DuplicateCode = "WellStrap:Lists:DuplicateCode";
        public const string InUse = "WellStrap:Lists:InUse";
        public const string KindNotAllowed = "WellStrap:Lists:KindNotAllowed";
        public const string KindInUse = "WellStrap:Lists:KindInUse";
    }

    public static class Operators
    {
        public const string DuplicateName = "WellStrap:Operators:DuplicateName";
        public const string HasLeasesOrBatteries = "WellStrap:Operators:HasLeasesOrBatteries";
    }

    public static class Leases
    {
        public const string DuplicateName = "WellStrap:Leases:DuplicateName";
        public const string HasWells = "WellStrap:Leases:HasWells";
    }

    public static class Batteries
    {
        public const string DuplicateName = "WellStrap:Batteries:DuplicateName";
        public const string InUse = "WellStrap:Batteries:InUse";
    }

    public static class Gauging
    {
        public const string TankNameInUse = "WellStrap:Gauging:TankNameInUse";
        public const string MeterNameInUse = "WellStrap:Gauging:MeterNameInUse";
        public const string InvalidFactor = "WellStrap:Gauging:InvalidFactor";
        public const string InvalidHeight = "WellStrap:Gauging:InvalidHeight";
        public const string NegativeValue = "WellStrap:Gauging:NegativeValue";
        public const string OutOfRange = "WellStrap:Gauging:OutOfRange";
        public const string StrapRowsOutOfOrder = "WellStrap:Gauging:StrapRowsOutOfOrder";
        public const string StrapTableEmpty = "WellStrap:Gauging:StrapTableEmpty";
        public const string TankHasEntries = "WellStrap:Gauging:TankHasEntries";
        public const string MeterHasEntries = "WellStrap:Gauging:MeterHasEntries";
        public const string NotInThisBattery = "WellStrap:Gauging:NotInThisBattery";
        public const string FutureDate = "WellStrap:Gauging:FutureDate";
        public const string PeriodClosed = "WellStrap:Gauging:PeriodClosed";
        public const string WaterInOilNotOilTank = "WellStrap:Gauging:WaterInOilNotOilTank";
        public const string WaterInOilAboveVolume = "WellStrap:Gauging:WaterInOilAboveVolume";
        public const string TicketNeedsHeightsOrBarrels = "WellStrap:Gauging:TicketNeedsHeightsOrBarrels";
        public const string TicketClosingAboveOpening = "WellStrap:Gauging:TicketClosingAboveOpening";
        public const string TicketNumberInUse = "WellStrap:Gauging:TicketNumberInUse";
        public const string BsAndWOutOfRange = "WellStrap:Gauging:BsAndWOutOfRange";
        public const string InactiveEquipment = "WellStrap:Gauging:InactiveEquipment";
        public const string NotOnThisDay = "WellStrap:Gauging:NotOnThisDay";
        public const string TicketNumberMissing = "WellStrap:Gauging:TicketNumberMissing";
        public const string ReadingMissing = "WellStrap:Gauging:ReadingMissing";
        public const string DuplicateRow = "WellStrap:Gauging:DuplicateRow";
        public const string SheetChanged = "WellStrap:Gauging:SheetChanged";
        public const string CloseAfterToday = "WellStrap:Gauging:CloseAfterToday";
        public const string UnknownReference = "WellStrap:Gauging:UnknownReference";
        public const string InactiveReference = "WellStrap:Gauging:InactiveReference";
    }

    public static class WellTests
    {
        public const string NothingEntered = "WellStrap:WellTests:NothingEntered";
        public const string InvalidHours = "WellStrap:WellTests:InvalidHours";
        public const string GasInjectedNeedsHours = "WellStrap:WellTests:GasInjectedNeedsHours";
        public const string NotInThisBattery = "WellStrap:WellTests:NotInThisBattery";
    }

    public static class Wellbores
    {
        public const string ParentNotInThisWell = "WellStrap:Wellbores:ParentNotInThisWell";
        public const string ParentIsItself = "WellStrap:Wellbores:ParentIsItself";
        public const string ParentLoop = "WellStrap:Wellbores:ParentLoop";
        public const string HasSidetracks = "WellStrap:Wellbores:HasSidetracks";
    }

    public static class Wells
    {
        public const string InvalidApiNumber = "WellStrap:Wells:InvalidApiNumber";
        public const string InvalidState = "WellStrap:Wells:InvalidState";
        public const string DuplicateWellNumber = "WellStrap:Wells:DuplicateWellNumber";
        public const string DuplicateApiNumber = "WellStrap:Wells:DuplicateApiNumber";
        public const string LeaseNotFound = "WellStrap:Wells:LeaseNotFound";
        public const string LastWellbore = "WellStrap:Wells:LastWellbore";
        public const string CoordinatesIncomplete = "WellStrap:Wells:CoordinatesIncomplete";
        public const string CoordinatesOutOfRange = "WellStrap:Wells:CoordinatesOutOfRange";
        public const string PlugBackBelowTotalDepth = "WellStrap:Wells:PlugBackBelowTotalDepth";
        public const string UnknownSortField = "WellStrap:Wells:UnknownSortField";
        public const string UnknownWellGroup = "WellStrap:Wells:UnknownWellGroup";
        public const string StatusNotAllowed = "WellStrap:Wells:StatusNotAllowed";
        public const string StatusBeforeFirstRecord = "WellStrap:Wells:StatusBeforeFirstRecord";
    }

    public static class Completions
    {
        public const string DuplicateEffectiveDate = "WellStrap:Completions:DuplicateEffectiveDate";
        public const string FutureEffectiveDate = "WellStrap:Completions:FutureEffectiveDate";
        public const string LastAssignment = "WellStrap:Completions:LastAssignment";
        public const string LastCompletion = "WellStrap:Completions:LastCompletion";
        public const string UnknownReference = "WellStrap:Completions:UnknownReference";
        public const string InactiveReference = "WellStrap:Completions:InactiveReference";
        public const string WrongListKind = "WellStrap:Completions:WrongListKind";
        public const string InterestOutOfRange = "WellStrap:Completions:InterestOutOfRange";
        public const string InterestFutureDate = "WellStrap:Completions:InterestFutureDate";
        public const string InterestDuplicateDate = "WellStrap:Completions:InterestDuplicateDate";
    }

    public static class Access
    {
        public const string NotYourOwn = "WellStrap:Access:NotYourOwn";
        public const string UnknownAssignment = "WellStrap:Access:UnknownAssignment";
        public const string OutsideYourAccess = "WellStrap:Access:OutsideYourAccess";
        public const string WouldLeaveYourAccess = "WellStrap:Access:WouldLeaveYourAccess";
    }

    public static class Production
    {
        public const string InvalidMonth = "WellStrap:Production:InvalidMonth";
    }

    public static class DemoData
    {
        public const string TenantNotEmpty = "WellStrap:DemoData:TenantNotEmpty";
        public const string AlreadyRunning = "WellStrap:DemoData:AlreadyRunning";
        public const string NoDemoWells = "WellStrap:DemoData:NoDemoWells";
        public const string DetailAlreadyLoaded = "WellStrap:DemoData:DetailAlreadyLoaded";
        public const string NoDemoBatteries = "WellStrap:DemoData:NoDemoBatteries";
        public const string GaugingAlreadyLoaded = "WellStrap:DemoData:GaugingAlreadyLoaded";
        public const string TestsAlreadyLoaded = "WellStrap:DemoData:TestsAlreadyLoaded";
        public const string AllocationsAlreadyLoaded = "WellStrap:DemoData:AllocationsAlreadyLoaded";
        public const string NothingToAllocate = "WellStrap:DemoData:NothingToAllocate";
        public const string SurveysAlreadyLoaded = "WellStrap:DemoData:SurveysAlreadyLoaded";
        public const string EventsAlreadyLoaded = "WellStrap:DemoData:EventsAlreadyLoaded";
        public const string CostsAlreadyLoaded = "WellStrap:DemoData:CostsAlreadyLoaded";
        public const string NoDemoJobs = "WellStrap:DemoData:NoDemoJobs";
        public const string PartnersAlreadyLoaded = "WellStrap:DemoData:PartnersAlreadyLoaded";
        public const string DrillingAlreadyLoaded = "WellStrap:DemoData:DrillingAlreadyLoaded";
        public const string PumpingUnitsAlreadyLoaded = "WellStrap:DemoData:PumpingUnitsAlreadyLoaded";
    }

    /// <summary>Refusals shared by every downhole record.</summary>
    public static class Detail
    {
        public const string InvalidDepth = "WellStrap:Detail:InvalidDepth";
        public const string InvalidDiameter = "WellStrap:Detail:InvalidDiameter";
        public const string FutureDate = "WellStrap:Detail:FutureDate";
        public const string UnknownReference = "WellStrap:Detail:UnknownReference";
        public const string InactiveReference = "WellStrap:Detail:InactiveReference";
        public const string NotInThisWell = "WellStrap:Detail:NotInThisWell";
    }

    public static class Strings
    {
        public const string CompletionRequired = "WellStrap:Strings:CompletionRequired";
        public const string CompletionNotAllowed = "WellStrap:Strings:CompletionNotAllowed";
        public const string CompletionNotInWellbore = "WellStrap:Strings:CompletionNotInWellbore";
        public const string OverlapsAnotherString = "WellStrap:Strings:OverlapsAnotherString";
        public const string PulledBeforeRun = "WellStrap:Strings:PulledBeforeRun";
        public const string KindMismatch = "WellStrap:Strings:KindMismatch";
        public const string KindChangeWithComponents = "WellStrap:Strings:KindChangeWithComponents";
        public const string InsideDiameterNotSmaller = "WellStrap:Strings:InsideDiameterNotSmaller";
        public const string InvalidQuantity = "WellStrap:Strings:InvalidQuantity";
        public const string InvalidLength = "WellStrap:Strings:InvalidLength";
        public const string InvalidWeight = "WellStrap:Strings:InvalidWeight";
        public const string InvalidSequence = "WellStrap:Strings:InvalidSequence";
    }

    public static class Hole
    {
        public const string BottomNotBelowTop = "WellStrap:Hole:BottomNotBelowTop";
        public const string Overlap = "WellStrap:Hole:Overlap";
    }

    public static class Cement
    {
        public const string BottomNotBelowTop = "WellStrap:Cement:BottomNotBelowTop";
        public const string StringNotCasing = "WellStrap:Cement:StringNotCasing";
        public const string InvalidStage = "WellStrap:Cement:InvalidStage";
    }

    public static class Perforations
    {
        public const string BottomAboveTop = "WellStrap:Perforations:BottomAboveTop";
        public const string ClosedBeforeOpened = "WellStrap:Perforations:ClosedBeforeOpened";
        public const string InvalidShots = "WellStrap:Perforations:InvalidShots";
    }

    public static class Surveys
    {
        public const string DepthOutOfRange = "WellStrap:Surveys:DepthOutOfRange";
        public const string InclinationOutOfRange = "WellStrap:Surveys:InclinationOutOfRange";
        public const string AzimuthOutOfRange = "WellStrap:Surveys:AzimuthOutOfRange";
        public const string DuplicateDepth = "WellStrap:Surveys:DuplicateDepth";
        public const string AzimuthRequired = "WellStrap:Surveys:AzimuthRequired";
        public const string AzimuthNotAllowed = "WellStrap:Surveys:AzimuthNotAllowed";
        public const string PlanCannotBeDefinitive = "WellStrap:Surveys:PlanCannotBeDefinitive";
        public const string NotInThisWell = "WellStrap:Surveys:NotInThisWell";
    }

    public static class Plugs
    {
        public const string BottomAboveTop = "WellStrap:Plugs:BottomAboveTop";
        public const string RemovedBeforeSet = "WellStrap:Plugs:RemovedBeforeSet";
    }

    public static class Formations
    {
        public const string Duplicate = "WellStrap:Formations:Duplicate";
        public const string BottomAboveTop = "WellStrap:Formations:BottomAboveTop";
    }

    public static class FluidLevels
    {
        public const string Duplicate = "WellStrap:FluidLevels:Duplicate";
    }

    public static class Targets
    {
        public const string EndBeforeStart = "WellStrap:Targets:EndBeforeStart";
        public const string NothingGiven = "WellStrap:Targets:NothingGiven";
        public const string OutOfRange = "WellStrap:Targets:OutOfRange";
        public const string TooFine = "WellStrap:Targets:TooFine";
        public const string Overlaps = "WellStrap:Targets:Overlaps";
        public const string SameStart = "WellStrap:Targets:SameStart";
        public const string UnknownCompletion = "WellStrap:Targets:UnknownCompletion";
    }

    public static class Partners
    {
        public const string DuplicateName = "WellStrap:Partners:DuplicateName";
        public const string InUse = "WellStrap:Partners:InUse";
        public const string AlreadyInWell = "WellStrap:Partners:AlreadyInWell";
        public const string UnknownPartner = "WellStrap:Partners:UnknownPartner";
        public const string InactivePartner = "WellStrap:Partners:InactivePartner";
        public const string InterestOutOfRange = "WellStrap:Partners:InterestOutOfRange";
    }

    public static class JobCosts
    {
        public const string DuplicateName = "WellStrap:JobCosts:DuplicateName";
        public const string InUse = "WellStrap:JobCosts:InUse";
        public const string AmountZero = "WellStrap:JobCosts:AmountZero";
        public const string AmountOutOfRange = "WellStrap:JobCosts:AmountOutOfRange";
        public const string AmountTooFine = "WellStrap:JobCosts:AmountTooFine";
        public const string UnknownReference = "WellStrap:JobCosts:UnknownReference";
        public const string InactiveReference = "WellStrap:JobCosts:InactiveReference";
        public const string DayNotOfEvent = "WellStrap:JobCosts:DayNotOfEvent";
        public const string AfeAmountNeedsNumber = "WellStrap:JobCosts:AfeAmountNeedsNumber";
        public const string AfeAmountNotPositive = "WellStrap:JobCosts:AfeAmountNotPositive";
        public const string CopyTargetHasCosts = "WellStrap:JobCosts:CopyTargetHasCosts";
        public const string CopySourceEmpty = "WellStrap:JobCosts:CopySourceEmpty";
        public const string DayHasCosts = "WellStrap:JobCosts:DayHasCosts";
        public const string EventHasCosts = "WellStrap:JobCosts:EventHasCosts";
    }

    public static class PumpingUnit
    {
        public const string CompletionNotOfWell = "WellStrap:PumpingUnit:CompletionNotOfWell";
        public const string TakenOffBeforeSetOn = "WellStrap:PumpingUnit:TakenOffBeforeSetOn";
        public const string AnotherUnitStands = "WellStrap:PumpingUnit:AnotherUnitStands";
        public const string TooManyStrokes = "WellStrap:PumpingUnit:TooManyStrokes";
        public const string StrokeOutOfRange = "WellStrap:PumpingUnit:StrokeOutOfRange";
        public const string StrokeNotOffered = "WellStrap:PumpingUnit:StrokeNotOffered";
        public const string NegativeFigure = "WellStrap:PumpingUnit:NegativeFigure";
        public const string FigureTooLarge = "WellStrap:PumpingUnit:FigureTooLarge";
        public const string YearOutOfRange = "WellStrap:PumpingUnit:YearOutOfRange";
        public const string WrongWeightCount = "WellStrap:PumpingUnit:WrongWeightCount";
        public const string InspectionOutsideUnit = "WellStrap:PumpingUnit:InspectionOutsideUnit";
        public const string InspectionInFuture = "WellStrap:PumpingUnit:InspectionInFuture";
        public const string InspectionDateTaken = "WellStrap:PumpingUnit:InspectionDateTaken";
        public const string PercentOutOfRange = "WellStrap:PumpingUnit:PercentOutOfRange";
        public const string WrongGradeCount = "WellStrap:PumpingUnit:WrongGradeCount";
        public const string InspectionsOutside = "WellStrap:PumpingUnit:InspectionsOutside";
        public const string IntervalOutOfRange = "WellStrap:PumpingUnit:IntervalOutOfRange";
    }

    public static class Regulatory
    {
        public const string DuplicateCode = "WellStrap:Regulatory:DuplicateCode";
        public const string CodeInUse = "WellStrap:Regulatory:CodeInUse";
        public const string UnknownCode = "WellStrap:Regulatory:UnknownCode";
        public const string WrongProduct = "WellStrap:Regulatory:WrongProduct";
        public const string CodeNotAllowedHere = "WellStrap:Regulatory:CodeNotAllowedHere";
    }

    public static class Drilling
    {
        public const string WellboreRequired = "WellStrap:Drilling:WellboreRequired";
        public const string UnknownWellbore = "WellStrap:Drilling:UnknownWellbore";
        public const string NotADrillingEvent = "WellStrap:Drilling:NotADrillingEvent";
        public const string DownTimeNotAllowed = "WellStrap:Drilling:DownTimeNotAllowed";
        public const string CategoryFixed = "WellStrap:Drilling:CategoryFixed";
        public const string OutOfRange = "WellStrap:Drilling:OutOfRange";
        public const string TooFine = "WellStrap:Drilling:TooFine";
        public const string SameEndTime = "WellStrap:Drilling:SameEndTime";
        public const string PastTheDay = "WellStrap:Drilling:PastTheDay";
        public const string UnknownOperation = "WellStrap:Drilling:UnknownOperation";
        public const string InactiveOperation = "WellStrap:Drilling:InactiveOperation";
        public const string DuplicateOperationName = "WellStrap:Drilling:DuplicateOperationName";
        public const string OperationInUse = "WellStrap:Drilling:OperationInUse";
        public const string DuplicateBitNumber = "WellStrap:Drilling:DuplicateBitNumber";
        public const string OutBeforeIn = "WellStrap:Drilling:OutBeforeIn";
        public const string BitAlreadyRanThatDay = "WellStrap:Drilling:BitAlreadyRanThatDay";
        public const string UnknownBit = "WellStrap:Drilling:UnknownBit";
        public const string OffTheQuarterHour = "WellStrap:Drilling:OffTheQuarterHour";
    }

    public static class WellEvents
    {
        public const string SummaryRequired = "WellStrap:WellEvents:SummaryRequired";
        public const string BackOnNeedsDown = "WellStrap:WellEvents:BackOnNeedsDown";
        public const string BackOnBeforeDown = "WellStrap:WellEvents:BackOnBeforeDown";
        public const string TimeInFuture = "WellStrap:WellEvents:TimeInFuture";
        public const string AlreadyDown = "WellStrap:WellEvents:AlreadyDown";
        public const string NotDown = "WellStrap:WellEvents:NotDown";
        public const string WorkEndBeforeStart = "WellStrap:WellEvents:WorkEndBeforeStart";
        public const string DayTaken = "WellStrap:WellEvents:DayTaken";
        public const string HoursOutOfRange = "WellStrap:WellEvents:HoursOutOfRange";
        public const string FailureDepthTooDeep = "WellStrap:WellEvents:FailureDepthTooDeep";
        public const string UnknownReference = "WellStrap:WellEvents:UnknownReference";
        public const string InactiveReference = "WellStrap:WellEvents:InactiveReference";
    }

    public static class TimeZone
    {
        public const string Unknown = "WellStrap:TimeZone:Unknown";
        public const string HostHasNone = "WellStrap:TimeZone:HostHasNone";
    }

    public static class Today
    {
        public const string LimitOutOfRange = "WellStrap:Today:LimitOutOfRange";
        public const string TenantOnly = "WellStrap:Today:TenantOnly";
    }

    public static class WellImport
    {
        public const string NotAWorkbook = "WellStrap:WellImport:NotAWorkbook";
        public const string TooManyRows = "WellStrap:WellImport:TooManyRows";
        public const string NoRows = "WellStrap:WellImport:NoRows";
        public const string TooBig = "WellStrap:WellImport:TooBig";
        public const string MissingColumn = "WellStrap:WellImport:MissingColumn";
        public const string NotYours = "WellStrap:WellImport:NotYours";
        public const string TenantOnly = "WellStrap:WellImport:TenantOnly";
    }

    public static class ScheduledMail
    {
        public const string TooMany = "WellStrap:ScheduledMail:TooMany";
        public const string Duplicate = "WellStrap:ScheduledMail:Duplicate";
        public const string HourOutOfRange = "WellStrap:ScheduledMail:HourOutOfRange";
        public const string NoDay = "WellStrap:ScheduledMail:NoDay";
        public const string OneDay = "WellStrap:ScheduledMail:OneDay";
        public const string ReportRequired = "WellStrap:ScheduledMail:ReportRequired";
        public const string TenantOnly = "WellStrap:ScheduledMail:TenantOnly";
        public const string UnknownReport = "WellStrap:ScheduledMail:UnknownReport";
        public const string WellRequired = "WellStrap:ScheduledMail:WellRequired";
        public const string MailNotSetUp = "WellStrap:ScheduledMail:MailNotSetUp";
        public const string SwitchedOff = "WellStrap:ScheduledMail:SwitchedOff";
        public const string NotSent = "WellStrap:ScheduledMail:NotSent";
    }

    public static class Messages
    {
        public const string Empty = "WellStrap:Messages:Empty";
        public const string TooLong = "WellStrap:Messages:TooLong";
        public const string ToYourself = "WellStrap:Messages:ToYourself";
        public const string TooFast = "WellStrap:Messages:TooFast";
        public const string Gone = "WellStrap:Messages:Gone";
        public const string TenantOnly = "WellStrap:Messages:TenantOnly";
        public const string HostOnly = "WellStrap:Messages:HostOnly";
    }
}

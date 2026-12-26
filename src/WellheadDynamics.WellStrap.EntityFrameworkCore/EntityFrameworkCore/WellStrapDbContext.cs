using System.Threading.Tasks;
using System.Threading;
using System.Linq;
﻿using Microsoft.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.TenantManagement;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.PumpingUnits;
using WellheadDynamics.WellStrap.Regulatory;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Wells;
using WellheadDynamics.WellStrap.Wells.Surveys;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace WellheadDynamics.WellStrap.EntityFrameworkCore;

[ReplaceDbContext(typeof(IIdentityDbContext))]
[ReplaceDbContext(typeof(ITenantManagementDbContext))]
[ConnectionStringName("Default")]
public class WellStrapDbContext :
    AbpDbContext<WellStrapDbContext>,
    ITenantManagementDbContext,
    IIdentityDbContext
{
    /* Add DbSet properties for your Aggregate Roots / Entities here. */
    public DbSet<TenantProfile> TenantProfiles { get; set; }

    // Lists
    public DbSet<ListItem> ListItems { get; set; }
    public DbSet<DispositionCode> DispositionCodes { get; set; }
    public DbSet<PumpingUnit> PumpingUnits { get; set; }
    public DbSet<PumpingUnitInspection> PumpingUnitInspections { get; set; }
    public DbSet<CompletionStatus> CompletionStatuses { get; set; }
    public DbSet<CompletionClass> CompletionClasses { get; set; }
    public DbSet<LiftType> LiftTypes { get; set; }
    public DbSet<StringType> StringTypes { get; set; }
    public DbSet<ComponentType> ComponentTypes { get; set; }
    public DbSet<PlugType> PlugTypes { get; set; }
    public DbSet<CementTopMethod> CementTopMethods { get; set; }

    // Operators
    public DbSet<Operator> Operators { get; set; }
    public DbSet<Lease> Leases { get; set; }
    public DbSet<Battery> Batteries { get; set; }

    // Wells
    public DbSet<Well> Wells { get; set; }
    public DbSet<Wellbore> Wellbores { get; set; }
    public DbSet<Completion> Completions { get; set; }
    public DbSet<CompletionAssignment> CompletionAssignments { get; set; }
    public DbSet<CompletionInterest> CompletionInterests { get; set; }

    // Well detail
    public DbSet<TubularString> Strings { get; set; }
    public DbSet<StringComponent> StringComponents { get; set; }
    public DbSet<HoleSection> HoleSections { get; set; }
    public DbSet<CementJob> CementJobs { get; set; }
    public DbSet<CementStage> CementStages { get; set; }
    public DbSet<Perforation> Perforations { get; set; }
    public DbSet<Plug> Plugs { get; set; }
    public DbSet<FormationTop> FormationTops { get; set; }
    public DbSet<FluidLevel> FluidLevels { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Production.ProductionTarget> ProductionTargets { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Partners.Partner> Partners { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Partners.WellPartner> WellPartners { get; set; }
    public DbSet<WellheadDynamics.WellStrap.JobCosts.ExpenseItem> ExpenseItems { get; set; }
    public DbSet<WellheadDynamics.WellStrap.JobCosts.ServiceCompany> ServiceCompanies { get; set; }
    public DbSet<WellheadDynamics.WellStrap.JobCosts.EventCost> EventCosts { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.DrillingOperation> DrillingOperations { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.DrillingJob> DrillingJobs { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.DrillingDay> DrillingDays { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.DrillingTimeLine> DrillingTimeLines { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.DrillBit> DrillBits { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Drilling.BitRun> BitRuns { get; set; }
    public DbSet<WellEvent> WellEvents { get; set; }
    public DbSet<WellEventDay> WellEventDays { get; set; }
    public DbSet<WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailing> ScheduledMails { get; set; }
    public DbSet<WellheadDynamics.WellStrap.ScheduledMail.MailSend> MailSends { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Messaging.Conversation> Conversations { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Messaging.Message> Messages { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Messaging.SupportConversation> SupportConversations { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Messaging.SupportMessage> SupportMessages { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Messaging.SupportRead> SupportReads { get; set; }
    public DbSet<WellheadDynamics.WellStrap.Importing.WellImport> WellImports { get; set; }

    // Gauging
    public DbSet<Tank> Tanks { get; set; }
    public DbSet<StrapTable> StrapTables { get; set; }
    public DbSet<StrapTableRow> StrapTableRows { get; set; }
    public DbSet<Meter> Meters { get; set; }
    public DbSet<TankGauge> TankGauges { get; set; }
    public DbSet<MeterReading> MeterReadings { get; set; }
    public DbSet<RunTicket> RunTickets { get; set; }
    public DbSet<DirectEntry> DirectEntries { get; set; }
    public DbSet<WellTest> WellTests { get; set; }
    public DbSet<InjectionReading> InjectionReadings { get; set; }
    public DbSet<InjectionDailyVolume> InjectionDailyVolumes { get; set; }
    public DbSet<WellDailyAllocation> WellDailyAllocations { get; set; }
    public DbSet<BatteryAllocationDay> BatteryAllocationDays { get; set; }
    public DbSet<Survey> Surveys { get; set; }
    public DbSet<SurveyStation> SurveyStations { get; set; }
    public DbSet<UserAccess> UserAccess { get; set; }
    public DbSet<UserAccessAssignment> UserAccessAssignments { get; set; }
    public DbSet<TankDailyVolume> TankDailyVolumes { get; set; }
    public DbSet<MeterDailyVolume> MeterDailyVolumes { get; set; }
    public DbSet<BatteryDailyProduction> BatteryDailyProduction { get; set; }


    #region Entities from the modules

    /* Notice: We only implemented IIdentityProDbContext and ISaasDbContext
     * and replaced them for this DbContext. This allows you to perform JOIN
     * queries for the entities of these modules over the repositories easily. You
     * typically don't need that for other modules. But, if you need, you can
     * implement the DbContext interface of the needed module and use ReplaceDbContext
     * attribute just like IIdentityProDbContext and ISaasDbContext.
     *
     * More info: Replacing a DbContext of a module ensures that the related module
     * uses this DbContext on runtime. Otherwise, it will use its own DbContext class.
     */

    // Identity
    public DbSet<IdentityUser> Users { get; set; }
    public DbSet<IdentityRole> Roles { get; set; }
    public DbSet<IdentityClaimType> ClaimTypes { get; set; }
    public DbSet<OrganizationUnit> OrganizationUnits { get; set; }
    public DbSet<IdentitySecurityLog> SecurityLogs { get; set; }
    public DbSet<IdentityLinkUser> LinkUsers { get; set; }
    public DbSet<IdentityUserDelegation> UserDelegations { get; set; }
    public DbSet<IdentitySession> Sessions { get; set; }

    // Tenant Management
    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<TenantConnectionString> TenantConnectionStrings { get; set; }

    #endregion

    /// <summary>Lets a soft-deleted record's name or number be used again.</summary>
    private const string NotDeleted = "[IsDeleted] = 0";

    public WellStrapDbContext(DbContextOptions<WellStrapDbContext> options)
        : base(options)
    {

    }

    /// <summary>
    /// Before saving a change to anything a user's scope is worked out from, what this unit of work has
    /// kept of anyone's scope is dropped, so the next ask in the same request sees the change.
    /// </summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ForgetScopeIfItChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ForgetScopeIfItChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void ForgetScopeIfItChanges()
    {
        // Nothing kept, nothing to drop: seeding and most saves stop here.
        var unitOfWork = UnitOfWorkManager?.Current;
        if (!ScopeMemo.Has(unitOfWork))
        {
            return;
        }

        if (ChangeTracker.Entries().Any(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && ScopeMemo.DependsOn.Contains(x.Metadata.ClrType)))
        {
            ScopeMemo.Forget(unitOfWork);
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        /* Include modules to your migration db context */

        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureFeatureManagement();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureTenantManagement();
        builder.ConfigureBlobStoring();

        /* Configure your own tables/entities inside here */

        builder.Entity<TenantProfile>(b =>
        {
            b.ToTable("WsTenantProfiles", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
        });

        builder.Entity<ListItem>(b =>
        {
            b.ToTable("WsListItems", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Kind, x.Name }).IsUnique();
            b.HasOne<DispositionCode>().WithMany().HasForeignKey(x => x.OilDispositionCodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<DispositionCode>().WithMany().HasForeignKey(x => x.GasDispositionCodeId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PumpingUnit>(b =>
        {
            b.ToTable("WsPumpingUnits", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Ignore(x => x.Strokes);
            b.Ignore(x => x.Counterweights);
            b.Ignore(x => x.ExpectedSpm);
            foreach (var text in new[] { nameof(PumpingUnit.Maker), nameof(PumpingUnit.Type), nameof(PumpingUnit.MotorMaker) })
            {
                b.Property<string?>(text).HasMaxLength(PumpingUnitConsts.MaxNameLength);
            }

            foreach (var text in new[]
                     {
                         nameof(PumpingUnit.SerialNumber), nameof(PumpingUnit.GearboxSerial), nameof(PumpingUnit.MotorFrame), nameof(PumpingUnit.MotorSerial),
                         nameof(PumpingUnit.BeltSize)
                     })
            {
                b.Property<string?>(text).HasMaxLength(PumpingUnitConsts.MaxSerialLength);
            }

            b.Property(x => x.Designation).HasMaxLength(PumpingUnitConsts.MaxDesignationLength);
            b.Property(x => x.StrokesText).IsRequired().HasMaxLength(80);
            b.Property(x => x.Comments).HasMaxLength(PumpingUnitConsts.MaxCommentsLength);
            foreach (var figure in new[]
                     {
                         nameof(PumpingUnit.PeakTorque), nameof(PumpingUnit.StructureRating), nameof(PumpingUnit.MaxStroke), nameof(PumpingUnit.StrokeInUse),
                         nameof(PumpingUnit.Horsepower), nameof(PumpingUnit.MotorRpm), nameof(PumpingUnit.MotorSheave), nameof(PumpingUnit.UnitSheave)
                     })
            {
                b.Property<decimal?>(figure).HasPrecision(9, 2);
            }

            b.Property(x => x.GearRatio).HasPrecision(7, 3);
            void Weight(Microsoft.EntityFrameworkCore.Metadata.Builders.OwnedNavigationBuilder<PumpingUnit, Counterweight> w)
            {
                w.Property(x => x.Main).HasMaxLength(PumpingUnitConsts.MaxWeightLength);
                w.Property(x => x.Auxiliary).HasMaxLength(PumpingUnitConsts.MaxWeightLength);
                w.Property(x => x.FromEnd).HasPrecision(9, 2);
            }

            b.OwnsOne(x => x.LeadLeft, Weight);
            b.OwnsOne(x => x.LeadRight, Weight);
            b.OwnsOne(x => x.LagLeft, Weight);
            b.OwnsOne(x => x.LagRight, Weight);
            b.HasIndex(x => new { x.TenantId, x.CompletionId, x.SetOn });
            b.HasIndex(x => x.WellId);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PumpingUnitInspection>(b =>
        {
            b.ToTable("WsPumpingUnitInspections", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Ignore(x => x.Grades);
            b.Property(x => x.InspectedBy).HasMaxLength(PumpingUnitConsts.MaxNameLength);
            b.Property(x => x.Company).HasMaxLength(PumpingUnitConsts.MaxNameLength);
            b.Property(x => x.GradesText).IsRequired().HasMaxLength(PumpingUnitConsts.PartCount);
            b.Property(x => x.Comments).HasMaxLength(PumpingUnitConsts.MaxCommentsLength);
            b.Property(x => x.StrokesPerMinute).HasPrecision(5, 2);
            b.Property(x => x.StrokeLength).HasPrecision(9, 2);
            b.Property(x => x.RunTimePercent).HasPrecision(5, 2);
            b.HasIndex(x => new { x.TenantId, x.UnitId, x.Date }).IsUnique();
            b.HasIndex(x => x.WellId);
            b.HasOne<PumpingUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<DispositionCode>(b =>
        {
            b.ToTable("WsDispositionCodes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(RegulatoryConsts.MaxCodeLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(RegulatoryConsts.MaxCodeNameLength);
            b.HasIndex(x => new { x.TenantId, x.Product, x.Code }).IsUnique();
        });

        builder.Entity<CompletionStatus>(b =>
        {
            b.ToTable("WsCompletionStatuses", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(ListConsts.MaxCodeLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            // Statuses that were there before the column are open to status-only users, as new ones are.
            b.Property(x => x.StatusOnlyMaySet).HasDefaultValue(true);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<CompletionClass>(b =>
        {
            b.ToTable("WsCompletionClasses", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(ListConsts.MaxCodeLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<LiftType>(b =>
        {
            b.ToTable("WsLiftTypes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(ListConsts.MaxCodeLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

builder.Entity<StringType>(b =>
        {
            b.ToTable("WsStringTypes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Code).IsRequired().HasMaxLength(ListConsts.MaxCodeLength);
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        builder.Entity<ComponentType>(b =>
        {
            b.ToTable("WsComponentTypes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Kind, x.Name }).IsUnique();
        });

        builder.Entity<PlugType>(b =>
        {
            b.ToTable("WsPlugTypes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        });

        builder.Entity<CementTopMethod>(b =>
        {
            b.ToTable("WsCementTopMethods", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(ListConsts.MaxNameLength);
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        });

        builder.Entity<Operator>(b =>
        {
            b.ToTable("WsOperators", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(OperatorConsts.MaxNameLength);
            b.Property(x => x.LeaseIdLabel).HasMaxLength(OperatorConsts.MaxLabelLength);
            b.Property(x => x.WellIdLabel).HasMaxLength(OperatorConsts.MaxLabelLength);
            b.Property(x => x.AuxId1Label).HasMaxLength(OperatorConsts.MaxLabelLength);
            b.Property(x => x.AuxId2Label).HasMaxLength(OperatorConsts.MaxLabelLength);
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<Lease>(b =>
        {
            b.ToTable("WsLeases", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(OperatorConsts.MaxNameLength);
            b.Property(x => x.OfficialName).HasMaxLength(OperatorConsts.MaxOfficialNameLength);
            b.Property(x => x.RegulatoryId).HasMaxLength(OperatorConsts.MaxRegulatoryIdLength);
            b.Property(x => x.RegulatoryDistrict).HasMaxLength(RegulatoryConsts.MaxDistrictLength);
            b.Property(x => x.CompanyLeaseId).HasMaxLength(OperatorConsts.MaxCompanyIdLength);
            b.Property(x => x.Comments).HasMaxLength(OperatorConsts.MaxCommentsLength);
            b.HasOne<Operator>().WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OperatorId, x.Name }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<Battery>(b =>
        {
            b.ToTable("WsBatteries", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(OperatorConsts.MaxNameLength);
            b.HasOne<Operator>().WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Latitude).HasPrecision(9, 6);
            b.Property(x => x.Longitude).HasPrecision(9, 6);
            b.Property(x => x.ComminglePermit).HasMaxLength(RegulatoryConsts.MaxPermitLength);
            b.Property(x => x.Comments).HasMaxLength(OperatorConsts.MaxCommentsLength);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<Well>(b =>
        {
            b.ToTable("WsWells", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.WellNumber).IsRequired().HasMaxLength(WellConsts.MaxWellNumberLength);
            b.Property(x => x.OfficialWellNumber).HasMaxLength(WellConsts.MaxOfficialWellNumberLength);
            b.Property(x => x.ApiNumber).HasMaxLength(WellConsts.MaxApiNumberLength);
            b.Property(x => x.ApiWellPart).HasMaxLength(WellConsts.ApiWellPartLength);
            b.Property(x => x.State).HasMaxLength(2);
            b.Property(x => x.County).HasMaxLength(WellConsts.MaxCountyLength);
            b.Property(x => x.CompanyWellId).HasMaxLength(WellConsts.MaxIdLength);
            b.Property(x => x.RegulatoryId).HasMaxLength(WellConsts.MaxRegulatoryIdLength);
            b.Property(x => x.AuxId1).HasMaxLength(WellConsts.MaxIdLength);
            b.Property(x => x.AuxId2).HasMaxLength(WellConsts.MaxIdLength);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Lease>().WithMany().HasForeignKey(x => x.LeaseId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.WellGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Wellbores).WithOne().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Wellbores).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => new { x.LeaseId, x.WellNumber }).IsUnique().HasFilter(NotDeleted);
            b.HasIndex(x => new { x.TenantId, x.ApiWellPart }).IsUnique()
                .HasFilter(NotDeleted + " AND [ApiWellPart] IS NOT NULL");
        });

        builder.Entity<Wellbore>(b =>
        {
            b.ToTable("WsWellbores", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).HasMaxLength(WellConsts.MaxNameLength);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.ParentWellboreId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Latitude).HasPrecision(9, 6);
            b.Property(x => x.Longitude).HasPrecision(9, 6);
            b.Property(x => x.Section).HasMaxLength(WellConsts.MaxLegalLength);
            b.Property(x => x.Block).HasMaxLength(WellConsts.MaxLegalLength);
            b.Property(x => x.Survey).HasMaxLength(WellConsts.MaxLegalLength);
            b.Property(x => x.FootageCalls).HasMaxLength(WellConsts.MaxLegalLength);
            b.Property(x => x.GeneralLocation).HasMaxLength(WellConsts.MaxLocationLength);
            b.Property(x => x.DrivingDirections).HasMaxLength(WellConsts.MaxDirectionsLength);
            b.Property(x => x.GroundElevation).HasPrecision(9, 2);
            b.Property(x => x.KellyBushingHeight).HasPrecision(9, 2);
            b.Property(x => x.TotalDepth).HasPrecision(9, 2);
            b.Property(x => x.PlugBackDepth).HasPrecision(9, 2);
            b.Property(x => x.KickOffPoint).HasPrecision(9, 2);
            b.Property(x => x.ProposedDepth).HasPrecision(9, 2);
            b.Property(x => x.EndOfCurve).HasPrecision(9, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasIndex(x => new { x.WellId, x.Number }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<Completion>(b =>
        {
            b.ToTable("WsCompletions", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).HasMaxLength(WellConsts.MaxNameLength);
            b.Property(x => x.RegulatoryId).HasMaxLength(WellConsts.MaxRegulatoryIdLength);
            b.Property(x => x.RegulatoryLeaseName).HasMaxLength(WellConsts.MaxNameLength);
            b.Property(x => x.RegulatoryWellNumber).HasMaxLength(WellConsts.MaxOfficialWellNumberLength);
            b.Property(x => x.OilGravity).HasPrecision(5, 2);
            b.Property(x => x.WaterSpecificGravity).HasPrecision(6, 4);
            b.Property(x => x.GasSpecificGravity).HasPrecision(6, 4);
            b.Property(x => x.AuxId1).HasMaxLength(WellConsts.MaxIdLength);
            b.Property(x => x.AuxId2).HasMaxLength(WellConsts.MaxIdLength);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.Ignore(x => x.Current);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.FieldId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Assignments).WithOne().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Assignments).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasMany(x => x.Interests).WithOne().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Interests).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => new { x.WellboreId, x.Number }).IsUnique().HasFilter(NotDeleted);
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<CompletionInterest>(b =>
        {
            b.ToTable("WsCompletionInterests", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Working).HasPrecision(9, 8);
            b.Property(x => x.NetOil).HasPrecision(9, 8);
            b.Property(x => x.NetGas).HasPrecision(9, 8);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasIndex(x => new { x.CompletionId, x.EffectiveDate }).IsUnique();
        });

        builder.Entity<CompletionAssignment>(b =>
        {
            b.ToTable("WsCompletionAssignments", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<CompletionStatus>().WithMany().HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompletionClass>().WithMany().HasForeignKey(x => x.ClassId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<LiftType>().WithMany().HasForeignKey(x => x.LiftTypeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.AreaOfficeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.SuperintendentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.ForemanId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.EngineerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
            // The latest entry per completion is the current state; this index finds it.
            b.HasIndex(x => new { x.CompletionId, x.EffectiveDate }).IsUnique().IsDescending(false, true);
        });

        builder.Entity<TubularString>(b =>
        {
            b.ToTable("WsStrings", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TopDepth).HasPrecision(9, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.Ignore(x => x.BottomDepth);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<StringType>().WithMany().HasForeignKey(x => x.StringTypeId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Components).WithOne().HasForeignKey(x => x.StringId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Components).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => x.WellId);
            b.HasIndex(x => new { x.WellboreId, x.CompletionId, x.StringTypeId, x.RunDate });
        });

        builder.Entity<StringComponent>(b =>
        {
            b.ToTable("WsStringComponents", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Length).HasPrecision(9, 2);
            b.Property(x => x.OutsideDiameter).HasPrecision(7, 3);
            b.Property(x => x.InsideDiameter).HasPrecision(7, 3);
            b.Property(x => x.Weight).HasPrecision(7, 2);
            b.Property(x => x.Grade).HasMaxLength(32);
            b.Property(x => x.Connection).HasMaxLength(32);
            b.Property(x => x.Coating).HasMaxLength(32);
            b.Property(x => x.Manufacturer).HasMaxLength(64);
            b.Property(x => x.Model).HasMaxLength(64);
            b.Property(x => x.SerialNumber).HasMaxLength(64);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<ComponentType>().WithMany().HasForeignKey(x => x.ComponentTypeId).OnDelete(DeleteBehavior.Restrict);
            // Not unique: reordering renumbers several rows in one save.
            b.HasIndex(x => new { x.StringId, x.Sequence });
        });

        builder.Entity<HoleSection>(b =>
        {
            b.ToTable("WsHoleSections", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Top).HasPrecision(9, 2);
            b.Property(x => x.Bottom).HasPrecision(9, 2);
            b.Property(x => x.Diameter).HasPrecision(7, 3);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<CementJob>(b =>
        {
            b.ToTable("WsCementJobs", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Top).HasPrecision(9, 2);
            b.Property(x => x.Bottom).HasPrecision(9, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<TubularString>().WithMany().HasForeignKey(x => x.StringId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CementTopMethod>().WithMany().HasForeignKey(x => x.TopMethodId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Stages).WithOne().HasForeignKey(x => x.CementJobId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Stages).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<CementStage>(b =>
        {
            b.ToTable("WsCementStages", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.CementClass).HasMaxLength(16);
            b.Property(x => x.SlurryWeight).HasPrecision(5, 2);
            b.Property(x => x.Yield).HasPrecision(5, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
        });

        builder.Entity<Perforation>(b =>
        {
            b.ToTable("WsPerforations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Top).HasPrecision(9, 2);
            b.Property(x => x.Bottom).HasPrecision(9, 2);
            b.Property(x => x.HoleDiameter).HasPrecision(7, 3);
            b.Property(x => x.GunType).HasMaxLength(32);
            b.Property(x => x.Name).HasMaxLength(WellConsts.MaxNameLength);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<Plug>(b =>
        {
            b.ToTable("WsPlugs", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Top).HasPrecision(9, 2);
            b.Property(x => x.Bottom).HasPrecision(9, 2);
            b.Property(x => x.Diameter).HasPrecision(7, 3);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PlugType>().WithMany().HasForeignKey(x => x.PlugTypeId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<FormationTop>(b =>
        {
            b.ToTable("WsFormationTops", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Top).HasPrecision(9, 2);
            b.Property(x => x.Bottom).HasPrecision(9, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.FormationId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.WellboreId, x.FormationId }).IsUnique();
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<FluidLevel>(b =>
        {
            b.ToTable("WsFluidLevels", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Depth).HasPrecision(9, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompletionId, x.Date, x.Kind }).IsUnique();
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Production.ProductionTarget>(b =>
        {
            b.ToTable("WsProductionTargets", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Oil).HasPrecision(8, 2);
            b.Property(x => x.Water).HasPrecision(8, 2);
            b.Property(x => x.Gas).HasPrecision(8, 2);
            b.Property(x => x.Comment).HasMaxLength(WellConsts.MaxCommentsLength);
            b.Ignore(x => x.Figures);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            // A completion has one target starting on a day.
            b.HasIndex(x => new { x.CompletionId, x.From }).IsUnique();
            b.HasIndex(x => x.WellId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Partners.Partner>(b =>
        {
            b.ToTable("WsPartners", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxNameLength);
            b.Property(x => x.Contact).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxContactLength);
            b.Property(x => x.Phone).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxPhoneLength);
            b.Property(x => x.Email).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxEmailLength);
            b.Property(x => x.Address).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxAddressLength);
            b.Property(x => x.Notes).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxNotesLength);
            b.HasIndex(x => new { x.TenantId, x.Name });
        });

        builder.Entity<WellheadDynamics.WellStrap.Partners.WellPartner>(b =>
        {
            b.ToTable("WsWellPartners", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.WorkingInterest).HasPrecision(9, 8);
            b.Property(x => x.Comment).HasMaxLength(WellheadDynamics.WellStrap.Partners.PartnerConsts.MaxCommentLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WellheadDynamics.WellStrap.Partners.Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
            // A partner is in a well once.
            b.HasIndex(x => new { x.WellId, x.PartnerId }).IsUnique();
            b.HasIndex(x => x.PartnerId);
        });

        builder.Entity<WellheadDynamics.WellStrap.JobCosts.ExpenseItem>(b =>
        {
            b.ToTable("WsExpenseItems", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxNameLength);
            b.Property(x => x.Code).HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxCodeLength);
            b.HasIndex(x => new { x.TenantId, x.Name });
        });

        builder.Entity<WellheadDynamics.WellStrap.JobCosts.ServiceCompany>(b =>
        {
            b.ToTable("WsServiceCompanies", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxNameLength);
            b.Property(x => x.ShortName).HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxShortLength);
            b.Property(x => x.VendorNumber).HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxShortLength);
            b.Property(x => x.Phone).HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxShortLength);
            b.HasIndex(x => new { x.TenantId, x.Name });
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.DrillingOperation>(b =>
        {
            b.ToTable("WsDrillingOperations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxOperationNameLength);
            b.Property(x => x.Code).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxOperationCodeLength);
            b.HasIndex(x => new { x.TenantId, x.Name });
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.DrillingJob>(b =>
        {
            b.ToTable("WsDrillingJobs", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Rig).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxRigLength);
            b.Property(x => x.Supervisor).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxSupervisorLength);
            b.Property(x => x.ProposedDepth).HasPrecision(7, 1);
            b.HasIndex(x => x.WellEventId).IsUnique();
            b.HasIndex(x => x.WellboreId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Importing.WellImport>(b =>
        {
            b.ToTable("WsWellImports", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.FileName).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Importing.WellImportConsts.MaxFileNameLength);
            b.HasIndex(x => new { x.TenantId, x.AtUtc });
        });

        builder.Entity<WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailing>(b =>
        {
            b.ToTable("WsScheduledMails", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.ReportKey).HasMaxLength(WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailConsts.MaxReportKeyLength);
            b.Property(x => x.Option).HasMaxLength(WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailConsts.MaxOptionLength);
            b.HasIndex(x => new { x.TenantId, x.UserId });
        });

        builder.Entity<WellheadDynamics.WellStrap.ScheduledMail.MailSend>(b =>
        {
            b.ToTable("WsMailSends", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.What).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailConsts.MaxWhatLength);
            b.Property(x => x.Note).HasMaxLength(WellheadDynamics.WellStrap.ScheduledMail.ScheduledMailConsts.MaxNoteLength);
            b.HasIndex(x => new { x.ScheduledMailId, x.AtUtc });
            b.HasIndex(x => new { x.TenantId, x.AtUtc });
        });

        builder.Entity<WellheadDynamics.WellStrap.Messaging.Conversation>(b =>
        {
            b.ToTable("WsConversations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            // One conversation for a pair of people, whichever of them begins it.
            b.HasIndex(x => new { x.TenantId, x.LowUserId, x.HighUserId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.HighUserId });
        });

        builder.Entity<WellheadDynamics.WellStrap.Messaging.Message>(b =>
        {
            b.ToTable("WsMessages", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Text).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxTextLength);
            b.HasIndex(x => new { x.ConversationId, x.SentUtc });
            b.HasIndex(x => new { x.SenderId, x.SentUtc });
        });

        // Kept with the host and belonging to no tenant: these three have no tenant filter, and the
        // code that touches them always works with the host as the current tenant.
        builder.Entity<WellheadDynamics.WellStrap.Messaging.SupportConversation>(b =>
        {
            b.ToTable("WsSupportConversations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.PersonName).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxNameLength);
            b.Property(x => x.OrganizationName).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxNameLength);
            b.Property(x => x.RolesText).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxNameLength);
            b.Property(x => x.Address).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxNameLength);
            b.HasIndex(x => new { x.CustomerTenantId, x.CustomerUserId }).IsUnique();
            b.HasIndex(x => x.WaitingSinceUtc);
        });

        builder.Entity<WellheadDynamics.WellStrap.Messaging.SupportMessage>(b =>
        {
            b.ToTable("WsSupportMessages", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Text).IsRequired().HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxTextLength);
            b.Property(x => x.SenderFirstName).HasMaxLength(WellheadDynamics.WellStrap.Messaging.MessagingConsts.MaxNameLength);
            b.HasIndex(x => new { x.ConversationId, x.SentUtc });
            b.HasIndex(x => new { x.SenderId, x.SentUtc });
        });

        builder.Entity<WellheadDynamics.WellStrap.Messaging.SupportRead>(b =>
        {
            b.ToTable("WsSupportReads", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.HasIndex(x => new { x.ConversationId, x.HostUserId }).IsUnique();
            b.HasIndex(x => x.HostUserId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.DrillingDay>(b =>
        {
            b.ToTable("WsDrillingDays", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Depth).HasPrecision(7, 1);
            b.Property(x => x.TrueVerticalDepth).HasPrecision(7, 1);
            b.Property(x => x.PresentOperations).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxPresentOperationsLength);
            b.Property(x => x.MudType).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxMudTypeLength);
            b.Property(x => x.MudWeight).HasPrecision(5, 2);
            b.Property(x => x.Viscosity).HasPrecision(5, 0);
            b.Property(x => x.PlasticViscosity).HasPrecision(5, 0);
            b.Property(x => x.YieldPoint).HasPrecision(5, 0);
            b.Property(x => x.WaterLoss).HasPrecision(5, 1);
            b.Property(x => x.Chlorides).HasPrecision(7, 0);
            b.Property(x => x.Solids).HasPrecision(5, 1);
            b.Property(x => x.Comments).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxCommentsLength);
            b.HasIndex(x => x.WellEventDayId).IsUnique();
            b.HasIndex(x => x.WellEventId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.DrillingTimeLine>(b =>
        {
            b.ToTable("WsDrillingTimeLines", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Description).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxDescriptionLength);
            b.Property(x => x.Depth).HasPrecision(7, 1);
            b.HasOne<WellheadDynamics.WellStrap.Drilling.DrillingOperation>().WithMany().HasForeignKey(x => x.DrillingOperationId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellEventDayId);
            b.HasIndex(x => x.WellEventId);
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.DrillBit>(b =>
        {
            b.ToTable("WsDrillBits", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Size).HasPrecision(6, 3);
            b.Property(x => x.Make).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxBitTextLength);
            b.Property(x => x.Type).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxBitTextLength);
            b.Property(x => x.SerialNumber).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxBitTextLength);
            b.Property(x => x.DepthIn).HasPrecision(7, 1);
            b.Property(x => x.DepthOut).HasPrecision(7, 1);
            b.Property(x => x.Comments).HasMaxLength(WellheadDynamics.WellStrap.Drilling.DrillingConsts.MaxBitCommentsLength);
            b.HasIndex(x => new { x.WellEventId, x.Number }).IsUnique();
        });

        builder.Entity<WellheadDynamics.WellStrap.Drilling.BitRun>(b =>
        {
            b.ToTable("WsBitRuns", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Hours).HasPrecision(4, 1);
            b.Property(x => x.Feet).HasPrecision(7, 1);
            b.Property(x => x.WeightOnBit).HasPrecision(5, 1);
            b.HasIndex(x => new { x.DrillBitId, x.WellEventDayId }).IsUnique();
            b.HasIndex(x => x.WellEventId);
        });

        builder.Entity<WellEvent>(b =>
        {
            b.ToTable("WsWellEvents", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Summary).IsRequired().HasMaxLength(WellEventConsts.MaxSummaryLength);
            b.Property(x => x.Contractor).HasMaxLength(WellEventConsts.MaxContractorLength);
            // Typed before the two became picks. The columns keep their names until a later stage drops them.
            b.Property(x => x.WhatFailedText).HasColumnName("WhatFailed").HasMaxLength(WellEventConsts.MaxFailureLength);
            b.Property(x => x.FailureCauseText).HasColumnName("FailureCause").HasMaxLength(WellEventConsts.MaxFailureLength);
            b.HasIndex(x => x.WhatFailedId);
            b.HasIndex(x => x.FailureCauseId);
            b.Property(x => x.FailureDepth).HasPrecision(9, 2);
            b.Property(x => x.AfeNumber).HasMaxLength(WellheadDynamics.WellStrap.JobCosts.JobCostConsts.MaxAfeNumberLength);
            b.Property(x => x.AfeAmount).HasPrecision(12, 2);
            b.HasIndex(x => new { x.TenantId, x.AfeNumber });
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.Ignore(x => x.IsDown);
            b.Ignore(x => x.IsOpen);
            b.Ignore(x => x.IsFieldOnly);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.ReasonId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Days).WithOne().HasForeignKey(x => x.WellEventId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Days).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => new { x.WellId, x.Date });
            // Finding who is down now, and the downtime that touches a range of days.
            b.HasIndex(x => new { x.TenantId, x.DownFrom, x.BackOn });
        });

        builder.Entity<WellheadDynamics.WellStrap.JobCosts.EventCost>(b =>
        {
            b.ToTable("WsEventCosts", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Amount).HasPrecision(12, 2);
            b.Property(x => x.Comment).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WellEvent>().WithMany().HasForeignKey(x => x.WellEventId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WellEventDay>().WithMany().HasForeignKey(x => x.WellEventDayId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WellheadDynamics.WellStrap.JobCosts.ExpenseItem>().WithMany().HasForeignKey(x => x.ExpenseItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WellheadDynamics.WellStrap.JobCosts.ServiceCompany>().WithMany().HasForeignKey(x => x.ServiceCompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellEventId);
            b.HasIndex(x => x.WellEventDayId);
        });

        builder.Entity<WellEventDay>(b =>
        {
            b.ToTable("WsWellEventDays", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Hours).HasPrecision(4, 2);
            b.Property(x => x.Narrative).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasIndex(x => new { x.WellEventId, x.WorkDate }).IsUnique();
        });

        builder.Entity<Tank>(b =>
        {
            b.ToTable("WsTanks", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(GaugingConsts.MaxNameLength);
            b.Property(x => x.NominalCapacity).HasPrecision(12, 2);
            b.Property(x => x.BarrelsPerInch).HasPrecision(9, 4);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BatteryId, x.Name }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<StrapTable>(b =>
        {
            b.ToTable("WsStrapTables", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Rows).WithOne().HasForeignKey(x => x.StrapTableId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Rows).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.HasIndex(x => new { x.TankId, x.EffectiveDate }).IsUnique();
        });

        builder.Entity<StrapTableRow>(b =>
        {
            b.ToTable("WsStrapTableRows", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Height).HasPrecision(7, 2);
            b.Property(x => x.Barrels).HasPrecision(12, 2);
            b.Property(x => x.BarrelsPerInch).HasPrecision(9, 4);
        });

        builder.Entity<Meter>(b =>
        {
            b.ToTable("WsMeters", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Name).IsRequired().HasMaxLength(GaugingConsts.MaxNameLength);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.MeterTypeId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BatteryId, x.Name }).IsUnique().HasFilter(NotDeleted);
        });

        builder.Entity<TankGauge>(b =>
        {
            b.ToTable("WsTankGauges", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Height).HasPrecision(7, 2);
            b.Property(x => x.WaterInOil).HasPrecision(12, 2);
            b.Property(x => x.SealOff).HasMaxLength(GaugingConsts.MaxSealLength);
            b.Property(x => x.SealOn).HasMaxLength(GaugingConsts.MaxSealLength);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TankId, x.Date }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<MeterReading>(b =>
        {
            b.ToTable("WsMeterReadings", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Reading).HasPrecision(16, 2);
            b.Property(x => x.Adjustment).HasPrecision(16, 2);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.MeterId, x.Date }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<RunTicket>(b =>
        {
            b.ToTable("WsRunTickets", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TicketNumber).IsRequired().HasMaxLength(GaugingConsts.MaxTicketNumberLength);
            b.Property(x => x.OpeningHeight).HasPrecision(7, 2);
            b.Property(x => x.ClosingHeight).HasPrecision(7, 2);
            b.Property(x => x.Barrels).HasPrecision(12, 2);
            b.Property(x => x.BsAndW).HasPrecision(5, 2);
            b.Property(x => x.Gravity).HasPrecision(5, 2);
            b.Property(x => x.Temperature).HasPrecision(5, 1);
            b.Property(x => x.SealOff).HasMaxLength(GaugingConsts.MaxSealLength);
            b.Property(x => x.SealOn).HasMaxLength(GaugingConsts.MaxSealLength);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.DispositionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ListItem>().WithMany().HasForeignKey(x => x.PurchaserTransporterId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TankId, x.Date, x.TicketNumber }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<DirectEntry>(b =>
        {
            b.ToTable("WsDirectEntries", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Oil).HasPrecision(12, 2);
            b.Property(x => x.Water).HasPrecision(12, 2);
            b.Property(x => x.Gas).HasPrecision(12, 2);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BatteryId, x.Date }).IsUnique();
        });

        builder.Entity<TankDailyVolume>(b =>
        {
            b.ToTable("WsTankDailyVolumes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Volume).HasPrecision(12, 2);
            b.Property(x => x.WaterInOil).HasPrecision(12, 2);
            b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TankId, x.Date }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<MeterDailyVolume>(b =>
        {
            b.ToTable("WsMeterDailyVolumes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Volume).HasPrecision(16, 2);
            b.HasOne<Meter>().WithMany().HasForeignKey(x => x.MeterId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.MeterId, x.Date }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<BatteryDailyProduction>(b =>
        {
            b.ToTable("WsBatteryDailyProduction", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Oil).HasPrecision(12, 2);
            b.Property(x => x.OilStock).HasPrecision(12, 2);
            b.Property(x => x.OilPreviousStock).HasPrecision(12, 2);
            b.Property(x => x.OilMeters).HasPrecision(12, 2);
            b.Property(x => x.OilTickets).HasPrecision(12, 2);
            b.Property(x => x.OilDirect).HasPrecision(12, 2);
            b.Property(x => x.Water).HasPrecision(12, 2);
            b.Property(x => x.WaterStock).HasPrecision(12, 2);
            b.Property(x => x.WaterPreviousStock).HasPrecision(12, 2);
            b.Property(x => x.WaterMeters).HasPrecision(12, 2);
            b.Property(x => x.WaterTickets).HasPrecision(12, 2);
            b.Property(x => x.WaterDirect).HasPrecision(12, 2);
            b.Property(x => x.Gas).HasPrecision(16, 2);
            b.Property(x => x.GasMeters).HasPrecision(16, 2);
            b.Property(x => x.GasDirect).HasPrecision(12, 2);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BatteryId, x.Date }).IsUnique();
        });

        builder.Entity<WellTest>(b =>
        {
            b.ToTable("WsWellTests", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.TestHours).HasPrecision(6, 2);
            b.Property(x => x.OilVolume).HasPrecision(12, 2);
            b.Property(x => x.WaterVolume).HasPrecision(12, 2);
            b.Property(x => x.GasVolume).HasPrecision(12, 2);
            b.Property(x => x.GasInjected).HasPrecision(12, 2);
            b.Property(x => x.OilRate).HasPrecision(14, 2);
            b.Property(x => x.WaterRate).HasPrecision(14, 2);
            b.Property(x => x.GasRate).HasPrecision(14, 2);
            b.Property(x => x.Choke).HasMaxLength(GaugingConsts.MaxChokeLength);
            b.Property(x => x.StrokesPerMinute).HasPrecision(5, 2);
            b.Property(x => x.StrokeLength).HasPrecision(6, 2);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompletionId, x.Date }).IsUnique();
        });

        builder.Entity<InjectionReading>(b =>
        {
            b.ToTable("WsInjectionReadings", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Reading).HasPrecision(16, 2);
            b.Property(x => x.Adjustment).HasPrecision(16, 2);
            b.Property(x => x.Comments).HasMaxLength(GaugingConsts.MaxCommentsLength);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompletionId, x.Product, x.Date }).IsUnique();
            b.HasIndex(x => x.Date);
        });

        builder.Entity<InjectionDailyVolume>(b =>
        {
            b.ToTable("WsInjectionDailyVolumes", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Volume).HasPrecision(16, 2);
            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompletionId, x.Product, x.Date }).IsUnique();
            b.HasIndex(x => x.Date);
        });

        builder.Entity<WellDailyAllocation>(b =>
        {
            b.ToTable("WsWellDailyAllocations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.HoursDown).HasPrecision(4, 2);
            foreach (var volume in new[] { nameof(WellDailyAllocation.Oil), nameof(WellDailyAllocation.Water), nameof(WellDailyAllocation.Gas) })
            {
                b.Property<decimal?>(volume).HasPrecision(16, 2);
                b.Property<decimal?>(volume + "Share").HasPrecision(12, 10);
                b.Property<decimal?>("Test" + volume + "Rate").HasPrecision(16, 2);
            }

            b.HasOne<Completion>().WithMany().HasForeignKey(x => x.CompletionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CompletionId, x.Date }).IsUnique();
            b.HasIndex(x => new { x.BatteryId, x.Date });
        });

        builder.Entity<BatteryAllocationDay>(b =>
        {
            b.ToTable("WsBatteryAllocationDays", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Oil).HasPrecision(16, 2);
            b.Property(x => x.Water).HasPrecision(16, 2);
            b.Property(x => x.Gas).HasPrecision(16, 2);
            b.Property(x => x.OilTestTotal).HasPrecision(16, 2);
            b.Property(x => x.WaterTestTotal).HasPrecision(16, 2);
            b.Property(x => x.GasTestTotal).HasPrecision(16, 2);
            b.HasOne<Battery>().WithMany().HasForeignKey(x => x.BatteryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.BatteryId, x.Date }).IsUnique();
        });

        builder.Entity<Survey>(b =>
        {
            b.ToTable("WsSurveys", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.Company).HasMaxLength(SurveyConsts.MaxCompanyLength);
            b.Property(x => x.VerticalSectionAzimuth).HasPrecision(6, 2);
            b.Property(x => x.Comments).HasMaxLength(WellConsts.MaxCommentsLength);
            b.HasOne<Well>().WithMany().HasForeignKey(x => x.WellId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Wellbore>().WithMany().HasForeignKey(x => x.WellboreId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.WellId);
            b.HasIndex(x => x.WellboreId);
        });

        builder.Entity<SurveyStation>(b =>
        {
            b.ToTable("WsSurveyStations", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.Property(x => x.MeasuredDepth).HasPrecision(9, 2);
            b.Property(x => x.Inclination).HasPrecision(6, 2);
            b.Property(x => x.Azimuth).HasPrecision(6, 2);
            b.HasOne<Survey>().WithMany().HasForeignKey(x => x.SurveyId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.SurveyId, x.MeasuredDepth }).IsUnique();
        });

        builder.Entity<UserAccess>(b =>
        {
            b.ToTable("WsUserAccess", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.HasIndex(x => x.UserId).IsUnique();
        });

        builder.Entity<UserAccessAssignment>(b =>
        {
            b.ToTable("WsUserAccessAssignments", WellStrapConsts.DbSchema);
            b.ConfigureByConvention();
            b.HasIndex(x => new { x.UserId, x.Kind, x.TargetId }).IsUnique();
        });

        //builder.Entity<YourEntity>(b =>
        //{
        //    b.ToTable(WellStrapConsts.DbTablePrefix + "YourEntities", WellStrapConsts.DbSchema);
        //    b.ConfigureByConvention(); //auto configure for the base class props
        //    //...
        //});
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using WellheadDynamics.WellStrap.Tenants;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>
/// Says whether the central database and every dedicated tenant database is there, can be read
/// with the current encryption passphrase, and is at this version. Run after a restore. It
/// changes nothing: no schema change, no seeding, and a database that is missing stays missing.
/// </summary>
public class WellStrapDbCheckService : ITransientDependency
{
    public const string Missing = "The database does not exist or cannot be opened.";
    public const string Empty = "The database is empty: it has none of WellStrap's tables.";
    public const string Unreadable = "Its connection string could not be read with this encryption passphrase.";
    public const string Newer = "It was made by a newer version of WellStrap than this command.";
    public const string TenantsNotRead = "The tenants could not be listed from the central database, so none was checked.";
    public const string CouldNotLook = "The database could not be looked at. The reason is in the day's log file.";

    public ILogger<WellStrapDbCheckService> Logger { get; set; } = NullLogger<WellStrapDbCheckService>.Instance;

    private readonly IServiceProvider _services;
    private readonly ITenantRepository _tenants;
    private readonly ICurrentTenant _currentTenant;
    private readonly ConnectionStringProtector _protector;

    public WellStrapDbCheckService(
        IServiceProvider services,
        ITenantRepository tenants,
        ICurrentTenant currentTenant,
        ConnectionStringProtector protector)
    {
        _services = services;
        _tenants = tenants;
        _currentTenant = currentTenant;
        _protector = protector;
    }

    public static string Behind(int changes) => changes == 1
        ? "1 schema change has not been applied. Run the upgrade."
        : $"{changes} schema changes have not been applied. Run the upgrade.";

    public async Task<CheckReport> CheckAsync()
    {
        var report = new CheckReport();

        var host = await LookAsync(MigrationReport.HostDatabaseName, null);
        report.Add(host);
        if (host.Error is Missing or Empty or CouldNotLook)
        {
            // The list of tenants is in the central database.
            return report;
        }

        System.Collections.Generic.List<Tenant> tenants;
        try
        {
            tenants = await _tenants.GetListAsync(includeDetails: true);
        }
        catch (Exception ex)
        {
            // A central database at another version may not be readable by this one.
            Logger.LogError("The list of tenants could not be read: {Reason}", ConnectionStringMasker.Mask(ex.GetBaseException().Message));
            report.Note = TenantsNotRead;
            return report;
        }

        foreach (var tenant in tenants.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!tenant.ConnectionStrings.Any())
            {
                report.SharedTenants++;
                continue;
            }

            try
            {
                foreach (var stored in tenant.ConnectionStrings)
                {
                    _protector.Unprotect(stored.Value);
                }
            }
            catch (Exception)
            {
                report.Add(new MigrationResult(tenant.Name, false, Unreadable));
                continue;
            }

            report.Add(await LookAsync(tenant.Name, tenant.Id));
        }

        return report;
    }

    private async Task<MigrationResult> LookAsync(string name, Guid? tenantId)
    {
        try
        {
            SchemaState state;
            using (_currentTenant.Change(tenantId))
            await using (var scope = _services.CreateAsyncScope())
            {
                state = await scope.ServiceProvider.GetRequiredService<IWellStrapDbSchemaChecker>().CheckAsync();
            }

            var wrong = !state.Exists ? Missing
                : !state.HasTables ? Empty
                : state.Unknown > 0 ? Newer
                : state.Pending > 0 ? Behind(state.Pending)
                : null;

            return new MigrationResult(name, wrong == null, wrong);
        }
        catch (Exception ex)
        {
            // What the database server said can name a server or a login, so it goes to the log
            // file on the machine of whoever ran this, with any password masked, and not to the line.
            Logger.LogError("Checking {Database}: {Reason}", name, ConnectionStringMasker.Mask(ex.GetBaseException().Message));
            return new MigrationResult(name, false, CouldNotLook);
        }
    }
}

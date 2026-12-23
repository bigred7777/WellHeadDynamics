using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.Reports;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// Where a tenant's pages are, for a message that has no request to take the address from: the
/// site's scheme with the tenants' host, as the forgotten-password link is built.
/// </summary>
public class TenantAddress : ITransientDependency
{
    private readonly IConfiguration _configuration;
    private readonly ICurrentTenant _tenant;
    private readonly ITenantStore _tenants;

    public TenantAddress(IConfiguration configuration, ICurrentTenant tenant, ITenantStore tenants)
    {
        _tenants = tenants;
        _configuration = configuration;
        _tenant = tenant;
    }

    /// <summary>The current tenant's name, which is what its pages and its workbooks call the organization.</summary>
    public virtual async Task<string> TenantNameAsync()
    {
        if (!string.IsNullOrEmpty(_tenant.Name) || _tenant.Id == null)
        {
            return _tenant.Name ?? "WellStrap";
        }

        return (await _tenants.FindAsync(_tenant.Id.Value))?.Name ?? "WellStrap";
    }

    /// <summary>A tenant's web pages, ending in a slash.</summary>
    public virtual string Root(string tenantName) => Root(_configuration["App:SelfUrl"] ?? "", _configuration["App:TenantDomainFormat"], tenantName);

    public static string Root(string selfUrl, string? tenantDomainFormat, string? tenantName)
    {
        var root = selfUrl.Trim().TrimEnd('/');
        var format = tenantDomainFormat?.Trim();
        if (!string.IsNullOrEmpty(tenantName) && !string.IsNullOrEmpty(format) && format.Contains("{0}"))
        {
            var scheme = root.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "http" : "https";
            root = $"{scheme}://{format.Replace("{0}", tenantName)}";
        }

        return $"{root}/app/";
    }

    public static string MyMail(string root) => $"{root}my-mail";

    /// <summary>The report's page, already run with these choices and dates, as the page writes its own address.</summary>
    public static string Report(string root, RunReportDto choices, ReportDates dates, DateOnly from, DateOnly to)
    {
        var parts = new List<string>();
        void Add(string name, object? value)
        {
            if (value != null)
            {
                parts.Add($"{name}={Uri.EscapeDataString(value is Guid id ? id.ToString("D") : value.ToString()!)}");
            }
        }

        if (dates is ReportDates.Range or ReportDates.MonthRange)
        {
            Add("from", from.ToString("yyyy-MM-dd"));
        }

        if (dates != ReportDates.None)
        {
            // The page keeps a month as its first day.
            Add("to", (dates == ReportDates.MonthRange ? new DateOnly(to.Year, to.Month, 1) : to).ToString("yyyy-MM-dd"));
        }

        Add("operatorId", choices.OperatorId);
        Add("leaseId", choices.LeaseId);
        Add("batteryId", choices.BatteryId);
        Add("routeId", choices.RouteId);
        Add("foremanId", choices.ForemanId);
        Add("superintendentId", choices.SuperintendentId);
        Add("wellId", choices.WellId);
        Add("recordId", choices.RecordId);
        Add("option", string.IsNullOrWhiteSpace(choices.Option) ? null : choices.Option);
        parts.Add("run=1");
        return $"{root}reports/{Uri.EscapeDataString(choices.Key)}?{string.Join("&", parts)}";
    }
}

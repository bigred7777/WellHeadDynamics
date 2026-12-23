using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Importing;

[Authorize(WellStrapPermissions.Setup)]
public class WellImportAppService : WellStrapAppService, IWellImportAppService
{
    private readonly ImportWorldLoader _world;
    private readonly WellImportLoader _loader;
    private readonly IRepository<WellImport, Guid> _imports;
    private readonly IIdentityUserRepository _users;
    private readonly IPermissionChecker _permissions;

    public WellImportAppService(ImportWorldLoader world, WellImportLoader loader, IRepository<WellImport, Guid> imports, IIdentityUserRepository users, IPermissionChecker permissions)
    {
        _world = world;
        _loader = loader;
        _imports = imports;
        _users = users;
        _permissions = permissions;
    }

    /// <summary>A tenant, someone who may add wells, and an account that sees the whole organization.</summary>
    private async Task CheckMayAsync()
    {
        if (CurrentTenant.Id == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.TenantOnly);
        }

        if (!await _permissions.IsGrantedAsync(WellStrapPermissions.Wells.Edit))
        {
            throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGrantedWithPolicyName).WithData("PolicyName", WellStrapPermissions.Wells.Edit);
        }

        // Someone who sees only part of it cannot be shown what is "already here", nor add outside what they see.
        if (await Scope.VisibleWellIdsAsync() != null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NotYours);
        }
    }

    public virtual async Task<WellImportPageDto> GetAsync()
    {
        await CheckMayAsync();
        var now = await TenantClock.NowAsync();
        var loads = (await _imports.GetListAsync()).OrderByDescending(x => x.AtUtc).ThenByDescending(x => x.CreationTime).ToList();
        var users = (await _users.GetListByIdsAsync(loads.Where(x => x.CreatorId != null).Select(x => x.CreatorId!.Value).Distinct())).ToDictionary(x => x.Id, x => x.UserName);
        return new WellImportPageDto
        {
            MaxRows = WellImportConsts.MaxRows, MaxBytes = WellImportConsts.MaxBytes,
            Loaded = loads.Select(x => ToDto(x, now, x.CreatorId != null && users.TryGetValue(x.CreatorId.Value, out var name) ? name : null)).ToList()
        };
    }

    public virtual async Task<IRemoteStreamContent> GetTemplateAsync()
    {
        await CheckMayAsync();
        var bytes = WellImportTemplate.Build(await _world.LoadAsync());
        return new RemoteStreamContent(new MemoryStream(bytes), WellImportTemplate.FileName, WellImportTemplate.ContentType);
    }

    public virtual async Task<WellImportCheckDto> CheckAsync(IRemoteStreamContent file)
    {
        await CheckMayAsync();
        return (await CheckedAsync(file)).Check;
    }

    public virtual async Task<WellImportResultDto> LoadAsync(IRemoteStreamContent file)
    {
        await CheckMayAsync();
        // Checked afresh: what the person saw a minute ago may no longer be so.
        var outcome = await CheckedAsync(file);
        if (outcome.Check.Wrong > 0 || outcome.Ready.Count == 0)
        {
            return new WellImportResultDto { Loaded = false, Check = outcome.Check };
        }

        var record = await _loader.LoadAsync(outcome.Ready, file.FileName ?? "", outcome.Check.AlreadyHere);
        return new WellImportResultDto { Loaded = true, Check = outcome.Check, Record = ToDto(record, await TenantClock.NowAsync(), CurrentUser.UserName) };
    }

    private async Task<WellImportOutcome> CheckedAsync(IRemoteStreamContent file)
    {
        if (file?.FileName == null || !file.FileName.Trim().EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NotAWorkbook);
        }

        using var bytes = await TakeAsync(file);
        var sheet = SheetReader.Read(bytes, WellImportConsts.SheetName, WellImportConsts.MaxRows);
        return WellImportChecker.Check(sheet, await _world.LoadAsync(), (await TenantClock.NowAsync()).Today);
    }

    /// <summary>The file in memory, and no more of it than the most a file may be.</summary>
    private static async Task<MemoryStream> TakeAsync(IRemoteStreamContent file)
    {
        if (file.ContentLength > WellImportConsts.MaxBytes)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.TooBig);
        }

        var kept = new MemoryStream();
        var buffer = new byte[81920];
        await using var stream = file.GetStream();
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (kept.Length + read > WellImportConsts.MaxBytes)
            {
                // What it says of its own length is not taken on trust.
                throw new BusinessException(WellStrapDomainErrorCodes.WellImport.TooBig);
            }

            kept.Write(buffer, 0, read);
        }

        kept.Position = 0;
        return kept;
    }

    private static WellImportRecordDto ToDto(WellImport load, TenantNow now, string? who)
    {
        static string Some(int n, string one, string many) => $"{n.ToString("N0", CultureInfo.InvariantCulture)} {(n == 1 ? one : many)}";
        var parts = new List<(int Count, string One, string Many)>
        {
            (load.Wells, "well", "wells"), (load.Operators, "operator", "operators"), (load.Leases, "lease", "leases"), (load.Batteries, "battery", "batteries"),
            (load.Fields, "field", "fields"), (load.Routes, "route", "routes"), (load.Foremen, "foreman", "foremen")
        };
        var added = parts.Where(x => x.Count > 0).Select(x => Some(x.Count, x.One, x.Many)).ToList();
        return new WellImportRecordDto
        {
            Id = load.Id, AtText = ZoneRules.ToWall(now.Zone, load.AtUtc).ToString("MMM d, yyyy · h:mm tt", CultureInfo.InvariantCulture),
            Who = who ?? "(someone since removed)", FileName = load.FileName, AddedText = added.Count == 0 ? "Nothing" : string.Join(" · ", added),
            Wells = load.Wells, AlreadyHere = load.AlreadyHere
        };
    }
}

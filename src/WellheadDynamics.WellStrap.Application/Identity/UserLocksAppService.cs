using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace WellheadDynamics.WellStrap.Identity;

[Authorize(IdentityPermissions.Users.Default)]
public class UserLocksAppService : WellStrapAppService, IUserLocksAppService
{
    private readonly IRepository<IdentityUser, Guid> _users;
    private readonly AccountLocks _locks;

    public UserLocksAppService(IRepository<IdentityUser, Guid> users, AccountLocks locks)
    {
        _users = users;
        _locks = locks;
    }

    public virtual async Task<List<UserLockDto>> GetListAsync()
    {
        var now = await TenantClock.NowAsync();
        var moment = new DateTimeOffset(DateTime.SpecifyKind(now.Utc, DateTimeKind.Utc));
        // Read as few as there are: accounts with an end set at all, then those whose end is still ahead.
        var locked = (await _users.GetListAsync(x => x.LockoutEnabled && x.LockoutEnd != null)).Where(x => AccountLocks.IsLocked(x, moment));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(moment.UtcDateTime, now.Zone));
        return locked.OrderBy(x => x.UserName).Select(x => new UserLockDto { UserId = x.Id, UntilText = Until(x.LockoutEnd!.Value, now.Zone, today) }).ToList();
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task UnlockAsync(Guid id)
    {
        // Looked for among this tenant's accounts only: another tenant's is not there.
        var user = await _users.FindAsync(id) ?? throw new EntityNotFoundException(typeof(IdentityUser), id);
        await _locks.EndAsync(user);
    }

    private static string Until(DateTimeOffset end, TimeZoneInfo zone, DateOnly today)
    {
        var wall = TimeZoneInfo.ConvertTimeFromUtc(end.UtcDateTime, zone);
        var format = DateOnly.FromDateTime(wall) == today ? "h:mm tt" : "MMM d, h:mm tt";
        return "Locked until " + wall.ToString(format, CultureInfo.InvariantCulture);
    }
}

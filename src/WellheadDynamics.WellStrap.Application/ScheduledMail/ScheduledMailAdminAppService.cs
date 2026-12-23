using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Reports;

namespace WellheadDynamics.WellStrap.ScheduledMail;

[Authorize(WellStrapPermissions.Setup)]
public class ScheduledMailAdminAppService : WellStrapAppService, IScheduledMailAdminAppService
{
    private readonly IRepository<ScheduledMailing, Guid> _mails;
    private readonly IRepository<MailSend, Guid> _sends;
    private readonly ScheduledMailSwitch _switch;
    private readonly ScheduledMailRunner _runner;
    private readonly ReportRunner _reports;
    private readonly IIdentityUserRepository _users;

    public ScheduledMailAdminAppService(
        IRepository<ScheduledMailing, Guid> mails, IRepository<MailSend, Guid> sends, ScheduledMailSwitch mailSwitch, ScheduledMailRunner runner,
        ReportRunner reports, IIdentityUserRepository users)
    {
        _mails = mails;
        _sends = sends;
        _switch = mailSwitch;
        _runner = runner;
        _reports = reports;
        _users = users;
    }

    public virtual async Task<ScheduledMailAdminDto> GetAsync()
    {
        var result = new ScheduledMailAdminDto { IsOn = await _switch.IsOnAsync(), MailIsSetUp = _runner.CanSend };
        var now = await TenantClock.NowAsync();
        var mails = await _mails.GetListAsync();
        var ids = mails.Select(x => x.UserId).Distinct().ToList();
        var users = (await _users.GetListByIdsAsync(ids)).ToDictionary(x => x.Id);
        var since = now.Utc.AddDays(-ScheduledMailConsts.RecordDaysKept);
        var last = (await _sends.GetListAsync(x => x.AtUtc >= since)).GroupBy(x => x.ScheduledMailId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(s => s.AtUtc).ThenByDescending(s => s.CreationTime).First());

        string Who(Guid id) => users.TryGetValue(id, out var user)
            ? string.Join(" ", new[] { user.Name, user.Surname }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } full ? full : user.UserName
            : "(deleted)";

        // By person, then in the order each scheduled them; someone whose account is gone comes last.
        result.Everyone = mails
            .OrderBy(x => users.ContainsKey(x.UserId) ? 0 : 1).ThenBy(x => Who(x.UserId), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.CreationTime).ThenBy(x => x.Id)
            .Select(x => new EveryonesMailDto
            {
                Id = x.Id, UserName = Who(x.UserId), UserIsActive = users.TryGetValue(x.UserId, out var user) && user.IsActive,
                What = x.Kind == ScheduledMailKind.Today ? "Today" : _reports.Find(x.ReportKey ?? "")?.Title ?? x.ReportKey ?? "",
                WhenText = x.Schedule.InWords(), LastText = last.TryGetValue(x.Id, out var send) ? MailWords.Last(send, now) : null
            }).ToList();
        return result;
    }

    public virtual async Task<ScheduledMailAdminDto> SetAsync(SetScheduledMailDto input)
    {
        await _switch.SetAsync(input.On);
        return await GetAsync();
    }

    public virtual async Task StopAsync(Guid id) => await _mails.DeleteAsync(await _mails.GetAsync(id), autoSave: true);
}

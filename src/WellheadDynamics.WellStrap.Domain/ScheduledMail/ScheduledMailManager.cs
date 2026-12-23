using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// Keeps what one scheduled mail cannot know of itself: that a person has at most twenty and no two
/// alike, and where a new or changed one starts from. The caller saves what comes back.
/// </summary>
public class ScheduledMailManager : DomainService
{
    private TenantClock TenantClock => LazyServiceProvider.LazyGetRequiredService<TenantClock>();

    private readonly IRepository<ScheduledMailing, Guid> _mails;

    public ScheduledMailManager(IRepository<ScheduledMailing, Guid> mails)
    {
        _mails = mails;
    }

    public async Task<ScheduledMailing> CreateAsync(Guid userId, ScheduledMailValues values)
    {
        values = Checked(values);
        if (await _mails.CountAsync(x => x.UserId == userId) >= ScheduledMailConsts.MaxPerUser)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.TooMany).WithData("Max", ScheduledMailConsts.MaxPerUser);
        }

        var mail = new ScheduledMailing(GuidGenerator.Create(), userId, CurrentTenant.Id);
        await SetAsync(mail, values);
        return mail;
    }

    public async Task UpdateAsync(ScheduledMailing mail, ScheduledMailValues values) => await SetAsync(mail, Checked(values));

    /// <summary>
    /// A new or changed mail starts from the latest time its schedule was due: nothing from before
    /// is sent, and its first message is its next time.
    /// </summary>
    private async Task SetAsync(ScheduledMailing mail, ScheduledMailValues values)
    {
        var mine = await _mails.GetListAsync(x => x.UserId == mail.UserId && x.Kind == values.Kind && x.Hour == values.Hour);
        var schedule = new MailSchedule(values.Frequency, values.Hour, values.Days);
        if (mine.Any(x => x.Id != mail.Id && x.ReportKey == values.ReportKey && x.Choices == values.Choices && x.Schedule == schedule))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.Duplicate);
        }

        var now = await TenantClock.NowAsync();
        mail.Set(values, schedule.LatestSlot(now.Now, now.Zone));
    }

    /// <summary>The values as they are kept, or the reason they cannot be.</summary>
    private static ScheduledMailValues Checked(ScheduledMailValues values)
    {
        if (values.Frequency == MailFrequency.Monthly)
        {
            values = values with { Days = MailDays.None };
        }

        var problem = new MailSchedule(values.Frequency, values.Hour, values.Days & MailDays.Every).Problem();
        if (problem != null)
        {
            throw new BusinessException($"WellStrap:ScheduledMail:{problem}");
        }

        values = values with { Days = values.Days & MailDays.Every };
        if (values.Kind == ScheduledMailKind.Today)
        {
            return values with { ReportKey = null, Choices = ReportChoices.None };
        }

        if (string.IsNullOrWhiteSpace(values.ReportKey))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.ScheduledMail.ReportRequired);
        }

        var option = string.IsNullOrWhiteSpace(values.Choices.Option) ? null : values.Choices.Option.Trim();
        return values with { ReportKey = values.ReportKey.Trim(), Choices = values.Choices with { Option = option }, SkipEmpty = false };
    }
}

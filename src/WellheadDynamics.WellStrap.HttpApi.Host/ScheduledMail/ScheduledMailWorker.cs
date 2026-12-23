using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// Every few minutes, while the site is running, sends the scheduled mail that has come due. It
/// keeps nothing itself: what has been sent is on each mail, so a site that was stopped picks up
/// where it left off. It assumes one running copy of the site; with two, each would mark and send
/// at the same moment and a message could go twice.
/// </summary>
public class ScheduledMailWorker : AsyncPeriodicBackgroundWorkerBase
{
    public const string WorkerSetting = "ScheduledMail:Worker";
    public const string EverySecondsSetting = "ScheduledMail:EverySeconds";

    public ScheduledMailWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory, IConfiguration configuration) : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)Period(configuration).TotalMilliseconds;
    }

    /// <summary>On unless the setting says false.</summary>
    public static bool IsOn(IConfiguration configuration) => !string.Equals(configuration[WorkerSetting]?.Trim(), "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>Five minutes unless the setting gives another number of seconds, kept between fifteen seconds and ten minutes.</summary>
    public static TimeSpan Period(IConfiguration configuration) =>
        TimeSpan.FromSeconds(int.TryParse(configuration[EverySecondsSetting], out var seconds) ? Math.Clamp(seconds, 15, 600) : 300);

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext) => await TurnAsync(workerContext.ServiceProvider);

    /// <summary>One turn: every tenant's due mail. Whatever goes wrong is logged, and the next turn still comes.</summary>
    public static async Task<int> TurnAsync(IServiceProvider services)
    {
        try
        {
            return await services.GetRequiredService<ScheduledMailRunner>().RunEveryTenantAsync();
        }
        catch (Exception broke)
        {
            services.GetRequiredService<ILogger<ScheduledMailWorker>>().LogError(broke, "Scheduled mail could not be run this turn.");
            return 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Sends a message after whoever caused it has been answered. A message asked for by someone not
/// signed in must not keep them waiting: an address with no account answers at once, so the wait
/// alone would say which addresses have one. A message that cannot be sent is written to the log,
/// where whoever looks after the site will find it; the person who asked is told nothing either
/// way. Nothing is kept across a restart: a message not yet sent when the site stops is lost, and
/// the person asks again.
/// </summary>
public class MailOutbox : ISingletonDependency
{
    private readonly ILogger<MailOutbox> _log;
    private readonly HashSet<Task> _onTheirWay = new();

    public MailOutbox(ILogger<MailOutbox> log) => _log = log;

    /// <summary>Returns at once. <paramref name="what"/> and <paramref name="to"/> are for the log only.</summary>
    public virtual void Post(string what, string to, Func<Task> send)
    {
        var sending = Task.Run(async () =>
        {
            try
            {
                await send();
            }
            catch (MailNotSentException notSent)
            {
                // The address and what the service or server answered. Never the message or a link in it.
                _log.LogError("{What} for {To} was not sent ({Kind}): {Said}", what, to, notSent.Kind, notSent.Said);
            }
            catch (Exception broke)
            {
                _log.LogError(broke, "{What} for {To} was not sent.", what, to);
            }
        });

        lock (_onTheirWay)
        {
            _onTheirWay.Add(sending);
        }

        sending.ContinueWith(
            done =>
            {
                lock (_onTheirWay)
                {
                    _onTheirWay.Remove(done);
                }
            },
            TaskScheduler.Default);
    }

    /// <summary>Completes when nothing posted so far is still being sent. For tests, and for a tidy stop.</summary>
    public virtual Task IdleAsync()
    {
        Task[] pending;
        lock (_onTheirWay)
        {
            pending = _onTheirWay.ToArray();
        }

        return Task.WhenAll(pending);
    }
}

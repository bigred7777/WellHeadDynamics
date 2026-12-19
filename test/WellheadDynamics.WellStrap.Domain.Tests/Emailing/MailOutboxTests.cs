using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// A message asked for by someone not signed in is sent after they have been answered. Were they
/// made to wait for it, the wait itself would tell them the address has an account: an unknown
/// address answers at once.
/// </summary>
public class MailOutboxTests
{
    private sealed class Lines : ILogger<MailOutbox>
    {
        public List<string> Written { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Written)
            {
                Written.Add($"{logLevel}: {formatter(state, exception)}");
            }
        }
    }

    [Fact]
    public async Task Posting_does_not_wait_for_the_sending()
    {
        var outbox = new MailOutbox(new Lines());
        var release = new TaskCompletionSource();
        var sent = false;
        var watch = Stopwatch.StartNew();

        outbox.Post("a message", "a@example.com", async () =>
        {
            await release.Task;
            sent = true;
        });

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
        sent.ShouldBeFalse();

        release.SetResult();
        await outbox.IdleAsync();
        sent.ShouldBeTrue();
    }

    [Fact]
    public async Task A_message_that_could_not_be_sent_is_written_to_the_log_and_troubles_nobody()
    {
        var log = new Lines();
        var outbox = new MailOutbox(log);

        Should.NotThrow(() => outbox.Post("a forgotten-password message", "a@example.com",
            () => throw new MailNotSentException(MailFaultKind.KeyOrSignInRefused, "401 refused")));
        Should.NotThrow(() => outbox.Post("a forgotten-password message", "b@example.com",
            () => Task.FromException(new InvalidOperationException("something else"))));
        await outbox.IdleAsync();

        log.Written.Count.ShouldBe(2);
        log.Written.ShouldContain(line => line.StartsWith("Error") && line.Contains("a@example.com") && line.Contains("401 refused") && line.Contains("a forgotten-password message"));
        log.Written.ShouldContain(line => line.StartsWith("Error") && line.Contains("b@example.com"));
    }

    [Fact]
    public async Task Idle_with_nothing_posted_returns_at_once()
    {
        await new MailOutbox(new Lines()).IdleAsync().WaitAsync(TimeSpan.FromSeconds(1));
    }
}

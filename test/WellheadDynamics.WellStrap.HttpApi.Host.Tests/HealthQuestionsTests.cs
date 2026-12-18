using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Shouldly;
using WellheadDynamics.WellStrap.HealthChecks;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>
/// The site asks itself how it is every ten seconds and wrote about eight lines each time, which
/// was most of every day's log. Outside development those lines are not kept. A health answer that
/// failed still is, and so is every other request.
/// </summary>
public class HealthQuestionsTests
{
    private const string Client = "System.Net.Http.HttpClient.health-checks.LogicalHandler";

    private static LogEvent Line(LogEventLevel level, params (string Name, object Value)[] properties) =>
        new(DateTimeOffset.UnixEpoch, level, null, new MessageTemplateParser().Parse("a line"),
            properties.Select(p => new LogEventProperty(p.Name, new ScalarValue(p.Value))));

    private static LogEvent Line(params (string Name, object Value)[] properties) => Line(LogEventLevel.Information, properties);

    public static IEnumerable<object[]> Routine() => new[]
    {
        new object[] { Line(("RequestPath", "/health-status")) },
        new object[] { Line(("Path", "/health-status")) },
        new object[] { Line(("RequestPath", "/health-status"), ("StatusCode", 200)) },
        new object[] { Line(("EndpointName", "Health checks")) },
        new object[] { Line(("SourceContext", Client), ("Uri", "http://app.example.test/health-status")) },
        new object[] { Line(("SourceContext", Client), ("Uri", "http://app.example.test/health-status"), ("StatusCode", 200)) },
        new object[] { Line(("SourceContext", "System.Net.Http.HttpClient.health-checks.ClientHandler"), ("Uri", "https://app.example.test:8443/health-status")) },
        new object[] { Line(LogEventLevel.Debug, ("RequestPath", "/health-status")) }
    };

    [Theory]
    [MemberData(nameof(Routine))]
    public void The_sites_own_health_question_is_routine(LogEvent line) => HealthQuestions.IsRoutine(line).ShouldBeTrue();

    public static IEnumerable<object[]> Failed() => new[]
    {
        new object[] { Line(("RequestPath", "/health-status"), ("StatusCode", 503)) },
        new object[] { Line(("RequestPath", "/health-status"), ("StatusCode", 500)) },
        new object[] { Line(("RequestPath", "/health-status"), ("StatusCode", "500")) },
        new object[] { Line(("RequestPath", "/health-status"), ("StatusCode", 400)) },
        new object[] { Line(("SourceContext", Client), ("Uri", "http://app.example.test/health-status"), ("StatusCode", 503)) },
        new object[] { Line(LogEventLevel.Warning, ("RequestPath", "/health-status")) },
        new object[] { Line(LogEventLevel.Error, ("RequestPath", "/health-status")) },
        new object[] { Line(LogEventLevel.Error, ("EndpointName", "Health checks")) }
    };

    [Theory]
    [MemberData(nameof(Failed))]
    public void A_health_answer_that_failed_is_not_routine(LogEvent line) => HealthQuestions.IsRoutine(line).ShouldBeFalse();

    public static IEnumerable<object[]> Others() => new[]
    {
        new object[] { Line(("RequestPath", "/api/app/wells")) },
        new object[] { Line(("RequestPath", "/app/health-status-report")) },
        new object[] { Line(("RequestPath", "/health-status-report")) },
        new object[] { Line(("RequestPath", "/app/health-status")) },
        new object[] { Line(("RequestPath", "/")) },
        new object[] { Line(("EndpointName", "Fallback /app/{**path}")) },
        new object[] { Line(("SourceContext", Client), ("Uri", "https://elsewhere.example/api/things")) },
        new object[] { Line(("SourceContext", "System.Net.Http.HttpClient.Default.LogicalHandler"), ("Uri", "https://elsewhere.example/health-status-of-something")) },
        new object[] { Line(("SourceContext", Client), ("Uri", "not an address")) },
        new object[] { Line() }
    };

    [Theory]
    [MemberData(nameof(Others))]
    public void Other_requests_are_not_routine(LogEvent line) => HealthQuestions.IsRoutine(line).ShouldBeFalse();

    [Fact]
    public void Case_does_not_matter()
    {
        HealthQuestions.IsRoutine(Line(("RequestPath", "/Health-Status"))).ShouldBeTrue();
        HealthQuestions.IsRoutine(Line(("SourceContext", Client), ("Uri", "http://app.example.test/HEALTH-STATUS"))).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Production", 1)]
    [InlineData("Staging", 1)]
    [InlineData("Development", 2)]
    [InlineData("development", 2)]
    public void Outside_development_routine_lines_are_not_kept_and_everything_else_is(string environment, int kept)
    {
        var collected = new Collector();
        using (var log = HealthQuestions.Quieten(new LoggerConfiguration().WriteTo.Sink(collected), environment).CreateLogger())
        {
            log.Write(Line(("RequestPath", "/health-status")));
            log.Write(Line(("RequestPath", "/api/app/wells")));
        }

        collected.Lines.Count.ShouldBe(kept);
        collected.Lines.ShouldContain(line => line.Properties["RequestPath"].ToString().Contains("wells"));
    }

    private sealed class Collector : ILogEventSink
    {
        public List<LogEvent> Lines { get; } = new();
        public void Emit(LogEvent logEvent) => Lines.Add(logEvent);
    }
}

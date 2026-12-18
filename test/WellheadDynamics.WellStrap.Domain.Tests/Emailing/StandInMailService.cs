using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Stands in for the mail service's web API. It catches the request inside the test and answers
/// as told. The answers are written from the service's published reference for its mail-send
/// request, not recorded from the service: nothing here has been checked against the real thing.
/// </summary>
public sealed class StandInMailService : HttpMessageHandler
{
    public sealed record Caught(HttpMethod Method, string Address, string? Authorization, string? ContentType, string Body);

    public List<Caught> Requests { get; } = new();

    public Func<HttpResponseMessage> Answer { get; set; } = () => new HttpResponseMessage(HttpStatusCode.Accepted);

    public bool NeverAnswers { get; set; }

    public Exception? Throws { get; set; }

    public static Func<HttpResponseMessage> Json(HttpStatusCode status, string body) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static readonly Func<HttpResponseMessage> RefusedKey = Json(HttpStatusCode.Unauthorized,
        """{"errors":[{"message":"The provided authorization grant is invalid, expired, or revoked","field":null,"help":null}]}""");

    public static readonly Func<HttpResponseMessage> RefusedFrom = Json(HttpStatusCode.Forbidden,
        """{"errors":[{"message":"The from address does not match a verified Sender Identity. Mail cannot be sent until this error is resolved.","field":"from","help":null}]}""");

    public static readonly Func<HttpResponseMessage> Forbidden = Json(HttpStatusCode.Forbidden,
        """{"errors":[{"message":"access forbidden","field":null,"help":null}]}""");

    public static readonly Func<HttpResponseMessage> BadRecipient = Json(HttpStatusCode.BadRequest,
        """{"errors":[{"message":"Does not contain a valid address.","field":"personalizations.0.to.0.email","help":null}]}""");

    public static readonly Func<HttpResponseMessage> SomethingInBetween = () => new HttpResponseMessage(HttpStatusCode.BadGateway)
    {
        Content = new StringContent("<html><head><title>502 Bad Gateway</title></head><body><h1>Bad Gateway</h1><p>" + new string('x', 600) + "</p></body></html>", Encoding.UTF8, "text/html")
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new Caught(
            request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
            request.Content?.Headers.ContentType?.MediaType, request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));

        if (Throws != null)
        {
            throw Throws;
        }

        if (NeverAnswers)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return Answer();
    }
}

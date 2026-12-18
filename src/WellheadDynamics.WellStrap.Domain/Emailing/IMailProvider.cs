using System.Threading;
using System.Threading.Tasks;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>One message, in both its forms. Who it comes from is the site's and is not the caller's to say.</summary>
public sealed record OutgoingMail(string To, string Subject, string Html, string Text);

/// <summary>
/// A way of sending mail. The site has one at a time, picked by the Email:Provider setting. To add
/// another: a class that implements this, its settings beside the others, and one line where the
/// provider is picked (<see cref="MailProviders"/>). Nothing else names a provider.
/// </summary>
public interface IMailProvider
{
    /// <summary>The word that picks this provider in Email:Provider.</summary>
    string Name { get; }

    /// <summary>Sends, or throws <see cref="MailNotSentException"/> saying why not.</summary>
    Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.OpenIddict;

/// <summary>What the database says about where the web app may sign in from.</summary>
public record WebAppAddresses(IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris, string? ClientUri);

/// <summary>
/// The address the web app may sign in from, kept in the database with the rest of the sign-in
/// client. The upgrade command writes it when the database is made; a database made on a
/// developer's machine holds the developer's address, and the site then refuses its own web app.
/// So the site puts its own address there when it starts. Tenants' addresses are not listed here:
/// they are matched by pattern.
/// </summary>
public class WebAppSignInAddress : ITransientDependency
{
    /// <summary>The web app's name to the sign-in server. The web app carries the same name.</summary>
    public const string ClientId = "WellStrap_React";

    private readonly IAbpApplicationManager _applications;
    private readonly ICurrentTenant _currentTenant;
    private readonly IUnitOfWorkManager _unitOfWork;

    public WebAppSignInAddress(IAbpApplicationManager applications, ICurrentTenant currentTenant, IUnitOfWorkManager unitOfWork)
    {
        _applications = applications;
        _currentTenant = currentTenant;
        _unitOfWork = unitOfWork;
    }

    /// <summary>What the database holds now, or null when it has no entry for the web app.</summary>
    public virtual async Task<WebAppAddresses?> ReadAsync(string clientId = ClientId)
    {
        using (_currentTenant.Change(null))
        using (var work = _unitOfWork.Begin(requiresNew: true))
        {
            var application = await _applications.FindByClientIdAsync(clientId);
            if (application == null)
            {
                return null;
            }

            var held = new AbpApplicationDescriptor();
            await _applications.PopulateAsync(held, application);
            await work.CompleteAsync();
            return new WebAppAddresses(
                held.RedirectUris.Select(Text).ToList(), held.PostLogoutRedirectUris.Select(Text).ToList(), held.ClientUri);
        }
    }

    /// <summary>
    /// Makes the web app's addresses those of the site at <paramref name="siteUrl"/>, and of the
    /// tenants' parent address when that is another (see <see cref="Roots"/>). Says whether
    /// anything was changed. A database with no entry for the web app is left alone: making the
    /// entry is the upgrade command's work.
    /// </summary>
    public virtual async Task<bool> CorrectAsync(string siteUrl, string? tenantDomainFormat = null, string clientId = ClientId)
    {
        var roots = Roots(siteUrl, tenantDomainFormat);
        var callbacks = roots.Select(root => $"{root}/app/auth/callback").ToList();
        var homes = roots.Select(root => $"{root}/app/").ToList();

        using (_currentTenant.Change(null))
        using (var work = _unitOfWork.Begin(requiresNew: true))
        {
            var application = await _applications.FindByClientIdAsync(clientId);
            if (application == null)
            {
                return false;
            }

            var held = new AbpApplicationDescriptor();
            await _applications.PopulateAsync(held, application);
            if (held.RedirectUris.Select(Text).SequenceEqual(callbacks)
                && held.PostLogoutRedirectUris.Select(Text).SequenceEqual(homes)
                && held.ClientUri == homes[0])
            {
                return false;
            }

            held.RedirectUris.Clear();
            held.RedirectUris.UnionWith(callbacks.Select(address => new Uri(address)));
            held.PostLogoutRedirectUris.Clear();
            held.PostLogoutRedirectUris.UnionWith(homes.Select(address => new Uri(address)));
            held.ClientUri = homes[0];
            await _applications.UpdateAsync(application, held);
            await work.CompleteAsync();
            return true;
        }
    }

    private static string Text(Uri address) => address.OriginalString;

    /// <summary>
    /// The addresses to list: the site's own, and the address tenants' addresses hang from when
    /// that is another one. The sign-in server accepts a tenant's address only as a subdomain of an
    /// address listed here, so a site at localhost with tenants at name.dev.localhost lists both.
    /// </summary>
    public static IReadOnlyList<string> Roots(string siteUrl, string? tenantDomainFormat)
    {
        var roots = new List<string> { siteUrl.Trim().TrimEnd('/') };
        var format = tenantDomainFormat?.Trim();
        if (!string.IsNullOrEmpty(format) && format.Contains("{0}.")
            && Uri.TryCreate("https://" + format.Replace("{0}.", ""), UriKind.Absolute, out var parent)
            && Uri.TryCreate(roots[0], UriKind.Absolute, out var site)
            && Uri.Compare(parent, site, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) != 0)
        {
            roots.Add(parent.GetLeftPart(UriPartial.Authority));
        }

        return roots;
    }
}

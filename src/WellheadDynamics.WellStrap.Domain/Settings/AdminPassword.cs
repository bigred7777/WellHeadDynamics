using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.Settings;

/// <summary>
/// The password the first administrator is created with when a database is new. Whoever runs the
/// upgrade command chooses it, in the setting Seed:AdminPassword. With none given it is the one
/// printed in the guide, which is right for a developer's machine only: outside development the
/// upgrade command refuses to start without a chosen one (see <see cref="ProductionSettings"/>).
/// It is used only when the administrator does not exist yet. It never changes a password.
/// </summary>
public static class AdminPassword
{
    public static string For(IConfiguration configuration)
    {
        var chosen = configuration[ProductionSettings.AdminPassword];
        return string.IsNullOrWhiteSpace(chosen) ? WellStrapConsts.AdminPasswordDefaultValue : chosen.Trim();
    }
}

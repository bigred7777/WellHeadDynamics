using System;
using System.IO;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WellheadDynamics.WellStrap.Security;

/// <summary>
/// Where the keys that seal sign-in cookies and form tokens are kept. Kept only in memory, every
/// restart of the site signs everyone out and refuses any form already on someone's screen, and a
/// site on shared hosting restarts whenever it has been idle. So outside development they are kept
/// in a folder beside the site.
/// </summary>
public static class CookieKeys
{
    public const string Setting = "App:KeysFolder";
    public const string DefaultFolder = "keys";

    /// <summary>The name the keys are kept under. Fixed, so moving the site's files does not orphan them.</summary>
    public const string Name = "WellStrap";

    /// <summary>
    /// The folder, or null to leave the keys where the machine keeps them. In development that is
    /// the developer's own profile, unless a folder is asked for.
    /// </summary>
    public static string? FolderFor(IConfiguration configuration, string? environmentName, string contentRoot)
    {
        var given = configuration[Setting];
        if (string.IsNullOrWhiteSpace(given))
        {
            if (string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            given = DefaultFolder;
        }

        return Path.GetFullPath(given.Trim(), contentRoot);
    }

    /// <summary>
    /// Keeps the keys in the folder. When the folder cannot be written to, says so and changes
    /// nothing, so the site still starts and keeps its keys as it did before.
    /// </summary>
    public static bool Keep(IServiceCollection services, string folder, ILogger log)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var trial = Path.Combine(folder, $".can-write-{Guid.NewGuid():N}");
            File.WriteAllText(trial, "");
            File.Delete(trial);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log.LogError(
                "The folder for the sign-in cookie keys, {Folder}, cannot be written to ({Reason}). Until it can, everyone is signed out each time the site restarts. Give the site write access to it, or set {Setting} to a folder it can write to.",
                folder, refused.Message, Setting);
            return false;
        }

        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(folder)).SetApplicationName(Name);
        return true;
    }
}

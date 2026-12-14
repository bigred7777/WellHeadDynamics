using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Timing;

/// <summary>
/// What counts as today and now is the tenant's clock's business. Product code that read the server's
/// clock itself would be right only while the server and the tenant share a zone.
/// </summary>
public class OnlyTheTenantClockReadsTheClockTests
{
    private static readonly Regex Reads = new(@"\b(_?[cC]lock\.Now|DateTime\.(Now|UtcNow|Today)|DateTimeOffset\.(Now|UtcNow))\b");

    [Fact]
    public void No_product_code_reads_the_clock_but_the_tenant_clock()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "src")))
        {
            root = root.Parent;
        }

        root.ShouldNotBeNull();
        var src = Path.Combine(root!.FullName, "src");
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (relative.Contains("/bin/") || relative.Contains("/obj/") || relative.Contains("/Migrations/") || relative.EndsWith("Timing/TenantClock.cs")
                // A certificate's validity is an instant, the same everywhere, judged as the site starts and
                // before there is any tenant. That file says so where it reads the clock.
                || relative.EndsWith("Security/SignInCertificate.cs"))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].Split("//")[0];
                if (Reads.IsMatch(code))
                {
                    found.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        found.ShouldBeEmpty();
        Directory.EnumerateFiles(src, "TenantClock.cs", SearchOption.AllDirectories).Count().ShouldBe(1);
    }
}

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using Volo.Abp.TenantManagement;
using WellheadDynamics.WellStrap.Data;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>
/// The check run after a restore: is every database there, readable with this passphrase and at
/// this version. It must change nothing, and say nothing that is a secret.
/// </summary>
public class DatabaseCheckTests : WellStrapTenancyTestBase
{
    private ITenantAdminAppService TenantAdmin => GetRequiredService<ITenantAdminAppService>();
    private WellStrapDbCheckService Check => GetRequiredService<WellStrapDbCheckService>();
    private ITenantRepository Tenants => GetRequiredService<ITenantRepository>();
    private TestCheckFaults Faults => GetRequiredService<TestCheckFaults>();

    private Task<TenantAdminDto> CreateAsync(string name, TenantTier tier)
    {
        return TenantAdmin.CreateAsync(new CreateTenantDto
        {
            Name = name,
            Tier = tier,
            ConnectionString = tier == TenantTier.Dedicated ? Databases.NewTenantConnectionString(name) : null,
            AdminEmailAddress = $"admin@{name}.test",
            AdminPassword = "1q2w3E*"
        });
    }

    private Task StoreAsync(string tenantName, string stored)
    {
        return WithUnitOfWorkAsync(async () =>
        {
            var tenant = (await Tenants.GetListAsync(includeDetails: true)).Single(t => t.Name == tenantName);
            tenant.SetDefaultConnectionString(stored);
            await Tenants.UpdateAsync(tenant, autoSave: true);
        });
    }

    private void Remove(string name)
    {
        SqliteConnection.ClearAllPools();
        File.Delete(Databases.PathFor(name));
    }

    private MigrationResult Line(CheckReport report, string database) => report.Results.Single(r => r.Database == database);

    [Fact]
    public async Task Everything_whole_is_all_OK_and_lists_what_to_back_up()
    {
        await CreateAsync("chk-b", TenantTier.Dedicated);
        await CreateAsync("chk-a", TenantTier.Dedicated);
        await CreateAsync("chk-s1", TenantTier.Shared);
        await CreateAsync("chk-s2", TenantTier.Shared);

        var report = await Check.CheckAsync();

        report.Results.Select(r => r.Database).ShouldBe(new[] { "Host", "chk-a", "chk-b" });
        report.Results.ShouldAllBe(r => r.Succeeded);
        report.HasFailures.ShouldBeFalse();
        report.SharedTenants.ShouldBe(2);
        report.BackUp.ShouldBe(new[] { "Host", "chk-a", "chk-b" });
    }

    [Fact]
    public async Task A_connection_string_from_another_passphrase_fails_that_tenant_only()
    {
        await CreateAsync("pass-ok", TenantTier.Dedicated);
        await CreateAsync("pass-bad", TenantTier.Dedicated);
        await StoreAsync("pass-bad", ConnectionStringProtector.Prefix + "not-something-this-passphrase-wrote");

        var report = await Check.CheckAsync();

        Line(report, "pass-bad").Succeeded.ShouldBeFalse();
        Line(report, "pass-bad").Error.ShouldBe("Its connection string could not be read with this encryption passphrase.");
        Line(report, "pass-ok").Succeeded.ShouldBeTrue();
        Line(report, "Host").Succeeded.ShouldBeTrue();
        report.BackUp.ShouldContain("pass-bad");
    }

    /// <summary>The real case: written by the same code under another passphrase, as after a restore with the wrong settings.</summary>
    [Fact]
    public async Task A_connection_string_really_written_under_another_passphrase_fails_and_the_tenants_page_still_opens()
    {
        await CreateAsync("other-ok", TenantTier.Dedicated);
        await CreateAsync("other-pass", TenantTier.Dedicated);
        var encryption = GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>();
        await StoreAsync("other-pass", ConnectionStringProtector.Prefix
            + encryption.Encrypt(Databases.NewTenantConnectionString("other-pass"), "a passphrase from somewhere else"));

        var report = await Check.CheckAsync();

        Line(report, "other-pass").Error.ShouldBe(WellStrapDbCheckService.Unreadable);
        Line(report, "other-ok").Succeeded.ShouldBeTrue();

        // Putting it right is done on the Tenants page, so that page must open.
        var listed = (await TenantAdmin.GetListAsync()).Items;
        listed.Single(t => t.Name == "other-pass").MaskedConnectionString.ShouldBe(TenantAdminAppService.Unreadable);
        listed.Single(t => t.Name == "other-ok").MaskedConnectionString.ShouldNotBe(TenantAdminAppService.Unreadable);

        // And giving the connection string again mends it.
        var id = listed.Single(t => t.Name == "other-pass").Id;
        await TenantAdmin.UpdateConnectionStringAsync(id, new UpdateConnectionStringDto { ConnectionString = Databases.NewTenantConnectionString("other-pass") });
        Line(await Check.CheckAsync(), "other-pass").Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_connection_string_stored_plain_is_opened_as_it_is()
    {
        await CreateAsync("plain", TenantTier.Dedicated);
        await StoreAsync("plain", Databases.NewTenantConnectionString("plain"));

        var report = await Check.CheckAsync();

        Line(report, "plain").Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_tenant_database_that_is_gone_fails_and_is_not_created()
    {
        await CreateAsync("gone", TenantTier.Dedicated);
        await CreateAsync("still", TenantTier.Dedicated);
        Remove("gone");

        var report = await Check.CheckAsync();

        Line(report, "gone").Succeeded.ShouldBeFalse();
        Line(report, "gone").Error.ShouldBe("The database does not exist or cannot be opened.");
        Line(report, "still").Succeeded.ShouldBeTrue();
        Databases.FileExists("gone").ShouldBeFalse();
    }

    [Fact]
    public async Task An_empty_database_fails_with_its_sentence()
    {
        await CreateAsync("hollow", TenantTier.Dedicated);
        Remove("hollow");
        File.WriteAllBytes(Databases.PathFor("hollow"), Array.Empty<byte>());

        var report = await Check.CheckAsync();

        Line(report, "hollow").Error.ShouldBe("The database is empty: it has none of WellStrap's tables.");
        new FileInfo(Databases.PathFor("hollow")).Length.ShouldBe(0);
    }

    [Fact]
    public async Task Pending_changes_fail_with_the_count()
    {
        await CreateAsync("behind2", TenantTier.Dedicated);
        await CreateAsync("behind1", TenantTier.Dedicated);
        Faults.States["behind2"] = (2, 0);
        Faults.States["behind1"] = (1, 0);

        var report = await Check.CheckAsync();

        Line(report, "behind2").Error.ShouldBe("2 schema changes have not been applied. Run the upgrade.");
        Line(report, "behind1").Error.ShouldBe("1 schema change has not been applied. Run the upgrade.");
    }

    [Fact]
    public async Task A_newer_database_says_so()
    {
        await CreateAsync("ahead", TenantTier.Dedicated);
        Faults.States["ahead"] = (3, 1);

        var report = await Check.CheckAsync();

        Line(report, "ahead").Error.ShouldBe("It was made by a newer version of WellStrap than this command.");
        Line(report, "Host").Succeeded.ShouldBeTrue();
    }

    /// <summary>
    /// A restored backup is often older than the version now installed. The tenants are still
    /// worth checking: whether their connection strings can be read is the thing most wanted.
    /// </summary>
    [Fact]
    public async Task A_central_database_that_is_behind_still_has_its_tenants_checked()
    {
        await CreateAsync("after-behind", TenantTier.Dedicated);
        Faults.States["host"] = (1, 0);

        var report = await Check.CheckAsync();

        report.Results.Select(r => r.Database).ShouldBe(new[] { "Host", "after-behind" });
        Line(report, "Host").Error.ShouldBe("1 schema change has not been applied. Run the upgrade.");
        Line(report, "after-behind").Succeeded.ShouldBeTrue();
        report.HasFailures.ShouldBeTrue();
    }

    [Fact]
    public async Task Host_unreachable_stops_before_any_tenant()
    {
        await CreateAsync("after-host", TenantTier.Dedicated);
        Remove("host");

        var report = await Check.CheckAsync();

        report.Results.Select(r => r.Database).ShouldBe(new[] { "Host" });
        report.HasFailures.ShouldBeTrue();
        Line(report, "Host").Error.ShouldBe("The database does not exist or cannot be opened.");
        report.Note.ShouldBe(WellStrapDbCheckService.TenantsNotRead);
        Databases.FileExists("host").ShouldBeFalse();
    }

    [Fact]
    public async Task Nothing_is_written()
    {
        await CreateAsync("quiet", TenantTier.Dedicated);
        await CreateAsync("quiet-shared", TenantTier.Shared);
        SqliteConnection.ClearAllPools();
        byte[] Bytes(string name) => File.ReadAllBytes(Databases.PathFor(name));
        var host = Bytes("host");
        var tenant = Bytes("quiet");

        (await Check.CheckAsync()).HasFailures.ShouldBeFalse();

        SqliteConnection.ClearAllPools();
        Bytes("host").SequenceEqual(host).ShouldBeTrue();
        Bytes("quiet").SequenceEqual(tenant).ShouldBeTrue();
    }

    [Fact]
    public async Task No_connection_string_is_in_any_line()
    {
        await CreateAsync("secret-ok", TenantTier.Dedicated);
        await CreateAsync("secret-gone", TenantTier.Dedicated);
        await CreateAsync("secret-odd", TenantTier.Dedicated);
        Remove("secret-gone");
        await StoreAsync("secret-odd", "Server=db.example;Database=x;User Id=someone;Password=hunter2;Not A Real Key=1");

        var report = await Check.CheckAsync();

        Line(report, "secret-odd").Succeeded.ShouldBeFalse();
        foreach (var result in report.Results)
        {
            (result.Error ?? "").ShouldNotContain("Data Source");
            (result.Error ?? "").ShouldNotContain("hunter2");
            (result.Error ?? "").ShouldNotContain("db.example");
            (result.Error ?? "").ShouldNotContain("someone");
            (result.Error ?? "").ShouldNotContain(Databases.PathFor("secret-gone"));
        }
    }

    [Fact]
    public async Task Two_tenants_on_one_database_each_get_a_line()
    {
        await CreateAsync("twin-a", TenantTier.Dedicated);
        var shared = GetRequiredService<ConnectionStringProtector>().Protect(Databases.NewTenantConnectionString("twin-a"));
        await WithUnitOfWorkAsync(async () =>
        {
            var tenant = await GetRequiredService<ITenantManager>().CreateAsync("twin-b");
            tenant.SetDefaultConnectionString(shared);
            await Tenants.InsertAsync(tenant, autoSave: true);
        });

        var report = await Check.CheckAsync();

        report.Results.Select(r => r.Database).ShouldBe(new[] { "Host", "twin-a", "twin-b" });
        report.Results.ShouldAllBe(r => r.Succeeded);
        report.SharedTenants.ShouldBe(0);
    }
}

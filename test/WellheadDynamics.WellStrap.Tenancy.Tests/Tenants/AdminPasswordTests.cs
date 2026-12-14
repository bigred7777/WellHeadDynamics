using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Settings;
using Xunit;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace WellheadDynamics.WellStrap.Tenancy.Tenants;

/// <summary>The password the first administrator is created with: chosen by whoever runs the upgrade command.</summary>
public class AdminPasswordTests : WellStrapTenancyTestBase
{
    private static IConfiguration Of(string? value) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:AdminPassword"] = value }).Build();

    [Fact]
    public void The_setting_is_used_when_given_and_the_documented_default_when_not()
    {
        AdminPassword.For(Of("Chosen-For-This-Test-1")).ShouldBe("Chosen-For-This-Test-1");
        AdminPassword.For(Of("  Chosen-For-This-Test-1 ")).ShouldBe("Chosen-For-This-Test-1");
        AdminPassword.For(Of(null)).ShouldBe(WellStrapConsts.AdminPasswordDefaultValue);
        AdminPassword.For(Of("   ")).ShouldBe(WellStrapConsts.AdminPasswordDefaultValue);
    }

    [Fact]
    public async Task The_administrator_is_created_with_the_chosen_password_and_a_later_run_never_changes_it()
    {
        var tenant = Guid.NewGuid();
        async Task SeedAsync(string password) => await WithUnitOfWorkAsync(async () =>
        {
            using (CurrentTenant.Change(tenant))
            {
                await GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(tenant)
                    .WithProperty(IdentityDataSeedContributor.AdminEmailPropertyName, "admin@example.test")
                    .WithProperty(IdentityDataSeedContributor.AdminPasswordPropertyName, password));
            }
        });

        async Task<bool> OpensWithAsync(string password)
        {
            var opens = false;
            await WithUnitOfWorkAsync(async () =>
            {
                using (CurrentTenant.Change(tenant))
                {
                    var users = GetRequiredService<IdentityUserManager>();
                    var admin = await users.FindByNameAsync("admin");
                    admin.ShouldNotBeNull();
                    opens = await users.CheckPasswordAsync(admin!, password);
                }
            });
            return opens;
        }

        await SeedAsync("Chosen-For-This-Test-1");
        (await OpensWithAsync("Chosen-For-This-Test-1")).ShouldBeTrue();
        (await OpensWithAsync(WellStrapConsts.AdminPasswordDefaultValue)).ShouldBeFalse();

        // The upgrade command runs again later, given something else: the administrator's password stays.
        await SeedAsync("Another-One-Entirely-2");
        (await OpensWithAsync("Chosen-For-This-Test-1")).ShouldBeTrue();
        (await OpensWithAsync("Another-One-Entirely-2")).ShouldBeFalse();
    }
}

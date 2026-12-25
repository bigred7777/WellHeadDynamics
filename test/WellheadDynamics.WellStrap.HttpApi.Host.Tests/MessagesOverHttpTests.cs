using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// Messages as the web pages use them: the addresses, the names in the query, the JSON going each
/// way, with people who have real accounts and the roles the product gives them. The requests say who
/// is asking in a header only these tests have; signing in itself is tested elsewhere.
/// </summary>
public class MessagesOverHttpTests : WellStrapHostTestBase
{
    private const string AsHeader = "X-Test-User";

    /// <summary>Makes a request's user the one its header names, as signing in would have.</summary>
    private sealed class HeaderUser : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                var parts = context.Request.Headers[AsHeader].ToString().Split('|');
                if (parts.Length == 2)
                {
                    var identity = new ClaimsIdentity("test");
                    identity.AddClaim(new Claim(AbpClaimTypes.UserId, parts[0]));
                    identity.AddClaim(new Claim(AbpClaimTypes.UserName, "someone"));
                    if (parts[1] != "")
                    {
                        identity.AddClaim(new Claim(AbpClaimTypes.TenantId, parts[1]));
                    }

                    context.User = new ClaimsPrincipal(identity);
                }

                await following();
            });
            next(app);
        };
    }

    private WebApplicationFactory<global::Program>? _real;

    /// <summary>The host with the header above, and with real permissions in place of the tests' stand-in that grants everything.</summary>
    private WebApplicationFactory<global::Program> Real => _real ??= Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
    {
        services.AddSingleton<IStartupFilter>(new HeaderUser());
        services.Replace(ServiceDescriptor.Transient<IPermissionChecker, PermissionChecker>());
    }));

    private HttpClient ClientAs(string host, Guid user, Guid? tenant)
    {
        var client = Real.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{host}"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(AsHeader, $"{user}|{tenant}");
        return client;
    }

    private async Task<T> InAsync<T>(Guid? tenantId, Func<IServiceProvider, Task<T>> work)
    {
        using var scope = Real.Services.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(tenantId))
        using (var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var result = await work(services);
            await uow.CompleteAsync();
            return result;
        }
    }

    private static async Task<Guid> UserAsync(IServiceProvider services, string userName, string first, string last, string? role)
    {
        var users = services.GetRequiredService<IdentityUserManager>();
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@example.test", services.GetRequiredService<ICurrentTenant>().Id) { Name = first, Surname = last };
        (await users.CreateAsync(user, "1q2w3E*")).Succeeded.ShouldBeTrue();
        if (role != null)
        {
            (await users.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
        }

        return user.Id;
    }

    private async Task<bool> MayAsync(Guid? tenant, Guid user, string permission) => await InAsync(tenant, async services =>
    {
        var asUser = services.GetRequiredService<AsUser>();
        var principal = await asUser.PrincipalAsync((await asUser.FindAsync(user))!);
        using (asUser.Become(principal))
        {
            return await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission);
        }
    });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.ShouldBeTrue($"{(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    [Fact]
    public async Task Two_people_write_to_each_other_one_writes_to_support_and_support_answers()
    {
        var tenant = (await Real.Services.GetRequiredService<ITenantAdminAppService>().CreateAsync(new CreateTenantDto
        {
            Name = "caprock", Tier = TenantTier.Shared, AdminEmailAddress = "admin@caprock.test", AdminPassword = "1q2w3E*"
        })).Id;
        var (pat, eve, ned) = await InAsync(tenant, async services => (
            await UserAsync(services, "pat", "Pat", "Nguyen", "Pumper"),
            await UserAsync(services, "eve", "Eve", "Moreno", "Engineer"),
            await UserAsync(services, "ned", "Ned", "Osy", "Read only")));
        var dana = await InAsync(null, async services =>
        {
            // The host's own roles are made by the database upgrade.
            await services.GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(null));
            return await UserAsync(services, "dana.whitfield", "Dana", "Whitfield", SupportRoleDataSeedContributor.RoleName);
        });

        // What each may do is what their role holds, with nothing standing in for it.
        (await MayAsync(tenant, pat, WellStrapPermissions.Messages)).ShouldBeTrue();
        (await MayAsync(tenant, pat, WellStrapPermissions.Support)).ShouldBeFalse();
        (await MayAsync(null, dana, WellStrapPermissions.Support)).ShouldBeTrue();
        (await MayAsync(null, dana, WellStrapPermissions.Tenants.Default)).ShouldBeFalse();
        (await MayAsync(null, dana, WellStrapPermissions.Tenants.Manage)).ShouldBeFalse();
        (await MayAsync(null, dana, WellStrapPermissions.Messages)).ShouldBeFalse();
        (await MayAsync(null, dana, "AbpIdentity.Users")).ShouldBeFalse();

        var asPat = ClientAs("caprock.wellstrap.test", pat, tenant);
        var asEve = ClientAs("caprock.wellstrap.test", eve, tenant);
        var asNed = ClientAs("caprock.wellstrap.test", ned, tenant);
        var asDana = ClientAs("wellstrap.test", dana, null);

        // New: who can be written to, narrowed by letters.
        var people = await JsonAsync(await asPat.GetAsync("/api/app/messages/people?filter=more"));
        people.EnumerateArray().Select(x => x.GetProperty("name").GetString()).ShouldBe(new[] { "Eve Moreno" });
        people[0].GetProperty("rolesText").GetString().ShouldBe("Engineer");

        // Pat writes to Eve.
        var sent = await JsonAsync(await asPat.PostAsJsonAsync("/api/app/messages/send", new { toUserId = eve, text = "Tank 3 was strapped this morning." }));
        var conversation = sent.GetProperty("id").GetGuid();
        var first = sent.GetProperty("messages")[0].GetProperty("id").GetGuid();
        sent.GetProperty("person").GetProperty("name").GetString().ShouldBe("Eve Moreno");

        // Eve sees it beside her name and in her list, opens it, and answers.
        (await JsonAsync(await asEve.GetAsync("/api/app/messages/unread-count"))).GetInt32().ShouldBe(1);
        var list = await JsonAsync(await asEve.GetAsync("/api/app/messages"));
        list.GetProperty("conversations")[0].GetProperty("unread").GetInt32().ShouldBe(1);
        list.GetProperty("conversations")[0].GetProperty("person").GetProperty("name").GetString().ShouldBe("Pat Nguyen");
        list.GetProperty("support").GetProperty("lastText").GetString().ShouldBe("");
        var opened = await JsonAsync(await asEve.GetAsync($"/api/app/messages/{conversation}"));
        opened.GetProperty("messages")[0].GetProperty("mine").GetBoolean().ShouldBeFalse();
        (await JsonAsync(await asEve.GetAsync("/api/app/messages/unread-count"))).GetInt32().ShouldBe(0);
        await JsonAsync(await asEve.PostAsJsonAsync("/api/app/messages/send", new { toUserId = pat, text = "Did the top gauge move?" }));

        // Pat's open page asks what is new since the message it last showed, then says it has been read.
        var news = await JsonAsync(await asPat.GetAsync($"/api/app/messages/{conversation}/new?after={first}"));
        news.EnumerateArray().Select(x => x.GetProperty("text").GetString()).ShouldBe(new[] { "Did the top gauge move?" });
        (await asPat.PostAsync($"/api/app/messages/{conversation}/mark-read", null)).IsSuccessStatusCode.ShouldBeTrue();
        (await JsonAsync(await asPat.GetAsync("/api/app/messages/unread-count"))).GetInt32().ShouldBe(0);
        // Earlier messages are asked for by the first one shown.
        (await JsonAsync(await asPat.GetAsync($"/api/app/messages/{conversation}?before={first}"))).GetProperty("messages").GetArrayLength().ShouldBe(0);

        // It is not there for a third person of the same organization.
        (await asNed.GetAsync($"/api/app/messages/{conversation}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await asNed.GetAsync($"/api/app/messages/{conversation}/new")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await asNed.PostAsync($"/api/app/messages/{conversation}/mark-read", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // A refusal comes back as a sentence the page can show.
        var refused = await asPat.PostAsJsonAsync("/api/app/messages/send", new { toUserId = pat, text = "note to self" });
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadAsStringAsync()).ShouldContain("Choose someone else to write to.");

        // Pat writes to support; Dana finds it waiting, opens it and answers.
        await JsonAsync(await asPat.PostAsJsonAsync("/api/app/messages/send-to-support", new { text = "How do we add a second battery to a lease?" }));
        (await JsonAsync(await asDana.GetAsync("/api/app/support-inbox/waiting-count"))).GetInt32().ShouldBe(1);
        var inbox = await JsonAsync(await asDana.GetAsync("/api/app/support-inbox"));
        var row = inbox.GetProperty("conversations")[0];
        row.GetProperty("personName").GetString().ShouldBe("Pat Nguyen");
        row.GetProperty("organizationName").GetString().ShouldBe("caprock");
        row.GetProperty("isWaiting").GetBoolean().ShouldBeTrue();
        var thread = row.GetProperty("id").GetGuid();
        var open = await JsonAsync(await asDana.GetAsync($"/api/app/support-inbox/{thread}"));
        open.GetProperty("rolesText").GetString().ShouldBe("Pumper");
        open.GetProperty("address").GetString().ShouldBe("pat@example.test");
        var answered = await JsonAsync(await asDana.PostAsJsonAsync($"/api/app/support-inbox/{thread}/answer", new { text = "Under Setup, Batteries, Add." }));
        answered.GetProperty("isWaiting").GetBoolean().ShouldBeFalse();
        (await JsonAsync(await asDana.GetAsync($"/api/app/support-inbox/{thread}/new?after={open.GetProperty("messages")[0].GetProperty("id").GetGuid()}")))
            .EnumerateArray().Select(x => x.GetProperty("from").GetString()).ShouldBe(new[] { "Dana" });
        (await asDana.PostAsync($"/api/app/support-inbox/{thread}/mark-read", null)).IsSuccessStatusCode.ShouldBeTrue();
        (await JsonAsync(await asDana.GetAsync("/api/app/support-inbox/waiting-count"))).GetInt32().ShouldBe(0);

        // Pat is told who answered by a first name, and by nothing else.
        (await JsonAsync(await asPat.GetAsync("/api/app/messages/unread-count"))).GetInt32().ShouldBe(1);
        var raw = await (await asPat.GetAsync("/api/app/messages/support")).Content.ReadAsStringAsync();
        var support = JsonDocument.Parse(raw).RootElement;
        support.GetProperty("messages")[1].GetProperty("from").GetString().ShouldBe("Support · Dana");
        support.GetProperty("messages")[1].GetProperty("text").GetString().ShouldBe("Under Setup, Batteries, Add.");
        raw.ShouldNotContain(dana.ToString(), Case.Insensitive);
        raw.ShouldNotContain("whitfield", Case.Insensitive);
        raw.ShouldNotContain("senderId", Case.Insensitive);
        var supportNews = await JsonAsync(await asPat.GetAsync($"/api/app/messages/support-new?after={support.GetProperty("messages")[0].GetProperty("id").GetGuid()}"));
        supportNews.GetArrayLength().ShouldBe(1);
        (await asPat.PostAsync("/api/app/messages/mark-support-read", null)).IsSuccessStatusCode.ShouldBeTrue();
        (await JsonAsync(await asPat.GetAsync("/api/app/messages/unread-count"))).GetInt32().ShouldBe(0);

        // Eve has her own conversation with support, which is empty; and inside a tenant there is no inbox.
        (await JsonAsync(await asEve.GetAsync("/api/app/messages/support"))).GetProperty("messages").GetArrayLength().ShouldBe(0);
        var noInbox = await asPat.GetAsync($"/api/app/support-inbox/{thread}");
        noInbox.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await noInbox.Content.ReadAsStringAsync()).ShouldContain("The support inbox is on the host side.");
    }
}

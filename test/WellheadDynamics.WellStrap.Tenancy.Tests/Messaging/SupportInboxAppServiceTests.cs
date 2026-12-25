using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Messaging;
using WellheadDynamics.WellStrap.Permissions;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>The one inbox of everyone who answers support, on the host side.</summary>
public class SupportInboxAppServiceTests : SupportTestBase
{
    private async Task<Guid> IdAsync(Guid tenant, Guid person) => (await KeptAsync(tenant, person))!.Id;

    /// <summary>The host side has no organization's clock: its times are by the server's own zone.</summary>
    private static string HostTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, WellheadDynamics.WellStrap.Timing.TenantClock.Find(WellheadDynamics.WellStrap.Timing.TenantClock.ServerZoneName)!)
            .ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);

    private Task AnswerAsync(Guid who, Guid id, string text) => AsSupportAsync(who, () => Inbox.AnswerAsync(id, new SendTextDto { Text = text }));

    [Fact]
    public async Task The_inbox_lists_every_organizations_questions_with_the_longest_wait_first()
    {
        // The inbox is one for the whole host, so this test looks only at its own conversations.
        var caprock = await ChicagoTenantAsync("si-caprock");
        var juniper = await ChicagoTenantAsync("si-juniper");
        var rosa = await PersonOfAsync(caprock, "r.castillo", "Rosa", "Castillo", "Engineer");
        var sol = await PersonOfAsync(caprock, "s.moreno", "Sol", "Moreno");
        var pat = await PersonOfAsync(juniper, "p.nguyen", "Pat", "Nguyen");
        var tom = await PersonOfAsync(juniper, "t.alvarez", "Tom", "Alvarez");
        var dana = await SupportPersonAsync("si-dana", "Dana", "Whitfield");
        var luis = await SupportPersonAsync("si-luis");
        var mine = new[] { "Rosa Castillo", "Sol Moreno", "Pat Nguyen", "Tom Alvarez" };

        using (TestClock.At(Monday.AddDays(-10)))
        {
            await AskAsync(juniper, tom, "When is the upgrade?");
            await AnswerAsync(dana, await IdAsync(juniper, tom), "The upgrade is done; you can sign in again.");
        }

        using (TestClock.At(Monday.AddDays(-1)))
        {
            await AskAsync(caprock, sol, "Is there a limit on rows?");
            await AnswerAsync(luis, await IdAsync(caprock, sol), "Yes, 500 rows a file. Split it in two.");
        }

        using (TestClock.At(Monday.AddMinutes(-45)))
        {
            await AskAsync(juniper, pat, "How do we add a second battery to a lease?");
        }

        using (TestClock.At(Monday.AddMinutes(-10)))
        {
            await AskAsync(caprock, rosa, "Any news on this one?");
        }

        using (TestClock.At(Monday))
        {
            var inbox = await AsSupportAsync(dana, () => Inbox.GetListAsync());
            var rows = inbox.Conversations.Where(x => mine.Contains(x.PersonName)).ToList();

            rows.Select(x => (x.PersonName, x.OrganizationName, x.IsWaiting, x.LastAtText)).ShouldBe(new[]
            {
                ("Pat Nguyen", "si-juniper", true, HostTime(Monday.AddMinutes(-45))),
                ("Rosa Castillo", "si-caprock", true, HostTime(Monday.AddMinutes(-10))),
                ("Sol Moreno", "si-caprock", false, "Sun"),
                ("Tom Alvarez", "si-juniper", false, "Dec 11")
            });
            rows.Select(x => (x.LastFrom, x.LastText)).ShouldBe(new[]
            {
                ((string?)null, "How do we add a second battery to a lease?"),
                (null, "Any news on this one?"),
                ("Si-luis", "Yes, 500 rows a file. Split it in two."),
                ("Dana", "The upgrade is done; you can sign in again.")
            });
            // Dana has read what she answered; the rest is unread to her. Luis has read only his own.
            rows.Select(x => x.Unread).ShouldBe(new[] { 1, 1, 1, 0 });
            (await AsSupportAsync(luis, () => Inbox.GetListAsync())).Conversations.Where(x => mine.Contains(x.PersonName)).Select(x => x.Unread)
                .ShouldBe(new[] { 1, 1, 0, 1 });

            inbox.Waiting.ShouldBe(inbox.Conversations.Count(x => x.IsWaiting));
            (await AsSupportAsync(dana, () => Inbox.GetWaitingCountAsync())).ShouldBe(inbox.Waiting);
            inbox.Waiting.ShouldBeGreaterThanOrEqualTo(2);
        }
    }

    [Fact]
    public async Task Opening_one_shows_who_is_asking_and_reads_it_for_that_support_person_only()
    {
        var tenant = await ChicagoTenantAsync("si-open");
        var rosa = await PersonOfAsync(tenant, "r.castillo", "Rosa", "Castillo", "Engineer");
        var dana = await SupportPersonAsync("si-open-dana", "Dana", "Whitfield");
        var luis = await SupportPersonAsync("si-open-luis", "Luis", "Ortega");
        Guid id;

        using (TestClock.At(Monday.AddDays(-1)))
        {
            await AskAsync(tenant, rosa, "The Failures report shows a well twice.");
            id = await IdAsync(tenant, rosa);
            await AnswerAsync(dana, id, "It should count once.");
        }

        using (TestClock.At(Monday))
        {
            await AskAsync(tenant, rosa, "Any news on this one?");

            var open = await AsSupportAsync(luis, () => Inbox.GetAsync(id, null));
            open.PersonName.ShouldBe("Rosa Castillo");
            open.OrganizationName.ShouldBe("si-open");
            open.RolesText.ShouldBe("Engineer");
            open.Address.ShouldBe("r.castillo@example.test");
            open.IsWaiting.ShouldBeTrue();
            open.HasEarlier.ShouldBeFalse();
            // On this side an answer is on the right and under the name of who wrote it; the person's are theirs.
            open.Messages.Select(x => (x.Mine, x.From, x.Text, x.DayText)).ShouldBe(new[]
            {
                (false, (string?)null, "The Failures report shows a well twice.", "Yesterday"),
                (true, "Dana", "It should count once.", "Yesterday"),
                (false, null, "Any news on this one?", "Today")
            });

            // Luis has read it; Dana has not read the new question, and it still waits.
            (await AsSupportAsync(luis, () => Inbox.GetListAsync())).Conversations.Single(x => x.Id == id).Unread.ShouldBe(0);
            var danas = (await AsSupportAsync(dana, () => Inbox.GetListAsync())).Conversations.Single(x => x.Id == id);
            danas.Unread.ShouldBe(1);
            danas.IsWaiting.ShouldBeTrue();

            var last = open.Messages[^1].Id;
            (await AsSupportAsync(dana, () => Inbox.GetNewAsync(id, last))).ShouldBeEmpty();
            (await AsSupportAsync(dana, () => Inbox.GetNewAsync(id, open.Messages[0].Id))).Select(x => x.Text).ShouldBe(new[] { "It should count once.", "Any news on this one?" });
            danas = (await AsSupportAsync(dana, () => Inbox.GetListAsync())).Conversations.Single(x => x.Id == id);
            danas.Unread.ShouldBe(1);
            await AsSupportAsync(dana, () => Inbox.MarkReadAsync(id));
            (await AsSupportAsync(dana, () => Inbox.GetListAsync())).Conversations.Single(x => x.Id == id).Unread.ShouldBe(0);
        }

        using (TestClock.At(Monday.AddMinutes(4)))
        {
            var answered = await AsSupportAsync(luis, () => Inbox.AnswerAsync(id, new SendTextDto { Text = "  It is in the next update.  " }));
            answered.IsWaiting.ShouldBeFalse();
            answered.Messages[^1].From.ShouldBe("Luis");
            answered.Messages[^1].Text.ShouldBe("It is in the next update.");

            // One answer clears Waiting for everyone.
            var danas = (await AsSupportAsync(dana, () => Inbox.GetListAsync())).Conversations.Single(x => x.Id == id);
            danas.IsWaiting.ShouldBeFalse();
            danas.LastFrom.ShouldBe("Luis");
            // An answer is not something the others have to read.
            danas.Unread.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Someone_since_removed_is_still_headed_as_last_seen()
    {
        var tenant = await ChicagoTenantAsync("si-removed");
        var rosa = await PersonOfAsync(tenant, "r.castillo", "Rosa", "Castillo", "Engineer");
        var dana = await SupportPersonAsync("si-removed-dana", "Dana");
        await AskAsync(tenant, rosa, "My last day is Friday; who takes over?");
        var id = await IdAsync(tenant, rosa);
        await InTenantAsync(tenant, async () =>
        {
            var users = GetRequiredService<IdentityUserManager>();
            (await users.DeleteAsync(await users.GetByIdAsync(rosa))).Succeeded.ShouldBeTrue();
        });

        var open = await AsSupportAsync(dana, () => Inbox.GetAsync(id, null));

        open.PersonName.ShouldBe("Rosa Castillo");
        open.RolesText.ShouldBe("Engineer");
        open.Address.ShouldBe("r.castillo@example.test");
        open.Messages.Single().Text.ShouldBe("My last day is Friday; who takes over?");
    }

    [Fact]
    public async Task Support_answers_and_never_writes_first()
    {
        var dana = await SupportPersonAsync("si-first-dana", "Dana");

        await Should.ThrowAsync<EntityNotFoundException>(() => AnswerAsync(dana, Guid.NewGuid(), "Hello, can we help?"));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsSupportAsync(dana, () => Inbox.GetAsync(Guid.NewGuid(), null)));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsSupportAsync(dana, () => Inbox.GetNewAsync(Guid.NewGuid(), null)));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsSupportAsync(dana, () => Inbox.MarkReadAsync(Guid.NewGuid())));

        // Nothing on the inbox takes an organization or a person to write to: only a conversation someone began.
        var inputs = typeof(ISupportInboxAppService).GetMethods().SelectMany(x => x.GetParameters()).ToList();
        inputs.Select(x => x.Name).Distinct().ShouldBe(new[] { "id", "before", "after", "input" }, ignoreOrder: true);
        inputs.Where(x => x.Name == "input").ShouldAllBe(x => x.ParameterType == typeof(SendTextDto));
        typeof(SendTextDto).GetProperties().Select(x => x.Name).ShouldBe(new[] { "Text" });
    }

    [Fact]
    public async Task The_same_rules_hold_for_an_answer()
    {
        var tenant = await ChicagoTenantAsync("si-rules");
        var rosa = await PersonOfAsync(tenant, "r.castillo");
        var dana = await SupportPersonAsync("si-rules-dana", "Dana");
        await AskAsync(tenant, rosa, "hello");
        var id = await IdAsync(tenant, rosa);

        (await Should.ThrowAsync<BusinessException>(() => AnswerAsync(dana, id, " \n"))).Code.ShouldBe("WellStrap:Messages:Empty");
        (await Should.ThrowAsync<BusinessException>(() => AnswerAsync(dana, id, new string('x', 2001)))).Code.ShouldBe("WellStrap:Messages:TooLong");
        (await AsSupportAsync(dana, () => Inbox.GetAsync(id, null))).IsWaiting.ShouldBeTrue();
    }

    [Fact]
    public async Task It_is_for_host_users_who_hold_Support()
    {
        var tenant = await ChicagoTenantAsync("si-allowed");
        var rosa = await PersonOfAsync(tenant, "r.castillo");
        var dana = await SupportPersonAsync("si-allowed-dana", "Dana");
        await AskAsync(tenant, rosa, "hello");
        var id = await IdAsync(tenant, rosa);

        using (Permissions.Deny(WellStrapPermissions.Support))
        {
            await Should.ThrowAsync<AbpAuthorizationException>(() => AsSupportAsync(dana, () => Inbox.GetListAsync()));
            await Should.ThrowAsync<AbpAuthorizationException>(() => AsSupportAsync(dana, () => Inbox.GetAsync(id, null)));
            await Should.ThrowAsync<AbpAuthorizationException>(() => AsSupportAsync(dana, () => Inbox.GetNewAsync(id, null)));
            await Should.ThrowAsync<AbpAuthorizationException>(() => AsSupportAsync(dana, () => Inbox.GetWaitingCountAsync()));
            await Should.ThrowAsync<AbpAuthorizationException>(() => AnswerAsync(dana, id, "x"));
            await Should.ThrowAsync<AbpAuthorizationException>(() => AsSupportAsync(dana, () => Inbox.MarkReadAsync(id)));
        }

        // Inside a tenant there is no inbox, whatever the person holds: not even for the one whose conversation it is.
        foreach (var call in new Func<Task>[]
                 {
                     () => Inbox.GetListAsync(), () => Inbox.GetAsync(id, null), () => Inbox.GetNewAsync(id, null), () => Inbox.GetWaitingCountAsync(),
                     () => Inbox.AnswerAsync(id, new SendTextDto { Text = "I answer myself" }), () => Inbox.MarkReadAsync(id)
                 })
        {
            (await Should.ThrowAsync<BusinessException>(() => AsPersonAsync(tenant, rosa, async () =>
            {
                await call();
                return true;
            }))).Code.ShouldBe("WellStrap:Messages:HostOnly");
        }
    }
}

using System;
using System.Linq;
using System.Text.Json;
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

/// <summary>Messages as one person of a tenant has them: their conversations, who they can write to, reading and sending.</summary>
public class MessagesAppServiceTests : MessagingTestBase
{
    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    [Fact]
    public async Task The_list_shows_each_conversation_newest_first_with_its_last_message_and_what_is_unread()
    {
        var tenant = await ChicagoTenantAsync("ms-list");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo", "Rosa", "Castillo", "Engineer");
            var mika = await PersonAsync("m.tanaka", "Mika", "Tanaka", "Foreman");
            var dan = await PersonAsync("d.ortiz", null, null, "Pumper");
            var long80 = "Can you look at the Juniper Flat tests when you get a minute? There are three of them waiting.";

            using (TestClock.At(Monday.AddDays(-3)))
            {
                await SayAsync(rosa, dan, "Thanks, got it.");
            }

            using (TestClock.At(Monday.AddMinutes(-90)))
            {
                await SayAsync(mika, rosa, "Morning.");
                await SayAsync(mika, rosa, long80);
            }

            using (TestClock.At(Monday))
            {
                var list = await AsAsync(rosa, () => Service.GetListAsync());

                list.Conversations.Select(x => x.Person.Name).ShouldBe(new[] { "Mika Tanaka", "d.ortiz" });
                var first = list.Conversations[0];
                first.Person.RolesText.ShouldBe("Foreman");
                first.Person.CanBeWritten.ShouldBeTrue();
                first.LastText.ShouldBe(long80[..80] + "…");
                first.LastIsMine.ShouldBeFalse();
                first.LastAtText.ShouldBe("8:10 AM");
                first.Unread.ShouldBe(2);

                var second = list.Conversations[1];
                second.LastText.ShouldBe("Thanks, got it.");
                second.LastIsMine.ShouldBeTrue();
                second.LastAtText.ShouldBe("Fri");
                second.Unread.ShouldBe(0);

                (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(2);
                (await AsAsync(mika, () => Service.GetUnreadCountAsync())).ShouldBe(0);
                (await AsAsync(dan, () => Service.GetUnreadCountAsync())).ShouldBe(1);
                // Someone with no conversations.
                var sol = await PersonAsync("s.moreno");
                (await AsAsync(sol, () => Service.GetListAsync())).Conversations.ShouldBeEmpty();
                (await AsAsync(sol, () => Service.GetUnreadCountAsync())).ShouldBe(0);
            }

            using (TestClock.At(Monday.AddDays(30)))
            {
                (await AsAsync(rosa, () => Service.GetListAsync())).Conversations.Select(x => x.LastAtText).ShouldBe(new[] { "Dec 21", "Dec 18" });
            }
        });
    }

    [Fact]
    public async Task Opening_shows_the_messages_by_the_tenants_clock_and_reads_them()
    {
        var tenant = await ChicagoTenantAsync("ms-open");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo", "Rosa", "Castillo");
            var mika = await PersonAsync("m.tanaka", "Mika", "Tanaka", "Foreman");
            Guid id;
            using (TestClock.At(Monday.AddDays(-3).AddHours(5)))
            {
                id = (await SayAsync(mika, rosa, "The rig is off as of noon.")).Id;
            }

            using (TestClock.At(Monday.AddDays(-1)))
            {
                await SayAsync(rosa, mika, "Good.\nAnything else?");
            }

            using (TestClock.At(Monday.AddMinutes(2)))
            {
                await SayAsync(mika, rosa, "Tank 3 was strapped this morning.");
                (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(1);

                var open = await AsAsync(rosa, () => Service.GetAsync(id, null));

                open.Person.Name.ShouldBe("Mika Tanaka");
                open.HasEarlier.ShouldBeFalse();
                open.Messages.Select(x => (x.Mine, x.Text, x.AtText, x.DayText)).ShouldBe(new[]
                {
                    (false, "The rig is off as of noon.", "2:40 PM", "Friday, December 18"),
                    (true, "Good.\nAnything else?", "9:40 AM", "Yesterday"),
                    (false, "Tank 3 was strapped this morning.", "9:42 AM", "Today")
                });
                (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(0);
                (await AsAsync(rosa, () => Service.GetListAsync())).Conversations[0].Unread.ShouldBe(0);
            }

            using (TestClock.At(Monday.AddDays(400)))
            {
                (await AsAsync(rosa, () => Service.GetAsync(id, null))).Messages[0].DayText.ShouldBe("Friday, December 18, 2026");
            }
        });
    }

    [Fact]
    public async Task A_long_conversation_is_read_fifty_at_a_time_and_what_is_new_comes_alone()
    {
        var tenant = await ChicagoTenantAsync("ms-pages");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka");
            var id = Guid.Empty;
            for (var i = 1; i <= 120; i++)
            {
                // Three a minute, well inside the limit.
                using (TestClock.At(Monday.AddSeconds(i * 20)))
                {
                    id = (await SayAsync(i % 2 == 0 ? rosa : mika, i % 2 == 0 ? mika : rosa, "m" + i)).Id;
                }
            }

            using (TestClock.At(Monday.AddHours(2)))
            {
                var latest = await AsAsync(rosa, () => Service.GetAsync(id, null));
                latest.Messages.Select(x => x.Text).ShouldBe(Enumerable.Range(71, 50).Select(x => "m" + x));
                latest.HasEarlier.ShouldBeTrue();

                var before = await AsAsync(rosa, () => Service.GetAsync(id, latest.Messages[0].Id));
                before.Messages.Select(x => x.Text).ShouldBe(Enumerable.Range(21, 50).Select(x => "m" + x));
                before.HasEarlier.ShouldBeTrue();

                var first = await AsAsync(rosa, () => Service.GetAsync(id, before.Messages[0].Id));
                first.Messages.Select(x => x.Text).ShouldBe(Enumerable.Range(1, 20).Select(x => "m" + x));
                first.HasEarlier.ShouldBeFalse();

                (await AsAsync(rosa, () => Service.GetNewAsync(id, latest.Messages[^1].Id))).ShouldBeEmpty();
            }

            using (TestClock.At(Monday.AddHours(3)))
            {
                var last = (await AsAsync(rosa, () => Service.GetAsync(id, null))).Messages[^1].Id;
                await SayAsync(mika, rosa, "new one");
                await SayAsync(mika, rosa, "new two");

                var news = await AsAsync(rosa, () => Service.GetNewAsync(id, last));
                news.Select(x => (x.Text, x.Mine)).ShouldBe(new[] { ("new one", false), ("new two", false) });
                // Asking is not reading: they are unread until the page says they were seen.
                (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(2);
                await AsAsync(rosa, () => Service.MarkReadAsync(id));
                (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(0);

                // With nothing seen yet, everything of the latest page is new.
                (await AsAsync(rosa, () => Service.GetNewAsync(id, null))).Count.ShouldBe(50);
                // A message of some other conversation is no place to start from.
                await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(rosa, () => Service.GetNewAsync(id, Guid.NewGuid())));
            }
        });
    }

    [Fact]
    public async Task What_is_new_repeats_the_few_seconds_before_in_case_two_were_sent_at_once()
    {
        var tenant = await ChicagoTenantAsync("ms-overlap");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka");
            Guid id, early, seen;
            using (TestClock.At(Monday))
            {
                await SayAsync(mika, rosa, "long before");
            }

            using (TestClock.At(Monday.AddMinutes(5)))
            {
                early = (await SayAsync(mika, rosa, "a moment before")).Messages[^1].Id;
            }

            using (TestClock.At(Monday.AddMinutes(5).AddSeconds(3)))
            {
                var open = await SayAsync(rosa, mika, "seen");
                (id, seen) = (open.Id, open.Messages[^1].Id);

                var news = await AsAsync(rosa, () => Service.GetNewAsync(id, seen));
                news.Select(x => x.Id).ShouldBe(new[] { early });
            }
        });
    }

    [Fact]
    public async Task A_conversation_is_not_there_for_anyone_but_its_two_people()
    {
        var tenant = await ChicagoTenantAsync("ms-private");
        var elsewhere = await ChicagoTenantAsync("ms-private-other");
        Guid id = Guid.Empty, message = Guid.Empty, rosa = Guid.Empty;
        await InTenantAsync(tenant, async () =>
        {
            rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka");
            var nosy = await PersonAsync("n.osy", role: "Engineer");
            var open = await SayAsync(mika, rosa, "between us");
            (id, message) = (open.Id, open.Messages[0].Id);

            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(nosy, () => Service.GetAsync(id, null)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(nosy, () => Service.GetAsync(id, message)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(nosy, () => Service.GetNewAsync(id, null)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(nosy, () => Service.GetNewAsync(id, message)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(nosy, () => Service.MarkReadAsync(id)));
            (await AsAsync(nosy, () => Service.GetListAsync())).Conversations.ShouldBeEmpty();
            (await AsAsync(nosy, () => Service.GetUnreadCountAsync())).ShouldBe(0);
            // Trying did not read it for the one it was written to.
            (await AsAsync(rosa, () => Service.GetUnreadCountAsync())).ShouldBe(1);
        });

        await InTenantAsync(elsewhere, async () =>
        {
            var stranger = await PersonAsync("s.tranger", role: "Engineer");
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(stranger, () => Service.GetAsync(id, null)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(stranger, () => Service.GetNewAsync(id, null)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsAsync(stranger, () => Service.MarkReadAsync(id)));
            // Nor can someone here write to a person of another organization.
            (await CodeAsync(() => SayAsync(stranger, rosa, "hello over there"))).ShouldBe("WellStrap:Messages:Gone");
            // Even the same account id, were it to exist in both, sees only its own tenant's.
            (await AsAsync(rosa, () => Service.GetListAsync())).Conversations.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task New_lists_the_people_who_can_be_written_to()
    {
        var tenant = await ChicagoTenantAsync("ms-people");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo", "Rosa", "Castillo", "Engineer");
            await PersonAsync("m.tanaka", "Mika", "Tanaka", "Foreman");
            await PersonAsync("d.ortiz", "Dan", "Ortiz", "Pumper");
            await PersonAsync("l.ortega", null, null, "Pumper");
            await PersonAsync("gone", "Gone", "Away", "Pumper", active: false);
            await PersonAsync("norole", "No", "Role", role: null);
            await PersonAsync("reader", "Rea", "Der", "Read only");
            await TakeMessagesFromRoleAsync("Read only");

            var people = await AsAsync(rosa, () => Service.GetPeopleAsync(null));
            // The tenant's administrator is a person too.
            people.Select(x => x.Name).ShouldBe(new[] { "admin", "Dan Ortiz", "l.ortega", "Mika Tanaka" });
            people.Single(x => x.Name == "Mika Tanaka").RolesText.ShouldBe("Foreman");
            people.ShouldAllBe(x => x.CanBeWritten);

            (await AsAsync(rosa, () => Service.GetPeopleAsync("ort"))).Select(x => x.Name).ShouldBe(new[] { "Dan Ortiz", "l.ortega" });
            (await AsAsync(rosa, () => Service.GetPeopleAsync("  TANA "))).Select(x => x.Name).ShouldBe(new[] { "Mika Tanaka" });
            (await AsAsync(rosa, () => Service.GetPeopleAsync("zzz"))).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Someone_who_can_no_longer_be_written_to_keeps_their_name_and_their_messages()
    {
        var tenant = await ChicagoTenantAsync("ms-gone");
        Guid rosa = Guid.Empty, leaver = Guid.Empty, sleeper = Guid.Empty, reader = Guid.Empty, norole = Guid.Empty, withLeaver = Guid.Empty;
        await InTenantAsync(tenant, async () =>
        {
            rosa = await PersonAsync("r.castillo", "Rosa", "Castillo", "Engineer");
            leaver = await PersonAsync("l.eaver", "Lee", "Aver");
            sleeper = await PersonAsync("s.leeper", "Sam", "Leeper");
            reader = await PersonAsync("reader", "Rea", "Der", "Read only");
            norole = await PersonAsync("norole", role: null);
            withLeaver = (await SayAsync(leaver, rosa, "My last day is Friday.")).Id;
            await SayAsync(sleeper, rosa, "On leave from tomorrow.");
            await SayAsync(reader, rosa, "I can only read.");

            var users = GetRequiredService<IdentityUserManager>();
            (await users.DeleteAsync(await users.GetByIdAsync(leaver))).Succeeded.ShouldBeTrue();
            var asleep = await users.GetByIdAsync(sleeper);
            asleep.SetIsActive(false);
            (await users.UpdateAsync(asleep)).Succeeded.ShouldBeTrue();
            await TakeMessagesFromRoleAsync("Read only");
        });

        await InTenantAsync(tenant, async () =>
        {
            var list = await AsAsync(rosa, () => Service.GetListAsync());
            list.Conversations.Select(x => (x.Person.Name, x.Person.CanBeWritten)).ShouldBe(
                new[] { ("Lee Aver", false), ("Sam Leeper", false), ("Rea Der", false) }, ignoreOrder: true);

            var open = await AsAsync(rosa, () => Service.GetAsync(withLeaver, null));
            open.Person.Name.ShouldBe("Lee Aver");
            open.Person.CanBeWritten.ShouldBeFalse();
            open.Messages.Single().Text.ShouldBe("My last day is Friday.");

            foreach (var to in new[] { leaver, sleeper, reader, norole, Guid.NewGuid() })
            {
                (await CodeAsync(() => SayAsync(rosa, to, "are you there?"))).ShouldBe("WellStrap:Messages:Gone");
            }

            (await AsAsync(rosa, () => Service.GetPeopleAsync(null))).Select(x => x.Name).ShouldBe(new[] { "admin" });
        });
    }

    [Fact]
    public async Task Sending_returns_the_conversation_as_it_now_is()
    {
        var tenant = await ChicagoTenantAsync("ms-send");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka", "Mika", "Tanaka");
            using (TestClock.At(Monday))
            {
                var first = await SayAsync(rosa, mika, "  Did the top gauge move?  ");
                first.Person.Name.ShouldBe("Mika Tanaka");
                first.Messages.Select(x => (x.Text, x.Mine)).ShouldBe(new[] { ("Did the top gauge move?", true) });

                var second = await SayAsync(mika, rosa, "Up an inch.");
                second.Id.ShouldBe(first.Id);
                second.Messages.Select(x => (x.Text, x.Mine)).ShouldBe(new[] { ("Did the top gauge move?", false), ("Up an inch.", true) });

                (await CodeAsync(() => SayAsync(rosa, mika, " \n "))).ShouldBe("WellStrap:Messages:Empty");
                (await CodeAsync(() => SayAsync(rosa, mika, new string('x', 2001)))).ShouldBe("WellStrap:Messages:TooLong");
                (await CodeAsync(() => SayAsync(rosa, rosa, "me"))).ShouldBe("WellStrap:Messages:ToYourself");
            }
        });
    }

    [Fact]
    public async Task It_is_for_people_of_a_tenant_who_hold_Messages()
    {
        var tenant = await ChicagoTenantAsync("ms-allowed");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka");
            var id = (await SayAsync(mika, rosa, "hello")).Id;
            using (Permissions.Deny(WellStrapPermissions.Messages))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetListAsync()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetPeopleAsync(null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetAsync(id, null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetNewAsync(id, null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetUnreadCountAsync()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.MarkReadAsync(id)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => SayAsync(rosa, mika, "hello"));
            }
        });

        // On the host side there are no people to write to.
        var host = Guid.NewGuid();
        (await CodeAsync(() => AsAsync(host, () => Service.GetListAsync()))).ShouldBe("WellStrap:Messages:TenantOnly");
        (await CodeAsync(() => AsAsync(host, () => Service.GetPeopleAsync(null)))).ShouldBe("WellStrap:Messages:TenantOnly");
        (await CodeAsync(() => AsAsync(host, () => Service.GetUnreadCountAsync()))).ShouldBe("WellStrap:Messages:TenantOnly");
        (await CodeAsync(() => AsAsync(host, () => Service.SendAsync(new SendMessageDto { ToUserId = Guid.NewGuid(), Text = "x" })))).ShouldBe("WellStrap:Messages:TenantOnly");
    }

    [Fact]
    public async Task The_count_beside_the_name_is_one_question_of_each_database_and_reads_no_message()
    {
        var tenant = await ChicagoTenantAsync("ms-count");
        await InTenantAsync(tenant, async () =>
        {
            var rosa = await PersonAsync("r.castillo");
            var mika = await PersonAsync("m.tanaka");
            var dan = await PersonAsync("d.ortiz");
            using (TestClock.At(Monday))
            {
                for (var i = 0; i < 6; i++)
                {
                    await SayAsync(i % 2 == 0 ? mika : dan, rosa, "message " + i);
                }
            }

            var count = 0;
            var commands = await RowsRead.Commands(async () => count = await AsAsync(rosa, () => Service.GetUnreadCountAsync()));

            count.ShouldBe(6);
            // One question of the tenant's own messages and one of support's answers, which the host keeps.
            commands.Count.ShouldBe(2);
            commands[0].Text.ShouldContain("WsMessages");
            commands[1].Text.ShouldContain("WsSupportMessages");
            commands.ShouldAllBe(x => x.Text.Contains("COUNT(*)") && !x.Text.Contains("\"Text\""));
            (await RowsRead.Count(async () => await AsAsync(rosa, () => Service.GetUnreadCountAsync()))).ShouldBeLessThanOrEqualTo(4);
        });
    }

    [Fact]
    public void What_a_person_is_sent_carries_no_time_to_send_back()
    {
        // The place in a conversation is a message's id; nothing depends on a time surviving the trip to the browser and back.
        typeof(MessageDto).GetProperties().Select(x => x.Name).ShouldBe(new[] { "Id", "Mine", "Text", "AtText", "DayText" }, ignoreOrder: true);
        JsonSerializer.Serialize(new MessageDto()).ShouldNotContain("Utc");
    }
}

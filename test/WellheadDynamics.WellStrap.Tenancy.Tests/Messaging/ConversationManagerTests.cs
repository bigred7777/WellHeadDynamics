using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Messaging;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>What a message may be, and that two people have one conversation between them.</summary>
public class ConversationManagerTests : WellsTestBase
{
    private ConversationManager Manager => GetRequiredService<ConversationManager>();
    private IRepository<Conversation, Guid> Conversations => GetRequiredService<IRepository<Conversation, Guid>>();
    private IRepository<Message, Guid> Messages => GetRequiredService<IRepository<Message, Guid>>();
    private static readonly Guid Ann = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();
    private static readonly Guid Cy = Guid.NewGuid();
    private static readonly DateTime Moment = new(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc);

    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    [Fact]
    public async Task Two_people_have_one_conversation_whichever_writes_first()
    {
        var tenant = await NewTenantAsync("cm-pair");
        await InTenantAsync(tenant, async () =>
        {
            var first = await Manager.SendAsync(Ann, Bob, "Is the Arroyo pump back up?");
            var second = await Manager.SendAsync(Bob, Ann, "Since noon.");
            var third = await Manager.SendAsync(Ann, Bob, "Thanks.");

            second.ConversationId.ShouldBe(first.ConversationId);
            (await Conversations.GetCountAsync()).ShouldBe(1);
            var texts = (await Messages.GetListAsync()).OrderBy(x => x.SentUtc).Select(x => x.Text).ToArray();
            texts.ShouldBe(new[] { "Is the Arroyo pump back up?", "Since noon.", "Thanks." });
            third.SentUtc.ShouldBeGreaterThan(second.SentUtc);

            var conversation = await Conversations.GetAsync(first.ConversationId);
            conversation.Has(Ann).ShouldBeTrue();
            conversation.Has(Cy).ShouldBeFalse();
            conversation.Other(Ann).ShouldBe(Bob);
            conversation.Other(Bob).ShouldBe(Ann);
            conversation.LastMessageUtc.ShouldBe(third.SentUtc);
        });
    }

    [Fact]
    public async Task Messages_sent_at_the_same_instant_still_have_an_order()
    {
        var tenant = await NewTenantAsync("cm-order");
        using (TestClock.At(Moment))
        {
            await InTenantAsync(tenant, async () =>
            {
                var one = await Manager.SendAsync(Ann, Bob, "one");
                var two = await Manager.SendAsync(Bob, Ann, "two");
                var three = await Manager.SendAsync(Ann, Bob, "three");

                one.SentUtc.ShouldBe(Moment);
                two.SentUtc.ShouldBeGreaterThan(one.SentUtc);
                three.SentUtc.ShouldBeGreaterThan(two.SentUtc);
            });
        }
    }

    [Fact]
    public async Task The_text_is_trimmed_and_its_line_breaks_kept()
    {
        var tenant = await NewTenantAsync("cm-text");
        await InTenantAsync(tenant, async () =>
        {
            (await Manager.SendAsync(Ann, Bob, "  Two things:\r\n1. rods\n2. <b>tubing</b>  \n ")).Text.ShouldBe("Two things:\n1. rods\n2. <b>tubing</b>");
            (await Manager.SendAsync(Ann, Bob, new string('x', 2000))).Text.Length.ShouldBe(2000);
            (await Manager.SendAsync(Ann, Bob, "  " + new string('x', 2000) + "\n")).Text.Length.ShouldBe(2000);
        });
    }

    [Theory]
    [InlineData("", "WellStrap:Messages:Empty")]
    [InlineData("  \r\n\t ", "WellStrap:Messages:Empty")]
    [InlineData(null, "WellStrap:Messages:Empty")]
    public async Task Nothing_is_not_a_message(string? text, string code)
    {
        var tenant = await NewTenantAsync("cm-empty-" + (text?.Length ?? 99));
        await InTenantAsync(tenant, async () =>
        {
            (await CodeAsync(() => Manager.SendAsync(Ann, Bob, text!))).ShouldBe(code);
            (await Conversations.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Too_long_and_to_oneself_are_refused()
    {
        var tenant = await NewTenantAsync("cm-refused");
        await InTenantAsync(tenant, async () =>
        {
            (await CodeAsync(() => Manager.SendAsync(Ann, Bob, new string('x', 2001)))).ShouldBe("WellStrap:Messages:TooLong");
            (await CodeAsync(() => Manager.SendAsync(Ann, Ann, "note to self"))).ShouldBe("WellStrap:Messages:ToYourself");
            (await Conversations.GetCountAsync()).ShouldBe(0);
            (await Messages.GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task The_twenty_first_message_in_a_minute_waits()
    {
        var tenant = await NewTenantAsync("cm-fast");
        await InTenantAsync(tenant, async () =>
        {
            using (TestClock.At(Moment))
            {
                for (var i = 0; i < 20; i++)
                {
                    await Manager.SendAsync(Ann, i % 2 == 0 ? Bob : Cy, "message " + i);
                }

                (await CodeAsync(() => Manager.SendAsync(Ann, Bob, "one too many"))).ShouldBe("WellStrap:Messages:TooFast");
                // The limit is each person's own.
                await Manager.SendAsync(Bob, Ann, "what is all this?");
            }

            using (TestClock.At(Moment.AddSeconds(59)))
            {
                (await CodeAsync(() => Manager.SendAsync(Ann, Bob, "still too soon"))).ShouldBe("WellStrap:Messages:TooFast");
            }

            using (TestClock.At(Moment.AddSeconds(61)))
            {
                (await Manager.SendAsync(Ann, Bob, "sorry")).Text.ShouldBe("sorry");
            }
        });
    }

    [Fact]
    public async Task Sending_reads_it_for_the_sender_and_not_for_the_other()
    {
        var tenant = await NewTenantAsync("cm-read");
        await InTenantAsync(tenant, async () =>
        {
            var sent = await Manager.SendAsync(Ann, Bob, "hello");
            var conversation = await Conversations.GetAsync(sent.ConversationId);

            conversation.ReadThrough(Ann).ShouldBe(sent.SentUtc);
            conversation.ReadThrough(Bob).ShouldBeNull();

            conversation.MarkRead(Bob, sent.SentUtc);
            conversation.MarkRead(Bob, sent.SentUtc.AddMinutes(-5));
            conversation.ReadThrough(Bob).ShouldBe(sent.SentUtc);
            Should.Throw<EntityNotFoundException>(() => conversation.MarkRead(Cy, sent.SentUtc));
        });
    }

    [Fact]
    public async Task A_conversation_is_only_its_two_peoples()
    {
        var tenant = await NewTenantAsync("cm-mine");
        var other = await NewTenantAsync("cm-mine-other");
        var id = Guid.Empty;
        await InTenantAsync(tenant, async () =>
        {
            id = (await Manager.SendAsync(Ann, Bob, "between us")).ConversationId;

            (await Manager.MineAsync(id, Ann)).Id.ShouldBe(id);
            (await Manager.MineAsync(id, Bob)).Id.ShouldBe(id);
            await Should.ThrowAsync<EntityNotFoundException>(() => Manager.MineAsync(id, Cy));
            await Should.ThrowAsync<EntityNotFoundException>(() => Manager.MineAsync(Guid.NewGuid(), Ann));
        });

        // The same person's id in another tenant finds nothing.
        await InTenantAsync(other, async () => await Should.ThrowAsync<EntityNotFoundException>(() => Manager.MineAsync(id, Ann)));
    }

    [Fact]
    public async Task Starting_at_once_from_both_sides_makes_one_conversation()
    {
        var tenant = await NewTenantAsync("cm-race");
        await InTenantAsync(tenant, async () =>
        {
            // What each side does when it has looked and found none.
            var mine = await Manager.MakeAsync(Ann, Bob);
            var theirs = await Manager.MakeAsync(Bob, Ann);

            theirs.Id.ShouldBe(mine.Id);
            (await Conversations.GetCountAsync()).ShouldBe(1);

            // And a send after that goes through.
            (await Manager.SendAsync(Bob, Ann, "you first")).ConversationId.ShouldBe(mine.Id);
        });
    }

    [Fact]
    public async Task The_database_itself_refuses_a_second_conversation_for_a_pair()
    {
        var tenant = await NewTenantAsync("cm-index");
        await InTenantAsync(tenant, async () => await Manager.SendAsync(Ann, Bob, "hello"));

        await Should.ThrowAsync<Exception>(() => InTenantAsync(tenant, async () =>
            await Conversations.InsertAsync(new Conversation(Guid.NewGuid(), tenant, Bob, Ann), autoSave: true)));
    }

    [Fact]
    public async Task One_tenants_conversations_are_not_anothers_and_a_dedicated_tenants_are_in_its_own_database()
    {
        var shared = await NewTenantAsync("cm-shared");
        var dedicated = await NewTenantAsync("cm-dedicated", TenantTier.Dedicated);

        await InTenantAsync(shared, async () => await Manager.SendAsync(Ann, Bob, "shared"));
        await InTenantAsync(dedicated, async () =>
        {
            (await Messages.GetCountAsync()).ShouldBe(0);
            // The same two ids, as chance might have it: their own conversation here.
            await Manager.SendAsync(Ann, Bob, "ours");
            await Manager.SendAsync(Bob, Ann, "ours too");
        });

        await InTenantAsync(shared, async () => (await Messages.GetCountAsync()).ShouldBe(1));
        await using var connection = new SqliteConnection($"Data Source={Databases.PathFor("cm-dedicated")};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT (SELECT COUNT(*) FROM WsMessages) * 10 + (SELECT COUNT(*) FROM WsConversations)";
        ((long)(await command.ExecuteScalarAsync())!).ShouldBe(21);
    }
}

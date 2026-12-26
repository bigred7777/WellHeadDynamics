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

/// <summary>A person's one conversation with support: where it is kept, when it waits, and who has read what.</summary>
public class SupportManagerTests : WellsTestBase
{
    private SupportManager Manager => GetRequiredService<SupportManager>();
    private ConversationManager Between => GetRequiredService<ConversationManager>();
    private IRepository<SupportConversation, Guid> Conversations => GetRequiredService<IRepository<SupportConversation, Guid>>();
    private IRepository<SupportMessage, Guid> Messages => GetRequiredService<IRepository<SupportMessage, Guid>>();
    private IRepository<SupportRead, Guid> Reads => GetRequiredService<IRepository<SupportRead, Guid>>();
    private static readonly DateTime Moment = new(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Dana = Guid.NewGuid();
    private static readonly Guid Luis = Guid.NewGuid();

    private static Asker Rosa(Guid tenant, Guid? user = null, string name = "Rosa Castillo", string organization = "caprock") =>
        new(tenant, user ?? RosaId, name, organization, "Engineer", "r.castillo@caprock.example");

    private static readonly Guid RosaId = Guid.NewGuid();

    private static async Task<string> CodeAsync(Func<Task> action) => (await Should.ThrowAsync<BusinessException>(action)).Code!;

    private async Task<T> OnHostAsync<T>(Func<Task<T>> read)
    {
        using (CurrentTenant.Change(null))
        {
            return await WithUnitOfWorkAsync(read);
        }
    }

    private static async Task<long> CountInAsync(string path, string table)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task A_person_has_one_conversation_with_support_and_it_waits_from_the_first_unanswered_message()
    {
        var tenant = await NewTenantAsync("sp-waits");
        var asker = Rosa(tenant);
        Guid id = Guid.Empty;
        await InTenantAsync(tenant, async () =>
        {
            using (TestClock.At(Moment))
            {
                var first = await Manager.AskAsync(asker, "  The Failures report shows a well twice.\r\nIs that meant?  ");
                id = first.ConversationId;
                first.Text.ShouldBe("The Failures report shows a well twice.\nIs that meant?");
                first.FromSupport.ShouldBeFalse();
                first.SenderFirstName.ShouldBeNull();
            }

            using (TestClock.At(Moment.AddMinutes(10)))
            {
                (await Manager.AskAsync(asker, "Any news?")).ConversationId.ShouldBe(id);
            }

            var waiting = await Manager.OfPersonAsync(tenant, RosaId);
            waiting.ShouldNotBeNull();
            waiting.Id.ShouldBe(id);
            // The second question does not make the wait look shorter.
            waiting.WaitingSinceUtc.ShouldBe(Moment);
            waiting.LastMessageUtc.ShouldBe(Moment.AddMinutes(10));
            waiting.PersonReadThroughUtc.ShouldBe(Moment.AddMinutes(10));

            using (TestClock.At(Moment.AddMinutes(30)))
            {
                var answer = await Manager.AnswerAsync(id, Dana, "Dana", "It should count once. We are looking at it.");
                answer.FromSupport.ShouldBeTrue();
                answer.SenderFirstName.ShouldBe("Dana");
                answer.SenderId.ShouldBe(Dana);
            }

            var answered = await Manager.OfPersonAsync(tenant, RosaId);
            answered!.WaitingSinceUtc.ShouldBeNull();
            answered.LastMessageUtc.ShouldBe(Moment.AddMinutes(30));
            // The person has not read the answer yet.
            answered.PersonReadThroughUtc.ShouldBe(Moment.AddMinutes(10));

            using (TestClock.At(Moment.AddHours(2)))
            {
                await Manager.AskAsync(asker, "Thanks. One more thing.");
            }

            (await Manager.OfPersonAsync(tenant, RosaId))!.WaitingSinceUtc.ShouldBe(Moment.AddHours(2));
        });

        (await OnHostAsync(() => Conversations.GetCountAsync())).ShouldBe(1);
        (await OnHostAsync(() => Messages.CountAsync(x => x.ConversationId == id))).ShouldBe(4);
    }

    [Fact]
    public async Task The_person_is_remembered_as_last_seen()
    {
        var tenant = await NewTenantAsync("sp-seen");
        await InTenantAsync(tenant, async () =>
        {
            await Manager.AskAsync(Rosa(tenant), "first");
            await Manager.AskAsync(new Asker(tenant, RosaId, "Rosa Castillo-Vega", "caprock ridge", "Engineer, Foreman", "rosa@caprock.example"), "second");

            var conversation = (await Manager.OfPersonAsync(tenant, RosaId))!;
            conversation.PersonName.ShouldBe("Rosa Castillo-Vega");
            conversation.OrganizationName.ShouldBe("caprock ridge");
            conversation.RolesText.ShouldBe("Engineer, Foreman");
            conversation.Address.ShouldBe("rosa@caprock.example");
        });
    }

    [Fact]
    public async Task The_same_rules_hold_for_a_message_to_support_and_from_it()
    {
        var tenant = await NewTenantAsync("sp-rules");
        var asker = Rosa(tenant);
        await InTenantAsync(tenant, async () =>
        {
            (await CodeAsync(() => Manager.AskAsync(asker, "  \n "))).ShouldBe("WellStrap:Messages:Empty");
            (await CodeAsync(() => Manager.AskAsync(asker, new string('x', 2001)))).ShouldBe("WellStrap:Messages:TooLong");
            (await Manager.OfPersonAsync(tenant, RosaId)).ShouldBeNull();

            var id = (await Manager.AskAsync(asker, new string('x', 2000))).ConversationId;
            (await CodeAsync(() => Manager.AnswerAsync(id, Dana, "Dana", ""))).ShouldBe("WellStrap:Messages:Empty");
            (await CodeAsync(() => Manager.AnswerAsync(id, Dana, "Dana", new string('x', 2001)))).ShouldBe("WellStrap:Messages:TooLong");
            // There is nothing to answer where nobody has written.
            await Should.ThrowAsync<EntityNotFoundException>(() => Manager.AnswerAsync(Guid.NewGuid(), Dana, "Dana", "Hello, can we help?"));
        });
    }

    [Fact]
    public async Task Twenty_a_minute_counts_what_goes_to_support_and_to_people_together()
    {
        var tenant = await NewTenantAsync("sp-fast");
        var asker = Rosa(tenant);
        var other = Guid.NewGuid();
        await InTenantAsync(tenant, async () =>
        {
            Guid id;
            using (TestClock.At(Moment))
            {
                for (var i = 0; i < 12; i++)
                {
                    await Between.SendAsync(RosaId, other, "to a person " + i);
                }

                id = (await Manager.AskAsync(asker, "to support 0")).ConversationId;
                for (var i = 1; i < 8; i++)
                {
                    await Manager.AskAsync(asker, "to support " + i);
                }

                (await CodeAsync(() => Manager.AskAsync(asker, "one too many"))).ShouldBe("WellStrap:Messages:TooFast");
                (await CodeAsync(() => Between.SendAsync(RosaId, other, "one too many"))).ShouldBe("WellStrap:Messages:TooFast");

                // Support is held to it as well, each of them on their own.
                for (var i = 0; i < 20; i++)
                {
                    await Manager.AnswerAsync(id, Dana, "Dana", "answer " + i);
                }

                (await CodeAsync(() => Manager.AnswerAsync(id, Dana, "Dana", "one too many"))).ShouldBe("WellStrap:Messages:TooFast");
                await Manager.AnswerAsync(id, Luis, "Luis", "I will take it from here.");
            }

            using (TestClock.At(Moment.AddSeconds(62)))
            {
                await Manager.AskAsync(asker, "sorry about that");
            }
        });
    }

    [Theory]
    [InlineData("Dana Whitfield", "d.whitfield", "Dana")]
    [InlineData("  Dana   Whitfield ", "d.whitfield", "Dana")]
    [InlineData("Dana", "x", "Dana")]
    [InlineData("", "dana@wellhead.example", "Dana")]
    [InlineData(null, "luis.ortega", "Luis")]
    [InlineData("   ", "x", "X")]
    [InlineData(null, "ADMIN", "Admin")]
    [InlineData(null, "@.", "Support")]
    [InlineData(null, "", "Support")]
    public void A_first_name_is_found_for_any_account(string? name, string userName, string expected)
    {
        SupportManager.FirstName(name, userName).ShouldBe(expected);
    }

    [Fact]
    public async Task What_each_has_read_is_their_own()
    {
        var tenant = await NewTenantAsync("sp-reads");
        await InTenantAsync(tenant, async () =>
        {
            Guid id;
            using (TestClock.At(Moment))
            {
                id = (await Manager.AskAsync(Rosa(tenant), "hello")).ConversationId;
            }

            await Manager.MarkReadBySupportAsync(id, Dana, Moment);
            await Manager.MarkReadBySupportAsync(id, Dana, Moment.AddMinutes(-5));
            await Manager.MarkReadBySupportAsync(id, Dana, Moment);

            using (TestClock.At(Moment.AddMinutes(1)))
            {
                await Manager.AnswerAsync(id, Luis, "Luis", "hello back");
            }

            await Manager.MarkReadByPersonAsync(id, Moment.AddMinutes(1));
            await Manager.MarkReadByPersonAsync(id, Moment);
            (await Manager.OfPersonAsync(tenant, RosaId))!.PersonReadThroughUtc.ShouldBe(Moment.AddMinutes(1));
        });

        var reads = await OnHostAsync(() => Reads.GetListAsync());
        reads.Select(x => (x.HostUserId, x.ReadThroughUtc)).ShouldBe(new[] { (Dana, Moment), (Luis, Moment.AddMinutes(1)) }, ignoreOrder: true);
    }

    [Fact]
    public async Task A_dedicated_tenants_question_is_kept_with_the_host_and_not_in_its_own_database()
    {
        var dedicated = await NewTenantAsync("sp-dedicated", TenantTier.Dedicated);
        var shared = await NewTenantAsync("sp-shared");
        var before = await CountInAsync(Databases.PathFor("host"), "WsSupportMessages");
        Guid id = Guid.Empty;

        await InTenantAsync(dedicated, async () =>
        {
            id = (await Manager.AskAsync(Rosa(dedicated), "from a database of our own")).ConversationId;
            await Manager.AskAsync(Rosa(dedicated), "and again");
            await Manager.AnswerAsync(id, Dana, "Dana", "we have it");
            await Manager.MarkReadBySupportAsync(id, Dana, DateTime.UtcNow);
            (await Manager.OfPersonAsync(dedicated, RosaId))!.Id.ShouldBe(id);
        });

        // The same account id in another tenant, as chance might have it, is another person with their own conversation.
        await InTenantAsync(shared, async () =>
        {
            (await Manager.OfPersonAsync(shared, RosaId)).ShouldBeNull();
            (await Manager.AskAsync(Rosa(shared), "from the shared database")).ConversationId.ShouldNotBe(id);
        });

        (await CountInAsync(Databases.PathFor("host"), "WsSupportMessages")).ShouldBe(before + 4);
        (await CountInAsync(Databases.PathFor("sp-dedicated"), "WsSupportMessages")).ShouldBe(0);
        (await CountInAsync(Databases.PathFor("sp-dedicated"), "WsSupportConversations")).ShouldBe(0);
        (await CountInAsync(Databases.PathFor("sp-dedicated"), "WsSupportReads")).ShouldBe(0);
    }

    [Fact]
    public async Task Asking_at_once_from_two_pages_makes_one_conversation()
    {
        var tenant = await NewTenantAsync("sp-race");
        await InTenantAsync(tenant, async () =>
        {
            var mine = await Manager.MakeAsync(Rosa(tenant));
            var again = await Manager.MakeAsync(Rosa(tenant));

            again.Id.ShouldBe(mine.Id);
        });

        await Should.ThrowAsync<Exception>(() => OnHostAsync(async () =>
            await Conversations.InsertAsync(new SupportConversation(Guid.NewGuid(), Rosa(tenant)), autoSave: true)));
    }
}

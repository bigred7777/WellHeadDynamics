using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Messaging;
using WellheadDynamics.WellStrap.Permissions;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>Writing to support, as a person of a tenant sees it.</summary>
public class SupportFromTheTenantTests : SupportTestBase
{
    [Fact]
    public async Task Support_is_always_at_the_head_of_the_list_and_empty_until_written_to()
    {
        var tenant = await ChicagoTenantAsync("st-empty");
        var rosa = await PersonOfAsync(tenant, "r.castillo", "Rosa", "Castillo", "Engineer");

        var list = await AsPersonAsync(tenant, rosa, () => Service.GetListAsync());
        list.Support.ShouldNotBeNull();
        list.Support.LastText.ShouldBe("");
        list.Support.LastAtText.ShouldBe("");
        list.Support.Unread.ShouldBe(0);
        list.Conversations.ShouldBeEmpty();

        var open = await AsPersonAsync(tenant, rosa, () => Service.GetSupportAsync(null));
        open.Messages.ShouldBeEmpty();
        open.HasEarlier.ShouldBeFalse();
        (await AsPersonAsync(tenant, rosa, () => Service.GetSupportNewAsync(null))).ShouldBeEmpty();
        // Nothing was made by looking.
        await AsPersonAsync(tenant, rosa, async () =>
        {
            await Service.MarkSupportReadAsync();
            return true;
        });
        (await KeptAsync(tenant, rosa)).ShouldBeNull();
    }

    [Fact]
    public async Task A_question_and_its_answer_as_the_person_sees_them()
    {
        var tenant = await ChicagoTenantAsync("st-answer");
        var rosa = await PersonOfAsync(tenant, "r.castillo", "Rosa", "Castillo", "Engineer");
        var dana = await SupportPersonAsync("dana.whitfield", "Dana", "Whitfield");
        Guid id;

        using (TestClock.At(Monday.AddDays(-1)))
        {
            var sent = await AskAsync(tenant, rosa, "  The Failures report shows a well twice.  ");
            sent.Messages.Select(x => (x.Mine, x.From, x.Text)).ShouldBe(new[] { (true, (string?)null, "The Failures report shows a well twice.") });
            id = (await KeptAsync(tenant, rosa))!.Id;
        }

        using (TestClock.At(Monday))
        {
            var list = await AsPersonAsync(tenant, rosa, () => Service.GetListAsync());
            list.Support.LastText.ShouldBe("The Failures report shows a well twice.");
            list.Support.LastIsMine.ShouldBeTrue();
            list.Support.LastFrom.ShouldBeNull();
            list.Support.LastAtText.ShouldBe("Sun");
            list.Support.Unread.ShouldBe(0);
            (await AsPersonAsync(tenant, rosa, () => Service.GetUnreadCountAsync())).ShouldBe(0);

            await AsSupportAsync(dana, () => Inbox.AnswerAsync(id, new SendTextDto { Text = "It should count once.\nWe are looking at it." }));
        }

        using (TestClock.At(Monday.AddMinutes(5)))
        {
            (await AsPersonAsync(tenant, rosa, () => Service.GetUnreadCountAsync())).ShouldBe(1);
            var list = await AsPersonAsync(tenant, rosa, () => Service.GetListAsync());
            list.Support.Unread.ShouldBe(1);
            list.Support.LastFrom.ShouldBe("Support · Dana");
            list.Support.LastIsMine.ShouldBeFalse();
            list.Support.LastText.ShouldBe("It should count once. We are looking at it.");
            list.Support.LastAtText.ShouldBe("9:40 AM");

            // Asking for what is new does not read it.
            var news = await AsPersonAsync(tenant, rosa, () => Service.GetSupportNewAsync(null));
            news.Count.ShouldBe(2);
            (await AsPersonAsync(tenant, rosa, () => Service.GetUnreadCountAsync())).ShouldBe(1);

            var open = await AsPersonAsync(tenant, rosa, () => Service.GetSupportAsync(null));
            open.Messages.Select(x => (x.Mine, x.From, x.Text, x.AtText, x.DayText)).ShouldBe(new[]
            {
                (true, (string?)null, "The Failures report shows a well twice.", "9:40 AM", "Yesterday"),
                (false, "Support · Dana", "It should count once.\nWe are looking at it.", "9:40 AM", "Today")
            });
            (await AsPersonAsync(tenant, rosa, () => Service.GetUnreadCountAsync())).ShouldBe(0);

            var after = await AsPersonAsync(tenant, rosa, () => Service.GetSupportNewAsync(open.Messages[0].Id));
            after.Select(x => x.Text).ShouldBe(new[] { "It should count once.\nWe are looking at it." });
            await Should.ThrowAsync<EntityNotFoundException>(() => AsPersonAsync(tenant, rosa, () => Service.GetSupportNewAsync(Guid.NewGuid())));
        }
    }

    [Fact]
    public async Task What_the_person_is_sent_says_nothing_of_who_answered_but_a_first_name()
    {
        var tenant = await ChicagoTenantAsync("st-who");
        var rosa = await PersonOfAsync(tenant, "r.castillo");
        var dana = await SupportPersonAsync("dana.whitfield.secret", "Dana", "Whitfield-Secret");
        await AskAsync(tenant, rosa, "hello");
        var id = (await KeptAsync(tenant, rosa))!.Id;
        await AsSupportAsync(dana, () => Inbox.AnswerAsync(id, new SendTextDto { Text = "hello back" }));

        var everything = JsonSerializer.Serialize(new object[]
        {
            await AsPersonAsync(tenant, rosa, () => Service.GetListAsync()),
            await AsPersonAsync(tenant, rosa, () => Service.GetSupportAsync(null)),
            await AsPersonAsync(tenant, rosa, () => Service.GetSupportNewAsync(null)),
            await AskAsync(tenant, rosa, "thanks")
        });

        everything.ShouldContain("Support \\u00B7 Dana");
        everything.ShouldNotContain(dana.ToString(), Case.Insensitive);
        everything.ShouldNotContain(dana.ToString("N"), Case.Insensitive);
        everything.ShouldNotContain("secret", Case.Insensitive);
        everything.ShouldNotContain("wellhead.example", Case.Insensitive);
        typeof(SupportMessageDto).GetProperties().Select(x => x.Name).ShouldBe(new[] { "Id", "Mine", "From", "Text", "AtText", "DayText" }, ignoreOrder: true);
    }

    [Fact]
    public async Task Each_person_has_their_own_conversation_with_support()
    {
        var tenant = await ChicagoTenantAsync("st-own");
        var elsewhere = await ChicagoTenantAsync("st-own-other");
        var rosa = await PersonOfAsync(tenant, "r.castillo");
        var mika = await PersonOfAsync(tenant, "m.tanaka");
        var stranger = await PersonOfAsync(elsewhere, "s.tranger");
        var dana = await SupportPersonAsync("dana");

        var mine = await AskAsync(tenant, rosa, "rosa's question");
        var id = (await KeptAsync(tenant, rosa))!.Id;
        await AsSupportAsync(dana, () => Inbox.AnswerAsync(id, new SendTextDto { Text = "rosa's answer" }));

        foreach (var (where, who) in new[] { (tenant, mika), (elsewhere, stranger) })
        {
            (await AsPersonAsync(where, who, () => Service.GetSupportAsync(null))).Messages.ShouldBeEmpty();
            (await AsPersonAsync(where, who, () => Service.GetSupportNewAsync(null))).ShouldBeEmpty();
            (await AsPersonAsync(where, who, () => Service.GetUnreadCountAsync())).ShouldBe(0);
            (await AsPersonAsync(where, who, () => Service.GetListAsync())).Support.LastText.ShouldBe("");
            // One of Rosa's messages is no place for another person to read on from.
            await Should.ThrowAsync<EntityNotFoundException>(() => AsPersonAsync(where, who, () => Service.GetSupportNewAsync(mine.Messages[0].Id)));
            await Should.ThrowAsync<EntityNotFoundException>(() => AsPersonAsync(where, who, () => Service.GetSupportAsync(mine.Messages[0].Id)));
        }

        (await AskAsync(tenant, mika, "mika's question")).Messages.Select(x => x.Text).ShouldBe(new[] { "mika's question" });
        (await AsPersonAsync(tenant, rosa, () => Service.GetSupportAsync(null))).Messages.Select(x => x.Text).ShouldBe(new[] { "rosa's question", "rosa's answer" });
    }

    [Fact]
    public async Task Writing_to_support_keeps_the_rules_of_any_message()
    {
        var tenant = await ChicagoTenantAsync("st-rules");
        var rosa = await PersonOfAsync(tenant, "r.castillo");

        (await Should.ThrowAsync<BusinessException>(() => AskAsync(tenant, rosa, " "))).Code.ShouldBe("WellStrap:Messages:Empty");
        (await Should.ThrowAsync<BusinessException>(() => AskAsync(tenant, rosa, new string('x', 2001)))).Code.ShouldBe("WellStrap:Messages:TooLong");

        await InTenantAsync(tenant, async () =>
        {
            using (Permissions.Deny(WellStrapPermissions.Messages))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetSupportAsync(null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.GetSupportNewAsync(null)));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.SendToSupportAsync(new SendTextDto { Text = "x" })));
                await Should.ThrowAsync<AbpAuthorizationException>(() => AsAsync(rosa, () => Service.MarkSupportReadAsync()));
            }
        });

        // A host user has the inbox, not a conversation with support.
        (await Should.ThrowAsync<BusinessException>(() => AsAsync(Guid.NewGuid(), () => Service.GetSupportAsync(null)))).Code.ShouldBe("WellStrap:Messages:TenantOnly");
        (await Should.ThrowAsync<BusinessException>(() => AsAsync(Guid.NewGuid(), () => Service.SendToSupportAsync(new SendTextDto { Text = "x" })))).Code.ShouldBe("WellStrap:Messages:TenantOnly");
    }

    [Fact]
    public async Task Support_knows_who_is_asking()
    {
        var tenant = await ChicagoTenantAsync("st-asker");
        var rosa = await PersonOfAsync(tenant, "r.castillo", "Rosa", "Castillo", "Engineer");

        await AskAsync(tenant, rosa, "hello");

        var kept = (await KeptAsync(tenant, rosa))!;
        kept.PersonName.ShouldBe("Rosa Castillo");
        kept.OrganizationName.ShouldBe("st-asker");
        kept.RolesText.ShouldBe("Engineer");
        kept.Address.ShouldBe("r.castillo@example.test");
    }
}

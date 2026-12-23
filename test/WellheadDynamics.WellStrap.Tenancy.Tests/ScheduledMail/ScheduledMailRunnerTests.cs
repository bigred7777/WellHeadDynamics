using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Shouldly;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>When a scheduled mail is sent, and that it is sent once.</summary>
public class ScheduledMailRunnerTests : ScheduledMailTestBase
{
    [Fact]
    public async Task A_mail_that_is_due_goes_once_to_its_owner()
    {
        var tenant = await TenantAsync("smr-due");
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var mail = await AddAsync(ann, TodayMail());

            (await RunAsync(-1)).ShouldBe(0);
            Sent.ShouldBeEmpty();

            (await RunAsync(2)).ShouldBe(1);
            var message = Sent.Single();
            message.To.ShouldBe("ann@example.test");
            message.Subject.ShouldBe("Today at smr-due: nothing to show");
            message.Html.ShouldContain("sent by WellStrap because you scheduled it.");
            message.Text.ShouldContain("Change or stop it in My mail: ");

            var sent = (await RecordAsync()).Single();
            (sent.ScheduledMailId, sent.UserId, sent.What, sent.Slot, sent.AtUtc, sent.Outcome, sent.Note)
                .ShouldBe((mail.Id, ann, "Today", Slot, After(2), MailOutcome.Sent, "nothing to show"));
            (await StoredAsync(mail)).DealtWithThrough.ShouldBe(Slot);

            // The same minute, five minutes on, and that evening: nothing more.
            (await RunAsync(2)).ShouldBe(0);
            (await RunAsync(7)).ShouldBe(0);
            (await RunAsync(900)).ShouldBe(0);
            Sent.Count.ShouldBe(1);
            (await RecordAsync()).Count.ShouldBe(1);
        });
    }

    [Theory]
    [InlineData(15, MailOutcome.Sent, null)]
    [InlineData(16, MailOutcome.SentLate, "Sent late; it was due at 6:00 AM. ")]
    [InlineData(720, MailOutcome.SentLate, "Sent late; it was due at 6:00 AM. ")]
    public async Task A_mail_found_late_is_sent_and_said_to_be_late(int minutes, MailOutcome outcome, string? note)
    {
        var tenant = await TenantAsync($"smr-late-{minutes}");
        await InTenantAsync(tenant, async () =>
        {
            await AddAsync(await UserAsync("ann"), TodayMail());

            (await RunAsync(minutes)).ShouldBe(1);

            var sent = (await RecordAsync()).Single();
            sent.Outcome.ShouldBe(outcome);
            sent.Note.ShouldBe($"{note}nothing to show");
        });
    }

    [Fact]
    public async Task A_mail_found_more_than_twelve_hours_late_is_missed_and_days_stopped_are_one_line()
    {
        var tenant = await TenantAsync("smr-missed");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail(), madeDaysAgo: 3);

            (await RunAsync(721)).ShouldBe(0);

            Sent.ShouldBeEmpty();
            var missed = (await RecordAsync()).Single();
            (missed.Slot, missed.Outcome, missed.Note).ShouldBe((Slot, MailOutcome.Missed, "The site was not running when this was due."));
            (await StoredAsync(mail)).DealtWithThrough.ShouldBe(Slot);
            (await RunAsync(722)).ShouldBe(0);
            (await RecordAsync()).Count.ShouldBe(1);
        });

        var other = await TenantAsync("smr-stopped");
        await InTenantAsync(other, async () =>
        {
            // Stopped for three days and started five minutes after this morning's slot: one message, not three.
            await AddAsync(await UserAsync("bob"), TodayMail(), madeDaysAgo: 3);

            (await RunAsync(5)).ShouldBe(1);

            (await RecordAsync()).Single().Outcome.ShouldBe(MailOutcome.Sent);
        });
    }

    [Fact]
    public async Task The_slot_is_marked_before_anything_is_sent()
    {
        var tenant = await TenantAsync("smr-marked");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail());
            DateTime? markedWhenSending = null;
            Mail.Provider.Before = async () => markedWhenSending = (await StoredAsync(mail)).DealtWithThrough;

            await RunAsync(2);

            markedWhenSending.ShouldBe(Slot);
        });
    }

    [Fact]
    public async Task A_send_that_fails_is_tried_once_more_an_hour_later()
    {
        var tenant = await TenantAsync("smr-retry");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail());
            Mail.Provider.Throws = new MailNotSentException(MailFaultKind.CouldNotReach, "connection refused by 10.0.0.1");

            (await RunAsync(2)).ShouldBe(0);

            var failed = (await RecordAsync()).Single();
            (failed.Outcome, failed.Note).ShouldBe((MailOutcome.NotSent, "The mail service could not be reached. It will be tried once more."));
            var stored = await StoredAsync(mail);
            (stored.DealtWithThrough, stored.RetryOf, stored.RetryNotBefore).ShouldBe((Slot, Slot, After(62)));

            // Not before the hour is up, even with the service back.
            Mail.Provider.Throws = null;
            (await RunAsync(61)).ShouldBe(0);
            Sent.ShouldBeEmpty();

            (await RunAsync(62)).ShouldBe(1);
            Sent.Single().Text.ShouldContain("worked out at 7:02 AM");
            var second = (await RecordAsync()).Last();
            (second.Slot, second.Outcome, second.Note).ShouldBe((Slot, MailOutcome.SentLate, "Second try. nothing to show"));
            (await StoredAsync(mail)).RetryOf.ShouldBeNull();
            (await RunAsync(130)).ShouldBe(0);
            (await RecordAsync()).Count.ShouldBe(2);
        });
    }

    [Fact]
    public async Task A_second_failure_ends_it()
    {
        var tenant = await TenantAsync("smr-twice");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail());
            Mail.Provider.Throws = new InvalidOperationException("secret detail");

            await RunAsync(2);
            (await RunAsync(62)).ShouldBe(0);

            var record = await RecordAsync();
            record.Select(x => x.Outcome).ShouldBe(new[] { MailOutcome.NotSent, MailOutcome.NotSent });
            record[0].Note.ShouldBe("The mail service did not take the message. It will be tried once more.");
            record[1].Note.ShouldBe("Second try. The mail service did not take the message.");
            (await StoredAsync(mail)).RetryOf.ShouldBeNull();

            Mail.Provider.Throws = null;
            (await RunAsync(200)).ShouldBe(0);
            (await RecordAsync()).Count.ShouldBe(2);
        });
    }

    [Fact]
    public async Task A_new_slot_takes_the_place_of_a_try_still_owed()
    {
        var tenant = await TenantAsync("smr-supersede");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail(), madeDaysAgo: 2);
            Mail.Provider.Throws = new MailNotSentException(MailFaultKind.TookTooLong, "timed out");
            // Yesterday's failed late in its day; today's is due before the hour is up.
            (await RunAsync(-1440 + 700)).ShouldBe(0);
            (await RunAsync(-1440 + 705)).ShouldBe(0);
            Mail.Provider.Throws = null;

            (await RunAsync(2)).ShouldBe(1);
            (await RunAsync(120)).ShouldBe(0);

            (await RecordAsync()).Select(x => (x.Slot, x.Outcome)).ShouldBe(new[] { ((DateTime?)Slot.AddDays(-1), MailOutcome.NotSent), (Slot, MailOutcome.Sent) });
            (await StoredAsync(mail)).RetryOf.ShouldBeNull();
        });
    }

    [Fact]
    public async Task A_Today_with_nothing_on_it_is_skipped_only_when_asked()
    {
        var tenant = await TenantAsync("smr-empty");
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var bob = await UserAsync("bob");
            await AddAsync(ann, TodayMail(skipEmpty: true));
            await AddAsync(bob, TodayMail());

            (await RunAsync(2)).ShouldBe(1);

            Sent.Single().To.ShouldBe("bob@example.test");
            var record = await RecordAsync();
            record.Single(x => x.UserId == ann).Outcome.ShouldBe(MailOutcome.SkippedEmpty);
            record.Single(x => x.UserId == ann).Note.ShouldBe("Nothing to show, so it was not sent.");
            record.Single(x => x.UserId == bob).Outcome.ShouldBe(MailOutcome.Sent);
        });
    }

    [Fact]
    public async Task With_the_switch_off_nothing_is_sent_or_recorded_and_what_passed_is_not_sent_later()
    {
        var tenant = await TenantAsync("smr-off");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail());
            await SwitchAsync(false);

            (await RunAsync(2)).ShouldBe(0);
            Sent.ShouldBeEmpty();
            (await RecordAsync()).ShouldBeEmpty();

            await SwitchAsync(true);
            (await RunAsync(10)).ShouldBe(0);
            Sent.ShouldBeEmpty();
            (await RecordAsync()).ShouldBeEmpty();

            // Tomorrow's goes as usual.
            (await RunAsync(1442)).ShouldBe(1);
            (await StoredAsync(mail)).DealtWithThrough.ShouldBe(Slot.AddDays(1));
        });
    }

    [Fact]
    public async Task With_no_way_of_sending_mail_nothing_is_sent_or_recorded()
    {
        var tenant = await TenantAsync("smr-noprovider");
        await InTenantAsync(tenant, async () =>
        {
            await AddAsync(await UserAsync("ann"), TodayMail());
            Mail.IsSetUp = false;

            (await RunAsync(2)).ShouldBe(0);
            Mail.IsSetUp = true;
            (await RunAsync(10)).ShouldBe(0);

            Sent.ShouldBeEmpty();
            (await RecordAsync()).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task A_mail_whose_owner_cannot_be_mailed_is_not_sent_and_the_next_still_goes()
    {
        var tenant = await TenantAsync("smr-owner");
        await InTenantAsync(tenant, async () =>
        {
            var gone = Guid.NewGuid();
            var idle = await UserAsync("idle", active: false);
            var ann = await UserAsync("ann");
            await AddAsync(gone, TodayMail());
            await AddAsync(idle, TodayMail());
            await AddAsync(ann, TodayMail());

            (await RunAsync(2)).ShouldBe(1);

            Sent.Single().To.ShouldBe("ann@example.test");
            var record = await RecordAsync();
            foreach (var user in new[] { gone, idle })
            {
                var line = record.Single(x => x.UserId == user);
                (line.Outcome, line.Note).ShouldBe((MailOutcome.NotSent, "The account it belongs to is not active."));
            }

            // Nothing is owed: an hour on, they are not tried again.
            (await RunAsync(70)).ShouldBe(0);
            (await RecordAsync()).Count.ShouldBe(3);
        });
    }

    [Fact]
    public async Task Send_now_sends_and_records_and_leaves_the_schedule_alone()
    {
        var tenant = await TenantAsync("smr-now");
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var mail = await AddAsync(ann, TodayMail(skipEmpty: true));
            var before = (await StoredAsync(mail)).DealtWithThrough;

            var sent = await SendNowAsync(mail, -200);

            // Asked for by hand, it is sent even with nothing on it.
            (sent.Slot, sent.AtUtc, sent.Outcome, sent.Note).ShouldBe((null, After(-200), MailOutcome.Sent, "nothing to show"));
            Sent.Single().To.ShouldBe("ann@example.test");
            (await RecordAsync()).Single().Id.ShouldBe(sent.Id);
            (await StoredAsync(mail)).DealtWithThrough.ShouldBe(before);

            // And the morning's still goes.
            (await RunAsync(2)).ShouldBe(0);
            (await RecordAsync()).Last().Outcome.ShouldBe(MailOutcome.SkippedEmpty);

            Mail.Provider.Throws = new MailNotSentException(MailFaultKind.RecipientRefused, "550 no such user");
            var failed = await SendNowAsync(mail, 30);
            (failed.Outcome, failed.Note).ShouldBe((MailOutcome.NotSent, "The mail service refused your address."));

            (await StoredAsync(mail)).RetryOf.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Every_tenant_gets_its_own_and_a_dedicated_tenants_is_recorded_in_its_own_database()
    {
        var shared = await TenantAsync("smr-shared");
        var dedicated = await TenantAsync("smr-dedicated", TenantTier.Dedicated);
        var quiet = await TenantAsync("smr-quiet");
        await InTenantAsync(shared, async () => await AddAsync(await UserAsync("ann"), TodayMail()));
        await InTenantAsync(dedicated, async () => await AddAsync(await UserAsync("bob"), TodayMail()));
        await InTenantAsync(quiet, async () => await AddAsync(await UserAsync("cal"), TodayMail()));
        // On its own: a unit of work that has read the tenant's settings puts back what it read when it ends.
        await InTenantAsync(quiet, async () => await SwitchAsync(false));

        using (TestClock.At(After(2)))
        {
            (await Runner.RunEveryTenantAsync()).ShouldBe(2);
        }

        Sent.Select(x => (x.To, x.Subject)).OrderBy(x => x.To).ShouldBe(new[]
        {
            ("ann@example.test", "Today at smr-shared: nothing to show"), ("bob@example.test", "Today at smr-dedicated: nothing to show")
        });
        await InTenantAsync(shared, async () => (await RecordAsync()).Count.ShouldBe(1));
        await InTenantAsync(quiet, async () => (await RecordAsync()).ShouldBeEmpty());

        await using var connection = new SqliteConnection($"Data Source={Databases.PathFor("smr-dedicated")};Mode=ReadOnly");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM WsMailSends";
        ((long)(await command.ExecuteScalarAsync())!).ShouldBe(1);
    }

    [Fact]
    public async Task A_tenant_that_has_been_deactivated_is_sent_nothing()
    {
        var closed = await TenantAsync("smr-closed");
        var open = await TenantAsync("smr-open");
        await InTenantAsync(closed, async () => await AddAsync(await UserAsync("ann"), TodayMail()));
        await InTenantAsync(open, async () => await AddAsync(await UserAsync("bob"), TodayMail()));
        await GetRequiredService<ITenantAdminAppService>().DeactivateAsync(closed);

        using (TestClock.At(After(2)))
        {
            (await Runner.RunEveryTenantAsync()).ShouldBe(1);
        }

        Sent.Single().To.ShouldBe("bob@example.test");
        await InTenantAsync(closed, async () => (await RecordAsync()).ShouldBeEmpty());
    }

    [Fact]
    public async Task One_tenant_that_breaks_does_not_stop_the_others()
    {
        var before = await TenantAsync("smr-a-fine");
        var broken = await TenantAsync("smr-m-broken", TenantTier.Dedicated);
        var after = await TenantAsync("smr-z-fine");
        await InTenantAsync(before, async () => await AddAsync(await UserAsync("ann"), TodayMail()));
        await InTenantAsync(broken, async () => await AddAsync(await UserAsync("bob"), TodayMail()));
        await InTenantAsync(after, async () => await AddAsync(await UserAsync("cal"), TodayMail()));
        await using (var connection = new SqliteConnection($"Data Source={Databases.PathFor("smr-m-broken")}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE WsScheduledMails";
            await command.ExecuteNonQueryAsync();
        }

        using (TestClock.At(After(2)))
        {
            (await Runner.RunEveryTenantAsync()).ShouldBe(2);
        }

        Sent.Select(x => x.To).OrderBy(x => x).ShouldBe(new[] { "ann@example.test", "cal@example.test" });
    }

    [Fact]
    public async Task The_record_is_kept_ninety_days()
    {
        var tenant = await TenantAsync("smr-forget");
        await InTenantAsync(tenant, async () =>
        {
            var mail = await AddAsync(await UserAsync("ann"), TodayMail(), madeDaysAgo: 95);
            foreach (var daysAgo in new[] { 91, 90, 89, 1 })
            {
                await SendNowAsync(mail, 2 - daysAgo * 1440);
            }

            using (TestClock.At(After(2)))
            {
                (await Runner.ForgetOldAsync()).ShouldBe(1);
                (await Runner.ForgetOldAsync()).ShouldBe(0);
            }

            (await RecordAsync()).Count.ShouldBe(3);
        });
    }
}

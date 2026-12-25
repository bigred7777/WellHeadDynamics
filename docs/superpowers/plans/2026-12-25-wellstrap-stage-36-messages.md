# Stage 36: Messages — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task, inline. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** People of one tenant can write to each other and to support from inside the product, and host users with a Support role answer from one inbox.

**Architecture:** Two small domains side by side in `Messaging`: tenant conversations (two tables with the tenant's data) and support conversations (three tables in the host database, entities that are not multi-tenant and are always read and written with the host as the current tenant). Each has a manager holding the rules and an app service. The web pages ask on a timer (TanStack Query `refetchInterval`, off while the tab is hidden); nothing stays connected.

**Tech Stack:** ABP 11 / .NET 11, EF Core, React 19 + TanStack Query/Router, Vitest + msw, xUnit + Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-25-wellstrap-stage-36-messages-design.md`

## Global Constraints

- A message: plain text, trimmed, 1 to 2,000 characters (`MessagingConsts.MaxTextLength = 2000`), line breaks kept, never changed or deleted.
- At most 20 messages a minute per sender (`MaxPerMinute = 20`), counted over both kinds of conversation.
- A conversation that is not the caller's answers `EntityNotFoundException`, the same as one that does not exist.
- One conversation per pair of people in a tenant, whichever starts it; one support conversation per person.
- Support never writes first, and a tenant's person is never given a support person's id, user name or address: only "Support · {first name}".
- Permissions: `WellStrap.Messages` (tenant side), `WellStrap.Support` (host side). The Support role holds only `WellStrap.Support`.
- Intervals: 5 s for an open conversation, 30 s for counts; one place in the web code.
- Times shown are by the tenant's clock for a tenant's person and by the server's default zone on the host side, as the host pages already do.
- Error codes `WellStrap:Messages:<Rule>` with sentences in `en.json`.
- No real agency, form, state or equipment maker is named. The old system is "research data" and nothing from it enters the repository.
- Tests first; a test that passes on first run is confirmed by breaking the code on purpose, or reported as not seen failing.
- Test filters use `FullyQualifiedName~`. No edits while the full suite runs.

## Review Focus

1. **Reading across the line**: a third person of the tenant, a person of another tenant, and a host user without Support, each asking for a conversation by its id, its messages, "what is new", or marking it read. Expected: not found, every route. (Tasks 3, 5)
2. **What support's answer carries to the tenant**: the JSON a tenant's person receives must hold no host user id, user name or address. (Task 5)
3. **The same pair starting at once from both sides**: one conversation, not two. (Task 2)
4. **A person removed or made inactive, or who has lost Messages**: listed under their name, cannot be written to, and their old messages still read. (Task 3)
5. **A page left open**: the count request is one query and touches no message text; the timers stop when the tab is hidden. (Tasks 3, 6)

---

### Task 1: Permissions, the Support role, and Messages for the starter roles

**Files:**
- Modify: `WellStrapPermissions.cs`, `WellStrapPermissionDefinitionProvider.cs`, `StarterRoles.cs`, `StarterRolesDataSeedContributor.cs`, `WellStrapSettings.cs`, `WellStrapSettingDefinitionProvider.cs`
- Create: `src/WellheadDynamics.WellStrap.Domain/Identity/SupportRoleDataSeedContributor.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Identity/StarterRolesTests.cs` (extend), `test/WellheadDynamics.WellStrap.Tenancy.Tests/Messaging/SupportRoleTests.cs`

**Interfaces:**
- Produces: `WellStrapPermissions.Messages = "WellStrap.Messages"` (tenant side), `WellStrapPermissions.Support = "WellStrap.Support"` (host side); `StarterRoles.Later`: permissions added to the starter roles after a tenant may already have them, as `(string Permission, string[] Roles)`, first entry Messages for all five; setting `WellStrap.StarterPermissionsOffered` (a `|` list of permissions already offered to this tenant); `SupportRoleDataSeedContributor.RoleName = "Support"`.

- [ ] **Step 1: Write the failing tests:** a new tenant's five starter roles each hold Messages; a tenant whose roles were made before (seed, then revoke Messages from all and clear the setting) gets it on the next seed, once: revoking it from Pumper afterwards and seeding again leaves it revoked; a role the tenant deleted is not recreated by this; a role the tenant made itself is not touched; on the host side after seeding there is a role "Support" holding exactly `WellStrap.Support`; seeding again makes no second one; a host role already named "Support" is left as it is; the two permissions are defined on the right sides.
- [ ] **Step 2: Run** `t test/WellheadDynamics.WellStrap.Tenancy.Tests --filter "FullyQualifiedName~StarterRoles|FullyQualifiedName~SupportRole"`. Expected: does not compile.
- [ ] **Step 3: Implement.** New roles in `StarterRoles.All` carry Messages in their own lists; `Later` is for tenants that already have the roles.
- [ ] **Step 4: Run.** Expected: pass. **Step 5: Commit** "Stage 36: the Messages and Support permissions, and the Support role".

### Task 2: Conversations between two people

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain.Shared/Messaging/MessagingConsts.cs`
- Create: `src/WellheadDynamics.WellStrap.Domain/Messaging/Conversation.cs`, `Message.cs`, `ConversationManager.cs`, `SendingLimit.cs`
- Modify: `WellStrapDbContext.cs` (tables `WsConversations`, `WsMessages`), `WellStrapDomainErrorCodes.cs`, `en.json`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Messaging/ConversationManagerTests.cs`

**Interfaces:**
- Produces:
  - `Conversation : AggregateRoot<Guid>, IMultiTenant { LowUserId, HighUserId, LowReadThroughUtc, HighReadThroughUtc, LastMessageUtc }` with `bool Has(Guid user)`, `Guid Other(Guid user)`, `DateTime? ReadThrough(Guid user)`, `void MarkRead(Guid user, DateTime utc)`. The pair is kept ordered, with a unique index on `(TenantId, LowUserId, HighUserId)`.
  - `Message : Entity<Guid>, IMultiTenant { ConversationId, SenderId, Text, SentUtc }`, index `(ConversationId, SentUtc)`.
  - `ConversationManager.SendAsync(Guid from, Guid to, string text) : Task<Message>`: finds or makes the pair's conversation, adds the message, marks it read for the sender. Throws `WellStrap:Messages:Empty`, `TooLong`, `ToYourself`, `TooFast`.
  - `ConversationManager.MineAsync(Guid conversationId, Guid user) : Task<Conversation>`: throws `EntityNotFoundException` unless the user is one of the two.
  - `SendingLimit.CheckAsync(Guid sender)`: counts the sender's messages of the last minute in both message tables; `TooFast` at 20.
  - `MessagingConsts { MaxTextLength = 2000, MaxPerMinute = 20, PageSize = 50, PreviewLength = 80 }`.
  - Sentences: Empty "Write something to send.", TooLong "A message can be up to 2,000 characters.", ToYourself "Choose someone else to write to.", TooFast "You are sending messages very quickly. Wait a moment and try again.", Gone "That person can no longer be written to.", TenantOnly "Messages between people belong to an organization.", NotWritten "Support answers people who have written; it cannot write first."

- [ ] **Step 1: Write the failing tests:** A writes to B and then B to A: one conversation, two messages in order; text is trimmed and inner line breaks kept; empty, whitespace, 2,001 characters, to oneself each refused, and 2,000 accepted; the 21st message inside a minute is refused and one a minute later goes (`TestClock`); sending marks the conversation read for the sender and leaves it unread for the other; `MarkRead` never moves back; `MineAsync` for a third user throws not found; the pair's unique index refuses a second conversation for the same two inserted directly; one tenant's conversations are not another's and a dedicated tenant's are in its own database.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ConversationManager"`. Expected: does not compile.
- [ ] **Step 3: Implement.** A send that loses the race for a new pair (unique index) reads the winner's conversation and sends into it.
- [ ] **Step 4: Run.** Expected: pass. (The migration comes with Task 4, one for all five tables.)
- [ ] **Step 5: Commit** "Stage 36: conversations between two people".

### Task 3: Messages, for a person in a tenant

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Messaging/MessagesDtos.cs`, `IMessagesAppService.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Messaging/MessagesAppService.cs`, `People.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Messaging/MessagesAppServiceTests.cs`

**Interfaces:**
- Consumes: `ConversationManager`, `TenantClock`.
- Produces:
  - `People`: `Task<List<PersonDto>> WritableAsync(string? filter, int max)` (active users of the tenant holding Messages through a role or directly, but not the caller) and `Task<Dictionary<Guid, PersonDto>> NamedAsync(IEnumerable<Guid> ids)` (anyone who ever was, with `CanBeWritten`). `PersonDto { Id, Name, RolesText, CanBeWritten }`; `Name` is first and last name when the account has either, else the user name; a removed user keeps the name they had.
  - `ConversationSummaryDto { Id, Person, LastText, LastIsMine, LastAtText, Unread }`
  - `MessageDto { Id, Mine, Text, AtText, DayText, SentUtc }`
  - `ConversationDto { Id, Person, Messages, HasEarlier }`
  - `IMessagesAppService`: `GetListAsync() : List<ConversationSummaryDto>` (newest first; the support conversation is added by Task 5); `GetPeopleAsync(string? filter)`; `GetAsync(Guid id, DateTime? before)`; `GetNewAsync(Guid id, DateTime after) : List<MessageDto>`; `GetUnreadCountAsync() : int`; `SendAsync(SendMessageDto { ToUserId, Text }) : ConversationDto`; `MarkReadAsync(Guid id)`.
  - Routes under `/api/app/messages`.

- [ ] **Step 1: Write the failing tests:** the list shows each conversation's other person, the start of the last message cut at 80 characters with `LastIsMine`, and the unread count, newest first; opening returns the latest 50 with `HasEarlier`, and `before` returns the 50 before that; `GetNewAsync` returns only what came after, oldest first; opening or `MarkReadAsync` zeroes unread, and `GetUnreadCountAsync` is the sum over conversations; a third person of the tenant, and a person of another tenant using the id, get not found from `GetAsync`, `GetNewAsync` and `MarkReadAsync`, and the list never shows it; `GetPeopleAsync` leaves out the caller, inactive users and users without Messages, and filters by any part of the name; sending to an inactive user, a removed user, a user without Messages, or a user of another tenant is refused `Gone`; a conversation with someone since removed still lists and reads, with `CanBeWritten` false and the name they had; without Messages every method throws `AbpAuthorizationException`; on the host side `TenantOnly`; `AtText` is by the tenant's clock ("9:42 AM", with `DayText` "Today", "Yesterday" or "Monday, December 21"); **`GetUnreadCountAsync` runs one SQL command** (counted with a command interceptor or the existing query-count helper if there is one; if neither is practical, assert it reads no `Message` text by using a projection and record the limit in the ledger).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~MessagesAppService"`. Expected: does not compile.
- [ ] **Step 3: Implement.** Unread per conversation is a count of the other person's messages after the caller's read mark.
- [ ] **Step 4: Run.** Expected: pass. **Step 5: Commit** "Stage 36: Messages for a person in a tenant".

### Task 4: Support conversations

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Domain/Messaging/SupportConversation.cs`, `SupportMessage.cs`, `SupportRead.cs`, `SupportManager.cs`
- Modify: `WellStrapDbContext.cs` (tables `WsSupportConversations`, `WsSupportMessages`, `WsSupportReads`); migration `AddMessages` (all five tables)
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Messaging/SupportManagerTests.cs`

**Interfaces:**
- Produces:
  - `SupportConversation : AggregateRoot<Guid>` (not multi-tenant) `{ CustomerTenantId, CustomerUserId, PersonName, OrganizationName, PersonReadThroughUtc, LastMessageUtc, WaitingSinceUtc }`, unique on `(CustomerTenantId, CustomerUserId)`.
  - `SupportMessage : Entity<Guid> { ConversationId, FromSupport, SenderId, SenderFirstName, Text, SentUtc }`.
  - `SupportRead : Entity<Guid> { ConversationId, HostUserId, ReadThroughUtc }`, unique on the pair.
  - `SupportManager` (every method switches to the host as current tenant for its work): `AskAsync(Guid tenantId, Guid userId, string personName, string organizationName, string text)`; `AnswerAsync(Guid conversationId, Guid hostUserId, string firstName, string text)` (clears `WaitingSinceUtc`); `OfPersonAsync(Guid tenantId, Guid userId) : SupportConversation?`; `MarkReadByPersonAsync`, `MarkReadBySupportAsync`.
  - `static string SupportManager.FirstName(string? name, string userName)`: the account's name up to its first space; without one, the user name up to its first `@` or `.`, capitalized; never empty.

- [ ] **Step 1: Write the failing tests:** asking makes one conversation per person and sets it waiting since the first unanswered message (a second question does not move it); answering clears waiting and the next question sets it again; the same message rules as Task 2 (empty, too long, too fast counted together with tenant messages); a person's name and organization are refreshed on each question; `FirstName` cases ("Dana Whitfield" → "Dana", "", "dana@x.example" → "Dana", "luis.ortega" → "Luis", "x" → "X"); read marks are per host user; **a dedicated tenant's question is stored in the host database and not in its own** (read both files); two tenants' people with the same user id by chance do not share a conversation.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~SupportManager"`. Expected: does not compile.
- [ ] **Step 3: Implement,** then `dotnet ef migrations add AddMessages`; confirm it only creates the five tables and their indexes.
- [ ] **Step 4: Run** this filter and Task 2's. Expected: pass; `has-pending-model-changes`: none.
- [ ] **Step 5: Commit** "Stage 36: support conversations, kept with the host".

### Task 5: Support, from both sides

**Files:**
- Create: `src/WellheadDynamics.WellStrap.Application.Contracts/Messaging/SupportDtos.cs`, `ISupportInboxAppService.cs`
- Create: `src/WellheadDynamics.WellStrap.Application/Messaging/SupportInboxAppService.cs`
- Modify: `IMessagesAppService.cs`, `MessagesAppService.cs`, `ApiRoutesTests.cs`, `EveryServiceMethodTests.cs`
- Test: `test/WellheadDynamics.WellStrap.Tenancy.Tests/Messaging/SupportFromTheTenantTests.cs`, `SupportInboxAppServiceTests.cs`

**Interfaces:**
- Produces:
  - On `IMessagesAppService`: `GetSupportAsync(DateTime? before) : SupportConversationDto` (empty when nothing has been written), `GetSupportNewAsync(DateTime after)`, `SendToSupportAsync(SendTextDto { Text })`, `MarkSupportReadAsync()`. `GetListAsync` returns `MessagesListDto { Support (summary, always there), Conversations }`; `GetUnreadCountAsync` includes support's unread.
  - `SupportMessageDto { Id, Mine, From (null for the person's own, "Support · Dana" for an answer), Text, AtText, DayText, SentUtc }`: **no sender id**.
  - `ISupportInboxAppService` (`[Authorize(WellStrapPermissions.Support)]`, host only): `GetListAsync() : SupportInboxDto { Waiting, Conversations }` (waiting first, longest wait first, then newest; each `{ Id, PersonName, OrganizationName, LastText, LastAtText, IsWaiting, Unread }`); `GetAsync(Guid id, DateTime? before)` (headed with name, organization, roles and address, read from the tenant at that moment; when the person is gone, what was last seen); `GetNewAsync`; `GetWaitingCountAsync() : int`; `AnswerAsync(Guid id, SendTextDto)`; `MarkReadAsync(Guid id)`. Here an answer's `From` is the host user's own name.
  - Routes under `/api/app/messages/support…` and `/api/app/support-inbox`.

- [ ] **Step 1: Write the failing tests:**
  - from the tenant: the list always has support at its head, empty at first; sending makes it, and it shows in the list with "You: …"; an answer appears headed "Support · Dana", counts as unread until opened, and **the serialized DTO holds neither the host user's id, user name nor address** (serialize and search); another person of the same tenant has their own support conversation and cannot see this one;
  - the inbox: two tenants' questions listed with their organizations, waiting first by longest wait; answering clears waiting for a second support user and marks who answered; unread is each support user's own; `GetWaitingCountAsync`; answering a conversation id that does not exist is not found; **there is no method by which support starts a conversation** (the interface has none taking a tenant and user: asserted by reflection over its methods' parameters);
  - without Support: `AbpAuthorizationException` on every method; called from inside a tenant even with every permission: `TenantOnly`-style refusal (`WellStrap:Messages:HostOnly`, "The support inbox is on the host side.");
  - the header for a person since removed shows what was last seen.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~SupportFromTheTenant|FullyQualifiedName~SupportInbox"`. Expected: does not compile.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Add** the routes to `ApiRoutesTests` (write them as the framework names them; if a generated route differs from what this plan guesses, the test's list follows the framework and the web code follows the test) and both services to `EveryServiceMethodTests` (open: they take conversation ids, never a well's or battery's, and each is held to its two people or to Support by the tests above). Run both; pass.
- [ ] **Step 5: Commit** "Stage 36: support, from both sides".

### Task 6: The pages

**Files:**
- Create: `react/src/features/messages/api.ts`, `MessagesPage.tsx`, `ConversationPane.tsx`, `NewConversationDialog.tsx`, `testData.ts`, `MessagesPage.test.tsx`
- Create: `react/src/features/support/api.ts`, `SupportInboxPage.tsx`, `SupportInboxPage.test.tsx`
- Modify: `react/src/components/layout/AppLayout.tsx` (+ test), `react/src/routes/router.tsx`, `react/src/test/render.tsx`

**Interfaces:**
- Consumes: the routes of Tasks 3 and 5.
- Produces: routes `/messages`, `/messages/$conversationId`, `/messages/support`, `/support`, `/support/$conversationId`; `intervals = { open: 5000, counts: 30000 }` in `features/messages/api.ts`; `ConversationPane` shared by both pages (messages with day dividers, "Earlier messages", the box, Enter sends and Shift+Enter breaks the line).

- [ ] **Step 1: Write the failing tests** (msw, fake timers where a timer is the point):
  - the top bar shows **Messages** with the unread count to a tenant's person holding `WellStrap.Messages`, no count at zero, no link without the permission or on the host side; the host side shows **Support** with the waiting count to a holder of `WellStrap.Support`;
  - Messages: support first, then conversations newest first with name, start of the last message, "You: " and unread; choosing one shows its messages with day dividers and marks it read; sending posts the text, clears the box and shows the message; an empty box cannot be sent; a refusal shows its sentence and keeps what was typed; "Earlier messages" loads the page before; **after five seconds a message that has arrived is shown without anything being pressed**; a person who can no longer be written to has the sentence in place of the box;
  - New: lists people, narrows as letters are typed, and choosing one opens the conversation (an existing one when there is one);
  - support from the tenant: the explanation under the heading, an answer headed "Support · Dana";
  - the inbox: the waiting count in words, Waiting marks, the person's organization, roles and address in the heading, answering, "Nobody has written to support yet.";
  - text with `<b>` in it is shown as typed.
- [ ] **Step 2: Run** `npx vitest run src/features/messages src/features/support src/components/layout`. Expected: fail, modules missing.
- [ ] **Step 3: Implement.** Queries use `refetchInterval` with `refetchIntervalInBackground: false`, so nothing is asked while the tab is hidden.
- [ ] **Step 4: Run** those, then `npx vitest run` and `npx tsc -b` (restore `tsconfig.tsbuildinfo`). Expected: pass, clean.
- [ ] **Step 5: Commit** "Stage 36: Messages and the support inbox".

### Task 7: Guides, a look, and the whole suite

**Files:**
- Modify: `docs/operations/first-run.md` (step 35: two people of a tenant write to each other in two browsers; one writes to support; a host user given the Support role answers; the role sees nothing else), `docs/operations/deploying-to-shared-hosting.md` (a short part: the Support role and how to give it; that open pages ask the site every few seconds, which also keeps it awake while someone has it open)

- [ ] **Step 1:** Write the guide parts.
- [ ] **Step 2:** Render Messages, the support conversation and the inbox to pictures (temporary `zz-shots.test.tsx`, deleted after) and compare with the mockups.
- [ ] **Step 3:** One host test over real HTTP with the real permission checker put back: a tenant's Pumper sends to support through the route, a host user with only the Support role answers through the route, and the same host user is refused the Tenants list.
- [ ] **Step 4:** Self-review of the whole diff against the spec and the Review Focus list; fix what is found, each fix with a test seen failing.
- [ ] **Step 5:** Full `dotnet test` in the background, nothing edited while it runs; web suite; `has-pending-model-changes`.
- [ ] **Step 6:** Commit. Report every ruling, deferred minor and unproved item. Halt and ask before pushing the build and opening the pull request.

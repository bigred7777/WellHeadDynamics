# WellStrap stage 36: messages

**Date:** 2026-12-25
**Status:** Picks approved by the owner on 2026-12-25. This document awaits approval.
**Mockups:** `docs/mockups/stage-36/`

## Why

People in an organization already talk about its wells somewhere else:
by text, by phone, in mail. A note such as "tank 3 was strapped this
morning" is worth more beside the product than apart from it. And a
person with a question for the people who run WellStrap has, today, no
way to ask it from inside the product.

## What it is

- **Messages**, beside each person's name in a tenant: conversations
  between that person and one other person of the same tenant.
- In the same list, one conversation with **Wellhead Dynamics support**.
- On the host side, **Support**: one inbox of what people in every
  tenant have written to support, for host users who hold a new Support
  role.

## Goals

- Two people of one tenant can write to each other and see answers
  within seconds, without leaving the product.
- Anyone in a tenant can ask support a question and get an answer in
  the same place.
- The owner can let someone answer support without letting them touch
  tenants.
- It works on any host the site already runs on.

## Not in this stage

- Groups, channels, or more than two people in a conversation.
- Files, pictures, links to wells, formatting.
- Changing or deleting a message once sent.
- Mail or phone notices of a waiting message.
- Assigning a support conversation to one person, canned answers,
  closing a conversation.
- Conversations between people of different tenants, or between two
  host users.
- A live connection held open to the server. See Approaches.

## What must not happen

- A person reading a conversation they are not in.
- One tenant's people seeing, finding or reaching another tenant's.
- A tenant's people learning a support person's sign-in name or
  address.
- The Support role opening the door to Tenants or Email.
- A page that stays open quietly costing the site real work every few
  seconds.

## Approaches considered

1. **Ask the server on a timer (chosen).** The open conversation asks
   for what is new every 5 seconds; every page asks for the unread
   count every 30. It needs nothing of the host beyond what the site
   uses now, and nothing stays connected. The cost is a few seconds'
   delay and a steady trickle of small requests, which are kept to one
   cheap query each and stop while the browser tab is hidden.
2. **A live connection (SignalR).** Messages arrive at once. It needs
   WebSockets on the shared host, which is not confirmed, holds a
   connection per signed-in person, and with tenants on their own
   addresses needs care over which connection belongs to whom. What is
   stored is the same either way, so this can replace the timer later.
3. **An outside chat service.** Less to build, but people's messages
   leave the product, each tenant's people have to be mirrored there,
   and it costs by the seat.

## Who can talk to whom

| From | To | |
|---|---|---|
| A person in a tenant | Another person in the same tenant | Yes, one conversation per pair |
| A person in a tenant | Support | Yes, one conversation each, there from the start |
| Support | A person who has written | Yes, as an answer |
| Support | A person who has not written | No |
| Anyone | Another tenant's person | No |

A person can be written to if their account is active and they may use
Messages. Limits on which wells a person sees have no bearing here.

## Permissions and roles

- **`WellStrap.Messages`**, a tenant permission: use Messages, both to
  colleagues and to support. Every starter role gets it. Existing
  tenants' starter roles get it from the database upgrade, once, the
  way earlier permissions were offered. A role an organization made for
  itself does not; its admin grants it under Roles. Without it, the
  link is not shown and the person cannot be written to.
- **`WellStrap.Support`**, a host permission: read and answer the
  support inbox.
- **A host role named Support** that holds only that permission, made
  by the upgrade if no role of that name exists. The host admin role is
  granted the permission too.

## What a person in a tenant sees

As the mockups show. In words:

- **Messages** beside their name, with the count of unread messages
  across all conversations when it is not zero.
- The page: conversations on the left, newest first, support always at
  the top; the open conversation on the right; a box to write in.
- Each conversation in the list shows the other person's name, when its
  last message was sent, the start of that message (with "You: " when
  it is theirs), and how many are unread.
- **New** lists the people they can write to, narrowed as they type.
  Choosing one they have written to before opens that conversation.
- A message shows its text and time. Days are divided by a line with
  the date. Times are by the organization's clock.
- A person is named by their first and last name where the account has
  them, otherwise by their sign-in name, with their role names beside.
- Opening a conversation marks it read. It shows the latest 50 messages
  and a link for earlier ones.
- An answer from support is headed "Support · " and the first name of
  whoever wrote it.
- Someone whose account has since been removed or made inactive stays
  in the list under the name they had; the box to write is replaced by
  a sentence saying they can no longer be written to.

## What support sees

- **Support** in the host side's links, with the count of
  conversations waiting.
- One list for everyone who holds the permission: waiting
  conversations first, oldest wait first, then the rest by newest
  message. Each shows the person, their organization, and **Waiting**
  when the last message is the person's.
- The open conversation is headed with the person's name, organization,
  role names and address, so that support knows who is asking.
- An answer clears Waiting for everyone. Each answer is marked with who
  wrote it.
- Unread is each support person's own: one reading a message does not
  hide it from another.

## A message

Plain text, 1 to 2,000 characters after trimming, line breaks kept. It
is shown as text, never as markup. It cannot be changed or removed. One
person may send at most 20 in a minute; past that they are told to wait
a moment.

## Where it is kept

- **Conversations between two people of a tenant: with the tenant's
  data.** Two tables, `WsConversations` (the pair, when each last
  read, when the last message was) and `WsMessages`. A tenant with a
  database of its own has them there.
- **Support conversations: in the host database**, because both sides
  read them. `WsSupportConversations` (the person, their tenant, their
  name and organization as last seen, when the person last read, since
  when it has waited), `WsSupportMessages`, and `WsSupportReads` (how
  far each support person has read each conversation).

One schema change adds the five tables.

Kept for good. A person removed from a tenant keeps their messages
under the name they had.

"Only the two of you can read a conversation" is what the product
enforces. Whoever keeps the database can read what is stored in it, as
with everything else here; messages are not encrypted beyond what the
database itself does.

## The requests

For a tenant's person, all needing `WellStrap.Messages`:

- the list of conversations, with unread counts;
- the people who can be written to;
- one conversation's messages (the latest, or those before a point);
- what is new in one conversation since a point (the 5-second ask);
- the unread count alone (the 30-second ask): one query;
- send a message to a person, or to support;
- mark a conversation read.

For support, all needing `WellStrap.Support`: the inbox, one
conversation, what is new, the waiting count, answer, mark read.

Every request for a conversation checks that the caller is one of its
two people, or holds Support for a support conversation. A conversation
that is not theirs answers as if it did not exist.

The page stops asking while its tab is hidden and asks at once when it
is shown again.

## Errors the person sees

- "Write something to send." / "A message can be up to 2,000
  characters."
- "That person can no longer be written to."
- "You are sending messages very quickly. Wait a moment and try again."
- On the host side with nobody written yet: "Nobody has written to
  support yet."

## Testing

- Two people of a tenant: send, list, unread counts, mark read, one
  conversation per pair whichever of them starts it.
- A third person of the same tenant, and a person of another tenant,
  each cannot read, list, send into or mark a conversation that is not
  theirs.
- A dedicated tenant's conversations are in its own database; support
  conversations from it are in the host's.
- Support: a person writes and it waits; any support person answers and
  it stops waiting; the answer reaches the person headed with a first
  name and nothing else of the sender; unread is per support person;
  support cannot write first.
- Permissions: without Messages; without Support; the Support role
  holds nothing but Support; the starter roles hold Messages; an
  existing tenant's starter roles are given it once.
- The limits: empty, too long, 21 in a minute.
- The unread count is one query.
- Pages: the list and its order, opening, sending, the timer bringing a
  new message in, the count beside the name, New, the support inbox.

## Left to the builder

How many people New lists before asking for more letters; the exact
intervals if 5 and 30 seconds prove wrong in use (they are settings in
one place); how a first name is taken from an account that has only a
sign-in name.

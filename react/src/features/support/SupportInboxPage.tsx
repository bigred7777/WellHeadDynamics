import { Link, useParams } from '@tanstack/react-router'
import { ErrorMessage } from '@/components/ui/error-message'
import { useThread } from '@/features/messages/api'
import { ConversationPane } from '@/features/messages/ConversationPane'
import { inboxKey, supportThreadSource, useInbox, waitingCountKey, type InboxRow, type SupportThread } from './api'

/** What moves when a conversation is read or answered: the inbox and the count beside Support. */
const around = [inboxKey, waitingCountKey] as const

function OpenConversation({ id, known }: { id: string; known?: InboxRow }) {
  const source = supportThreadSource(id)
  const { thread, earlier, sent } = useThread<SupportThread>(source, around)
  const who = thread.data
  const about = who ? [who.organizationName, who.rolesText, who.address].filter((x) => x !== '').join(' · ') : known?.organizationName

  return (
    <ConversationPane
      title={who?.personName ?? known?.personName ?? 'Conversation'}
      explanation={about}
      thread={thread.data}
      error={thread.error}
      onEarlier={() => earlier.mutate()}
      earlierPending={earlier.isPending}
      onSend={async (text) => sent(await source.send(text))}
    />
  )
}

/**
 * The support inbox, on the host side: one list for everyone who answers, with whoever has waited
 * longest first. Support answers what people have written; nothing here begins a conversation.
 */
export function SupportInboxPage() {
  const { conversationId } = useParams({ strict: false }) as { conversationId?: string }
  const inbox = useInbox()
  const waiting = inbox.data?.waiting ?? 0

  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold">Support</h1>
        <p className="mt-1 text-sm text-slate-600">
          Messages people in every organization have written to support. Anyone with the Support role can read and answer; the first answer clears
          &quot;Waiting&quot; for everyone.
        </p>
      </div>

      <div className="grid gap-4 md:grid-cols-[22rem_1fr]">
        <div className="rounded-xl border border-slate-200 bg-white p-2">
          <ErrorMessage error={inbox.error} />
          {inbox.data && inbox.data.conversations.length === 0 && <p className="px-2 py-3 text-sm text-slate-600">Nobody has written to support yet.</p>}
          {inbox.data && inbox.data.conversations.length > 0 && (
            <p className="px-2 py-1 text-sm font-semibold text-slate-700">{waiting > 0 ? `${waiting} waiting for an answer` : 'Nobody is waiting for an answer.'}</p>
          )}
          <nav aria-label="Conversations" className="mt-1 space-y-0.5">
            {(inbox.data?.conversations ?? []).map((row) => (
              <Link
                key={row.id}
                to="/support/$conversationId"
                params={{ conversationId: row.id }}
                className="block rounded-md px-3 py-2 hover:bg-slate-50 aria-[current=page]:bg-brand-50"
              >
                <span className="flex items-baseline justify-between gap-2">
                  <span data-testid="who" className="truncate text-sm font-medium text-slate-900">
                    {row.personName}
                  </span>
                  <span className="flex shrink-0 items-center gap-1.5 text-xs text-slate-500">
                    {row.unread > 0 && (
                      <span aria-label={`${row.unread} unread`} className="rounded-full bg-brand-600 px-1.5 text-xs font-semibold text-white">
                        {row.unread}
                      </span>
                    )}
                    {row.isWaiting && <span className="rounded-full bg-amber-100 px-1.5 py-0.5 text-xs font-medium text-amber-800">Waiting</span>}
                    {row.lastAtText}
                  </span>
                </span>
                <span className="block truncate text-xs text-slate-500">{row.organizationName}</span>
                <span className="block truncate text-xs text-slate-600">{`${row.lastFrom ? `${row.lastFrom}: ` : ''}${row.lastText}`}</span>
              </Link>
            ))}
          </nav>
        </div>

        {conversationId ? (
          <OpenConversation key={conversationId} id={conversationId} known={inbox.data?.conversations.find((x) => x.id === conversationId)} />
        ) : (
          <div className="flex min-h-96 items-center justify-center rounded-xl border border-dashed border-slate-300 bg-white p-6 text-sm text-slate-500">
            Choose a conversation to read and answer it.
          </div>
        )}
      </div>
    </div>
  )
}

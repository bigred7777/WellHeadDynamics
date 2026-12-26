import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { useEffect, useState } from 'react'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { useAppConfig } from '@/lib/api/appConfig'
import {
  conversationSource,
  conversationsKey,
  sendTo,
  supportSource,
  unreadCountKey,
  useConversations,
  useThread,
  type Conversation,
  type ConversationSummary,
  type Person,
  type SupportSummary,
} from './api'
import { ConversationPane } from './ConversationPane'
import { NewConversationDialog } from './NewConversationDialog'

const supportName = 'Wellhead Dynamics support'

/** What moves when a conversation is read or written: the list beside it and the count by the person's name. */
const around = [conversationsKey, unreadCountKey] as const

const rowClass = 'block rounded-md px-3 py-2 hover:bg-slate-50 aria-[current=page]:bg-brand-50'

function Unread({ count }: { count: number }) {
  return count > 0 ? (
    <span aria-label={`${count} unread`} className="rounded-full bg-brand-600 px-1.5 text-xs font-semibold text-white">
      {count}
    </span>
  ) : null
}

function Row({ name, at, text, unread }: { name: string; at: string; text: string; unread: number }) {
  return (
    <>
      <span className="flex items-baseline justify-between gap-2">
        <span className="truncate text-sm font-medium text-slate-900">{name}</span>
        <span className="flex shrink-0 items-center gap-1.5 text-xs text-slate-500">
          <Unread count={unread} />
          {at}
        </span>
      </span>
      <span className="block truncate text-xs text-slate-600">{text}</span>
    </>
  )
}

const supportLine = (support: SupportSummary) =>
  support.lastText === ''
    ? 'Write to the people who look after WellStrap.'
    : `${support.lastFrom ? `${support.lastFrom}: ` : support.lastIsMine ? 'You: ' : ''}${support.lastText}`

const personLine = (conversation: ConversationSummary) => `${conversation.lastIsMine ? 'You: ' : ''}${conversation.lastText}`

function PersonConversation({ id, known }: { id: string; known?: Person }) {
  const source = conversationSource(id)
  const { thread, earlier, sent } = useThread<Conversation>(source, around)
  const person = thread.data?.person ?? known

  return (
    <ConversationPane
      title={person?.name ?? 'Conversation'}
      subtitle={person?.rolesText}
      thread={thread.data}
      error={thread.error}
      onEarlier={() => earlier.mutate()}
      earlierPending={earlier.isPending}
      onSend={async (text) => {
        // Who it goes to is known once the conversation has been read.
        if (!person) {
          throw new Error('The conversation is still being read. Try again in a moment.')
        }

        sent(await sendTo(person.id, text))
      }}
      cannotWrite={person && !person.canBeWritten ? `${person.name} can no longer be written to.` : undefined}
    />
  )
}

/** Someone chosen under New who has not been written to before: the conversation begins with the first message. */
function DraftConversation({ person, onBegun }: { person: Person; onBegun: (conversation: Conversation) => void }) {
  return (
    <ConversationPane
      title={person.name}
      subtitle={person.rolesText}
      thread={{ messages: [], hasEarlier: false }}
      onSend={async (text) => onBegun(await sendTo(person.id, text))}
    />
  )
}

function SupportConversation() {
  const { thread, earlier, sent } = useThread(supportSource, around)

  return (
    <ConversationPane
      title={supportName}
      explanation="The people who look after WellStrap. Whoever is in answers; it may not be the same person each time."
      thread={thread.data}
      error={thread.error}
      onEarlier={() => earlier.mutate()}
      earlierPending={earlier.isPending}
      onSend={async (text) => sent(await supportSource.send(text))}
    />
  )
}

/**
 * Messages: the person's conversations on the left, support always first, and the open one on the
 * right. `support` is the address of the conversation with support.
 */
export function MessagesPage({ support = false }: { support?: boolean }) {
  const { conversationId } = useParams({ strict: false }) as { conversationId?: string }
  const { data: config } = useAppConfig()
  const navigate = useNavigate()
  const conversations = useConversations()
  const [choosing, setChoosing] = useState(false)
  const [draft, setDraft] = useState<Person | null>(null)
  const organization = config?.currentTenant.name ?? 'your organization'

  // Someone chosen and not yet written to is forgotten once another conversation is opened.
  useEffect(() => {
    if (support || conversationId) {
      setDraft(null)
    }
  }, [support, conversationId])

  const open = (id: string) => navigate({ to: '/messages/$conversationId', params: { conversationId: id } })

  const choose = (person: Person) => {
    setChoosing(false)
    const already = conversations.data?.conversations.find((x) => x.person.id === person.id)
    if (already) {
      void open(already.id)
    } else {
      setDraft(person)
      void navigate({ to: '/messages' })
    }
  }

  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold">Messages</h1>
        <p className="mt-1 text-sm text-slate-600">
          Between you and one other person at {organization}, or you and {supportName}. Only the two of you can read a conversation.
        </p>
      </div>

      <div className="grid gap-4 md:grid-cols-[20rem_1fr]">
        <div className="rounded-xl border border-slate-200 bg-white p-2">
          <div className="flex items-center justify-between px-2 py-1">
            <h2 className="text-sm font-semibold text-slate-700">Conversations</h2>
            <Button size="sm" variant="outline" onClick={() => setChoosing(true)}>
              New
            </Button>
          </div>
          <ErrorMessage error={conversations.error} />
          <nav aria-label="Conversations" className="mt-1 space-y-0.5">
            {conversations.data && (
              <>
                <Link to="/messages/support" className={rowClass}>
                  <Row name={supportName} at={conversations.data.support.lastAtText} text={supportLine(conversations.data.support)} unread={conversations.data.support.unread} />
                </Link>
                {conversations.data.conversations.map((conversation) => (
                  <Link key={conversation.id} to="/messages/$conversationId" params={{ conversationId: conversation.id }} className={rowClass}>
                    <Row name={conversation.person.name} at={conversation.lastAtText} text={personLine(conversation)} unread={conversation.unread} />
                  </Link>
                ))}
              </>
            )}
          </nav>
        </div>

        {support ? (
          <SupportConversation />
        ) : conversationId ? (
          // A conversation is its own piece of the page: opening another starts it afresh.
          <PersonConversation key={conversationId} id={conversationId} known={conversations.data?.conversations.find((x) => x.id === conversationId)?.person} />
        ) : draft ? (
          <DraftConversation key={draft.id} person={draft} onBegun={(conversation) => void open(conversation.id)} />
        ) : (
          <div className="flex min-h-96 items-center justify-center rounded-xl border border-dashed border-slate-300 bg-white p-6 text-sm text-slate-500">
            Choose a conversation, or press New to begin one.
          </div>
        )}
      </div>

      {choosing && <NewConversationDialog organization={organization} onChoose={choose} onClose={() => setChoosing(false)} />}
    </div>
  )
}

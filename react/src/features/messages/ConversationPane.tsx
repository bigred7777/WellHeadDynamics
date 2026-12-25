import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { ApiError } from '@/lib/api/client'
import { cn } from '@/lib/utils'
import type { Thread, ThreadMessage } from './api'

interface Props {
  /** Who the conversation is with: its heading, and its name for a screen reader. */
  title: string
  /** Beside the name: their roles, or for support who is asking. */
  subtitle?: ReactNode
  /** A sentence under the heading. */
  explanation?: string
  /** Undefined until it has been read; a conversation not yet begun has no messages. */
  thread?: Thread
  error?: unknown
  onEarlier?: () => void
  earlierPending?: boolean
  /** Sends the text. The box is cleared when it goes and kept when it is refused. */
  onSend: (text: string) => Promise<unknown>
  /** Said in place of the box when this person can no longer be written to. */
  cannotWrite?: string
}

/** The days of a conversation, each with its messages, in the order they came. */
function byDay(messages: ThreadMessage[]) {
  const days: { day: string; messages: ThreadMessage[] }[] = []
  for (const message of messages) {
    const last = days.at(-1)
    if (last && last.day === message.dayText) {
      last.messages.push(message)
    } else {
      days.push({ day: message.dayText, messages: [message] })
    }
  }

  return days
}

/** A conversation that is not there is said plainly, whatever the server called it. */
function readable(error: unknown) {
  return error instanceof ApiError && error.status === 404 ? new Error('There is no such conversation.') : error
}

/**
 * One conversation: its messages under the day they were sent, and a box to write in. The same
 * for a conversation with a person, with support, and for support answering. A message is shown
 * as the text it is; nothing in it is treated as markup.
 */
export function ConversationPane({ title, subtitle, explanation, thread, error, onEarlier, earlierPending, onSend, cannotWrite }: Props) {
  const [text, setText] = useState('')
  const [sending, setSending] = useState(false)
  const [refusal, setRefusal] = useState<unknown>(null)
  const end = useRef<HTMLDivElement>(null)
  const lastId = thread?.messages.at(-1)?.id

  // The newest message is what the reader came for.
  useEffect(() => {
    end.current?.scrollIntoView?.({ block: 'end' })
  }, [lastId])

  const send = async () => {
    if (text.trim() === '' || sending) {
      return
    }

    setSending(true)
    setRefusal(null)
    try {
      await onSend(text.trim())
      setText('')
    } catch (problem) {
      setRefusal(problem)
    } finally {
      setSending(false)
    }
  }

  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault()
      void send()
    }
  }

  return (
    <section aria-label={title} className="flex h-[70vh] min-h-96 flex-col rounded-xl border border-slate-200 bg-white">
      <header className="border-b border-slate-200 px-4 py-3">
        <h2 className="text-base font-semibold text-slate-900">
          {title}
          {subtitle && <span className="ml-2 text-sm font-normal text-slate-500">{subtitle}</span>}
        </h2>
        {explanation && <p className="mt-1 text-sm text-slate-600">{explanation}</p>}
      </header>

      <div className="flex-1 overflow-y-auto px-4 py-3">
        {error ? <ErrorMessage error={readable(error)} /> : null}
        {!error && !thread && <p className="text-sm text-slate-500">Reading…</p>}
        {thread?.hasEarlier && onEarlier && (
          <div className="mb-3 text-center">
            <Button variant="outline" size="sm" onClick={onEarlier} disabled={earlierPending}>
              Earlier messages
            </Button>
          </div>
        )}
        {thread && thread.messages.length === 0 && <p className="text-sm text-slate-500">Nothing yet. Write the first message.</p>}
        {thread &&
          byDay(thread.messages).map((group) => (
            <div key={`${group.day}-${group.messages[0].id}`}>
              <div role="separator" className="my-3 text-center text-xs font-medium text-slate-500">
                {group.day}
              </div>
              <ol className="space-y-2">
                {group.messages.map((message) => (
                  <li key={message.id} data-mine={message.mine} className={cn('flex flex-col', message.mine ? 'items-end' : 'items-start')}>
                    {message.from && <span className="mb-0.5 text-xs font-medium text-slate-600">{message.from}</span>}
                    <p
                      className={cn(
                        'max-w-[75%] rounded-2xl px-3 py-2 text-sm break-words whitespace-pre-wrap',
                        message.mine ? 'bg-brand-600 text-white' : 'bg-slate-100 text-slate-900',
                      )}
                    >
                      {message.text}
                    </p>
                    <span className="mt-0.5 text-xs text-slate-500">{message.atText}</span>
                  </li>
                ))}
              </ol>
            </div>
          ))}
        <div ref={end} />
      </div>

      <footer className="border-t border-slate-200 px-4 py-3">
        {cannotWrite ? (
          <p className="text-sm text-slate-600">{cannotWrite}</p>
        ) : (
          <div className="space-y-2">
            <ErrorMessage error={refusal} />
            <div className="flex items-end gap-2">
              <label className="flex-1">
                <span className="sr-only">Message</span>
                <textarea
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  onKeyDown={onKeyDown}
                  rows={2}
                  maxLength={2000}
                  placeholder="Write a message. Enter sends; Shift and Enter starts a new line."
                  className="block w-full resize-none rounded-md border border-slate-300 px-3 py-2 text-sm shadow-sm focus:border-brand-600 focus:ring-2 focus:ring-brand-600/30 focus:outline-none"
                />
              </label>
              <Button onClick={() => void send()} disabled={text.trim() === '' || sending}>
                Send
              </Button>
            </div>
          </div>
        )}
      </footer>
    </section>
  )
}

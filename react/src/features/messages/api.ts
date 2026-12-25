import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * Messages between the people of an organization, and with support:
 *   GET  /api/app/messages
 *   GET  /api/app/messages/people?filter=
 *   GET  /api/app/messages/{id}?before=
 *   GET  /api/app/messages/{id}/new?after=
 *   GET  /api/app/messages/unread-count
 *   POST /api/app/messages/send
 *   POST /api/app/messages/{id}/mark-read
 *   GET  /api/app/messages/support?before=
 *   GET  /api/app/messages/support-new?after=
 *   POST /api/app/messages/send-to-support
 *   POST /api/app/messages/mark-support-read
 */
const base = '/api/app/messages'

/**
 * How often an open page asks the site, in milliseconds. Nothing stays connected: an open
 * conversation asks what is new, and the counts and lists ask less often. Nothing is asked while
 * the tab is hidden. These are the only two numbers to change if they prove wrong in use.
 */
export const intervals = { open: 5000, counts: 30000 }

/** The most "what is new" hands over at once; at that many, the page reads the conversation again instead. */
export const mostNewAtOnce = 200

export interface Person {
  id: string
  /** First and last name where the account has them, otherwise the sign-in name. */
  name: string
  rolesText: string
  /** False for someone removed, made inactive, or who no longer holds Messages. */
  canBeWritten: boolean
}

/** A message as a conversation shows it, whoever the conversation is with. */
export interface ThreadMessage {
  id: string
  /** On the reader's own side. */
  mine: boolean
  /** Who an answer of support's is from, in words; absent between two people. */
  from?: string | null
  text: string
  /** "9:42 AM" */
  atText: string
  /** "Today", "Yesterday", "Monday, December 21": the same for every message of one day. */
  dayText: string
}

/** The messages of a conversation, oldest first, and whether there are earlier ones to ask for. */
export interface Thread {
  messages: ThreadMessage[]
  hasEarlier: boolean
}

export interface ConversationSummary {
  id: string
  person: Person
  lastText: string
  lastIsMine: boolean
  lastAtText: string
  unread: number
}

export interface SupportSummary {
  lastText: string
  lastIsMine: boolean
  /** "Support · Dana" when the last message is an answer. */
  lastFrom: string | null
  lastAtText: string
  unread: number
}

export interface MessagesList {
  support: SupportSummary
  conversations: ConversationSummary[]
}

export interface Conversation extends Thread {
  id: string
  person: Person
}

export const messagesKey = ['messages'] as const
export const conversationsKey = ['messages', 'list'] as const
export const unreadCountKey = ['messages', 'unread-count'] as const
export const conversationKey = (id: string) => ['messages', 'conversation', id] as const
export const supportConversationKey = ['messages', 'support'] as const

const query = (name: string, value?: string) => (value ? `?${name}=${encodeURIComponent(value)}` : '')

export function useConversations() {
  return useQuery({
    queryKey: conversationsKey,
    queryFn: () => apiFetch<MessagesList>(base),
    refetchInterval: intervals.counts,
    refetchIntervalInBackground: false,
  })
}

/** The count beside the person's name. Asked only of someone who may use Messages. */
export function useUnreadCount(enabled: boolean) {
  return useQuery({
    queryKey: unreadCountKey,
    queryFn: () => apiFetch<number>(`${base}/unread-count`),
    enabled,
    refetchInterval: intervals.counts,
    refetchIntervalInBackground: false,
  })
}

export function usePeople(filter: string) {
  return useQuery({
    queryKey: ['messages', 'people', filter] as const,
    queryFn: () => apiFetch<Person[]>(`${base}/people${query('filter', filter.trim())}`),
    // What was listed stays while the next letters are looked up.
    placeholderData: (previous) => previous,
  })
}

/** How a conversation is read and written, whoever it is with. The pane is the same for all of them. */
export interface ThreadSource<T extends Thread = Thread> {
  key: readonly unknown[]
  /** False for a conversation not begun: there is nothing to read until the first message is sent. */
  exists: boolean
  load: (before?: string) => Promise<T>
  loadNew: (after?: string) => Promise<ThreadMessage[]>
  send: (text: string) => Promise<T>
  markRead: () => Promise<void>
}

export const conversationSource = (id: string): ThreadSource<Conversation> => ({
  key: conversationKey(id),
  exists: true,
  load: (before) => apiFetch<Conversation>(`${base}/${id}${query('before', before)}`),
  loadNew: (after) => apiFetch<ThreadMessage[]>(`${base}/${id}/new${query('after', after)}`),
  send: () => Promise.reject(new Error('A conversation is written to through its person.')),
  markRead: () => apiFetch<void>(`${base}/${id}/mark-read`, { method: 'POST' }),
})

export const sendTo = (toUserId: string, text: string) => apiFetch<Conversation>(`${base}/send`, { method: 'POST', body: { toUserId, text } })

export const supportSource: ThreadSource = {
  key: supportConversationKey,
  exists: true,
  load: (before) => apiFetch<Thread>(`${base}/support${query('before', before)}`),
  loadNew: (after) => apiFetch<ThreadMessage[]>(`${base}/support-new${query('after', after)}`),
  send: (text) => apiFetch<Thread>(`${base}/send-to-support`, { method: 'POST', body: { text } }),
  markRead: () => apiFetch<void>(`${base}/mark-support-read`, { method: 'POST' }),
}

/**
 * Puts messages just learned of under what the page has, each once. What the page has may have
 * moved while the question was out (the whole conversation read again, say), so it is looked at now.
 */
function withNew<T extends Thread>(now: T, fresh: ThreadMessage[]): T {
  const has = new Set(now.messages.map((x) => x.id))
  return { ...now, messages: [...now.messages, ...fresh.filter((x) => !has.has(x.id))] }
}

/**
 * A conversation as the page holds it: read once, then asked every few seconds what is new, with
 * earlier pages added above when asked for. `alsoRefresh` names what else moves when this does:
 * the lists and counts around it.
 */
export function useThread<T extends Thread>(source: ThreadSource<T>, alsoRefresh: readonly (readonly unknown[])[]) {
  const queryClient = useQueryClient()
  const refreshAround = () => Promise.all(alsoRefresh.map((queryKey) => queryClient.invalidateQueries({ queryKey })))

  const thread = useQuery({
    queryKey: source.key,
    queryFn: async () => {
      const loaded = await source.load()
      // Opening reads it on the server, so what is around it has changed.
      void refreshAround()
      return loaded
    },
    enabled: source.exists,
  })

  useQuery({
    queryKey: [...source.key, 'new'],
    enabled: source.exists && thread.isSuccess,
    refetchInterval: intervals.open,
    refetchIntervalInBackground: false,
    // Each asking stands alone; nothing of it is kept.
    gcTime: 0,
    staleTime: 0,
    queryFn: async () => {
      const now = queryClient.getQueryData<T>(source.key)
      if (!now) {
        return 0
      }

      const news = await source.loadNew(now.messages.at(-1)?.id)
      const has = new Set(now.messages.map((x) => x.id))
      const fresh = news.filter((x) => !has.has(x.id))
      if (fresh.length === 0) {
        return 0
      }

      // The answer may repeat a few already shown. If something new sorts before one of those, or
      // there was more than one answer holds, the order here cannot be trusted: read it again.
      const lastKnown = news.reduce((at, x, index) => (has.has(x.id) ? index : at), -1)
      const firstFresh = news.findIndex((x) => !has.has(x.id))
      if (firstFresh < lastKnown || news.length >= mostNewAtOnce) {
        await queryClient.invalidateQueries({ queryKey: source.key, exact: true })
      } else {
        queryClient.setQueryData<T>(source.key, (old) => (old ? withNew(old, fresh) : old))
      }

      // The page is open and showing them, so they are read.
      if (fresh.some((x) => !x.mine)) {
        await source.markRead()
      }

      void refreshAround()
      return fresh.length
    },
  })

  const earlier = useMutation({
    mutationFn: () => source.load(queryClient.getQueryData<T>(source.key)?.messages[0]?.id),
    onSuccess: (page) =>
      queryClient.setQueryData<T>(source.key, (old) =>
        old ? { ...old, messages: [...page.messages.filter((x) => !old.messages.some((y) => y.id === x.id)), ...old.messages], hasEarlier: page.hasEarlier } : old,
      ),
  })

  /** What sending returned is the latest page; anything earlier the page had is kept above it. */
  const sent = (result: T) => {
    queryClient.setQueryData<T>(source.key, (old) => {
      if (!old) {
        return result
      }

      const latest = new Set(result.messages.map((x) => x.id))
      const above = old.messages.filter((x) => !latest.has(x.id))
      return { ...result, messages: [...above, ...result.messages], hasEarlier: above.length > 0 ? old.hasEarlier : result.hasEarlier }
    })
    void refreshAround()
  }

  return { thread, earlier, sent }
}

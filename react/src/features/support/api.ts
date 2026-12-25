import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'
import { intervals, type Thread, type ThreadMessage, type ThreadSource } from '@/features/messages/api'

/*
 * The support inbox, on the host side, for holders of WellStrap.Support:
 *   GET  /api/app/support-inbox
 *   GET  /api/app/support-inbox/{id}?before=
 *   GET  /api/app/support-inbox/{id}/new?after=
 *   GET  /api/app/support-inbox/waiting-count
 *   POST /api/app/support-inbox/{id}/answer
 *   POST /api/app/support-inbox/{id}/mark-read
 */
const base = '/api/app/support-inbox'

export interface InboxRow {
  id: string
  personName: string
  organizationName: string
  lastText: string
  /** The first name of whoever answered last; null when the last message is the person's. */
  lastFrom: string | null
  lastAtText: string
  isWaiting: boolean
  /** The person's messages this support person has not read. */
  unread: number
}

export interface Inbox {
  waiting: number
  /** Those waiting first, the longest wait first; then the rest, newest first. */
  conversations: InboxRow[]
}

/** One conversation as support sees it, headed with who is asking as they were when they last wrote. */
export interface SupportThread extends Thread {
  id: string
  personName: string
  organizationName: string
  rolesText: string
  address: string
  isWaiting: boolean
}

export const inboxKey = ['support-inbox', 'list'] as const
export const waitingCountKey = ['support-inbox', 'waiting-count'] as const
export const supportThreadKey = (id: string) => ['support-inbox', 'conversation', id] as const

const query = (name: string, value?: string) => (value ? `?${name}=${encodeURIComponent(value)}` : '')

export function useInbox() {
  return useQuery({
    queryKey: inboxKey,
    queryFn: () => apiFetch<Inbox>(base),
    refetchInterval: intervals.counts,
    refetchIntervalInBackground: false,
  })
}

/** The count beside Support in the host side's links. Asked only of someone who holds Support. */
export function useWaitingCount(enabled: boolean) {
  return useQuery({
    queryKey: waitingCountKey,
    queryFn: () => apiFetch<number>(`${base}/waiting-count`),
    enabled,
    refetchInterval: intervals.counts,
    refetchIntervalInBackground: false,
  })
}

export const supportThreadSource = (id: string): ThreadSource<SupportThread> => ({
  key: supportThreadKey(id),
  exists: true,
  load: (before) => apiFetch<SupportThread>(`${base}/${id}${query('before', before)}`),
  loadNew: (after) => apiFetch<ThreadMessage[]>(`${base}/${id}/new${query('after', after)}`),
  send: (text) => apiFetch<SupportThread>(`${base}/${id}/answer`, { method: 'POST', body: { text } }),
  markRead: () => apiFetch<void>(`${base}/${id}/mark-read`, { method: 'POST' }),
})

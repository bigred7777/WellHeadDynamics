import { http, HttpResponse } from 'msw'
import { message } from '@/features/messages/testData'
import { server } from '@/test/server'
import type { Inbox, InboxRow, SupportThread } from './api'

export const supportUser = { grantedPolicies: { 'WellStrap.Support': true } }

export const row = (overrides: Partial<InboxRow> = {}): InboxRow => ({
  id: 't-rosa', personName: 'Rosa Castillo', organizationName: 'Caprock Ridge Energy', lastText: 'Any news on this one?', lastFrom: null, lastAtText: '9:30 AM',
  isWaiting: true, unread: 0, ...overrides,
})

export const inbox = (overrides: Partial<Inbox> = {}): Inbox => ({
  waiting: 2,
  conversations: [
    row(),
    row({ id: 't-pat', personName: 'Pat Nguyen', organizationName: 'Juniper Partners', lastText: 'How do we add a second battery to a lease?', lastAtText: '8:55 AM', unread: 1 }),
    row({ id: 't-sol', personName: 'Sol Moreno', lastText: 'Yes, 500 rows a file. Split it in two.', lastFrom: 'Luis', lastAtText: 'Mon', isWaiting: false }),
    row({ id: 't-tom', personName: 'Tom Alvarez', organizationName: 'Red Mesa Oil', lastText: 'The upgrade is done; you can sign in again.', lastFrom: 'Dana', lastAtText: 'Dec 18', isWaiting: false }),
  ],
  ...overrides,
})

export const rosaThread = (): SupportThread => ({
  id: 't-rosa', personName: 'Rosa Castillo', organizationName: 'Caprock Ridge Energy', rolesText: 'Engineer', address: 'r.castillo@caprock.example', isWaiting: true, hasEarlier: false,
  messages: [
    message('The Failures report shows a well twice. Is that meant?', { id: 'i-1', atText: '2:10 PM', dayText: 'Monday, December 21' }),
    message('Thanks for telling us. It should count once.', { id: 'i-2', mine: true, from: 'Dana', atText: '3:02 PM', dayText: 'Monday, December 21' }),
    message('Any news on this one?', { id: 'i-3', atText: '9:30 AM' }),
  ],
})

/** Answers everything the inbox asks, from a state the test can change while the page is open. Keeps what was asked. */
export function answerInbox(start: Inbox = inbox(), threads: Record<string, SupportThread> = { 't-rosa': rosaThread() }) {
  const now = { inbox: start, threads }
  const answered: { id: string; text: string }[] = []
  const markedRead: string[] = []
  server.use(
    http.get('*/api/app/support-inbox', () => HttpResponse.json(now.inbox)),
    http.get('*/api/app/support-inbox/waiting-count', () => HttpResponse.json(now.inbox.waiting)),
    http.get('*/api/app/support-inbox/:id/new', ({ request, params }) => {
      const all = now.threads[String(params.id)].messages
      const after = new URL(request.url).searchParams.get('after')
      return HttpResponse.json(after ? all.slice(all.findIndex((x) => x.id === after) + 1) : all)
    }),
    http.post('*/api/app/support-inbox/:id/answer', async ({ request, params }) => {
      const id = String(params.id)
      const { text } = (await request.json()) as { text: string }
      answered.push({ id, text })
      if (text.includes('too long')) {
        return HttpResponse.json({ error: { code: 'WellStrap:Messages:TooLong', message: 'A message can be up to 2,000 characters.' } }, { status: 403 })
      }

      now.threads[id] = { ...now.threads[id], isWaiting: false, messages: [...now.threads[id].messages, message(text, { mine: true, from: 'Dana', atText: '9:50 AM' })] }
      now.inbox = {
        waiting: now.inbox.waiting - 1,
        conversations: now.inbox.conversations.map((x) => (x.id === id ? { ...x, isWaiting: false, lastFrom: 'Dana', lastText: text } : x)),
      }
      return HttpResponse.json(now.threads[id])
    }),
    http.post('*/api/app/support-inbox/:id/mark-read', ({ params }) => {
      markedRead.push(String(params.id))
      return new HttpResponse(null, { status: 204 })
    }),
    http.get('*/api/app/support-inbox/:id', ({ params }) => {
      const thread = now.threads[String(params.id)]
      return thread ? HttpResponse.json(thread) : HttpResponse.json({ error: { message: 'There is no such conversation.' } }, { status: 404 })
    }),
  )

  return { now, answered, markedRead }
}

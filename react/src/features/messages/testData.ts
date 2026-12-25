import { http, HttpResponse } from 'msw'
import { server } from '@/test/server'
import type { Conversation, ConversationSummary, MessagesList, Person, Thread, ThreadMessage } from './api'

export const tenantUser = {
  tenant: { name: 'Caprock Ridge Energy', isAvailable: true },
  grantedPolicies: { 'WellStrap.Messages': true, 'WellStrap.Wells': true },
}

export const person = (overrides: Partial<Person> = {}): Person => ({ id: 'u-mika', name: 'Mika Tanaka', rolesText: 'Foreman', canBeWritten: true, ...overrides })

export const mika = person()
export const dan = person({ id: 'u-dan', name: 'Dan Ortiz', rolesText: 'Pumper' })
export const luz = person({ id: 'u-luz', name: 'Luz Ortega', rolesText: 'Pumper' })
export const sol = person({ id: 'u-sol', name: 'Sol Moreno', rolesText: 'Engineer' })
export const lee = person({ id: 'u-lee', name: 'Lee Aver', rolesText: '', canBeWritten: false })

let made = 0
export const message = (text: string, overrides: Partial<ThreadMessage> = {}): ThreadMessage => ({
  id: `m-${++made}`, mine: false, text, atText: '9:40 AM', dayText: 'Today', ...overrides,
})

export const summary = (overrides: Partial<ConversationSummary> = {}): ConversationSummary => ({
  id: 'c-mika', person: mika, lastText: 'Tank 3 at Cottonwood North was strapped this morning.', lastIsMine: false, lastAtText: '9:42 AM', unread: 0, ...overrides,
})

export const mikaThread = (): Conversation => ({
  id: 'c-mika',
  person: mika,
  hasEarlier: false,
  messages: [
    message('The rig is off Mesa Verde # 5 as of noon.', { id: 'm-old', atText: '2:40 PM', dayText: 'Friday, December 18' }),
    message('Morning. Tank 3 at Cottonwood North was strapped this morning.', { id: 'm-a', atText: '9:40 AM' }),
    message('Good. Did the top gauge move?', { id: 'm-b', mine: true, atText: '9:41 AM' }),
    message('Up an inch and a quarter.', { id: 'm-c', atText: '9:42 AM' }),
  ],
})

export const supportThread = (): Thread => ({
  hasEarlier: false,
  messages: [
    message('The Failures report shows a well twice. Is that meant?', { id: 's-1', mine: true, atText: '2:10 PM', dayText: 'Monday, December 21' }),
    message('Thanks for telling us. It should count once.', { id: 's-2', from: 'Support · Dana', atText: '3:02 PM', dayText: 'Monday, December 21' }),
    message('Any news on this one?', { id: 's-3', mine: true, atText: '9:30 AM' }),
    message('It is in the next update, due this week.', { id: 's-4', from: 'Support · Luis', atText: '9:44 AM' }),
  ],
})

export const list = (overrides: Partial<MessagesList> = {}): MessagesList => ({
  support: { lastText: 'It is in the next update, due this week.', lastIsMine: false, lastFrom: 'Support · Luis', lastAtText: 'Mon', unread: 0 },
  conversations: [
    summary(),
    summary({ id: 'c-dan', person: dan, lastText: 'Can you look at the Juniper Flat tests when you get a minute?', lastAtText: '8:15 AM', unread: 2 }),
    summary({ id: 'c-lee', person: lee, lastText: 'Thanks, got it.', lastIsMine: true, lastAtText: 'Dec 18' }),
  ],
  ...overrides,
})

export function refused(code: string, text: string) {
  return HttpResponse.json({ error: { code, message: text } }, { status: 403 })
}

export interface World {
  list: MessagesList
  threads: Record<string, Conversation>
  /** Pages before a message, by that message's id. */
  earlier: Record<string, Thread>
  support: Thread
  people: Person[]
}

export const world = (overrides: Partial<World> = {}): World => ({
  list: list(),
  threads: {
    'c-mika': mikaThread(),
    'c-dan': { id: 'c-dan', person: dan, hasEarlier: false, messages: [message('Can you look at the Juniper Flat tests when you get a minute?', { id: 'd-1' }), message('Whenever suits.', { id: 'd-2' })] },
    'c-lee': { id: 'c-lee', person: lee, hasEarlier: false, messages: [message('My last day is Friday.', { id: 'l-1', dayText: 'Friday, December 18' }), message('Thanks, got it.', { id: 'l-2', mine: true, dayText: 'Friday, December 18' })] },
  },
  earlier: {},
  support: supportThread(),
  people: [dan, luz, mika, sol],
  ...overrides,
})

const after = <T extends { id: string }>(all: T[], id: string | null) => (id ? all.slice(all.findIndex((x) => x.id === id) + 1) : all)

/**
 * Answers everything Messages asks, from a world the test can change while the page is open
 * (push a message into a thread and the next asking finds it). Keeps what was asked of it.
 */
export function answerMessages(now: World = world()) {
  const sent: { toUserId: string; text: string }[] = []
  const sentToSupport: string[] = []
  const markedRead: string[] = []
  const asked = { news: 0, count: 0, people: [] as string[] }
  const unread = () => now.list.support.unread + now.list.conversations.reduce((sum, x) => sum + x.unread, 0)
  const readIt = (id: string) => {
    now.list = { ...now.list, conversations: now.list.conversations.map((x) => (x.id === id ? { ...x, unread: 0 } : x)) }
  }

  server.use(
    http.get('*/api/app/messages', () => HttpResponse.json(now.list)),
    http.get('*/api/app/messages/unread-count', () => {
      asked.count++
      return HttpResponse.json(unread())
    }),
    http.get('*/api/app/messages/people', ({ request }) => {
      const filter = (new URL(request.url).searchParams.get('filter') ?? '').toLowerCase()
      asked.people.push(filter)
      return HttpResponse.json(now.people.filter((x) => x.name.toLowerCase().includes(filter)))
    }),
    http.get('*/api/app/messages/support', ({ request }) => {
      const before = new URL(request.url).searchParams.get('before')
      if (before) {
        return HttpResponse.json(now.earlier[before])
      }

      now.list = { ...now.list, support: { ...now.list.support, unread: 0 } }
      return HttpResponse.json(now.support)
    }),
    http.get('*/api/app/messages/support-new', ({ request }) => {
      asked.news++
      return HttpResponse.json(after(now.support.messages, new URL(request.url).searchParams.get('after')))
    }),
    http.post('*/api/app/messages/send-to-support', async ({ request }) => {
      const { text } = (await request.json()) as { text: string }
      sentToSupport.push(text)
      now.support = { ...now.support, messages: [...now.support.messages, message(text.trim(), { mine: true, atText: '9:50 AM' })] }
      return HttpResponse.json(now.support)
    }),
    http.post('*/api/app/messages/mark-support-read', () => {
      markedRead.push('support')
      now.list = { ...now.list, support: { ...now.list.support, unread: 0 } }
      return new HttpResponse(null, { status: 204 })
    }),
    http.post('*/api/app/messages/send', async ({ request }) => {
      const body = (await request.json()) as { toUserId: string; text: string }
      sent.push(body)
      if (body.text.includes('too fast')) {
        return refused('WellStrap:Messages:TooFast', 'You are sending messages very quickly. Wait a moment and try again.')
      }

      const known = Object.values(now.threads).find((x) => x.person.id === body.toUserId)
      const to = known?.person ?? now.people.find((x) => x.id === body.toUserId)!
      const thread: Conversation = known ?? { id: `c-new-${to.id}`, person: to, hasEarlier: false, messages: [] }
      const next = { ...thread, messages: [...thread.messages, message(body.text.trim(), { mine: true, atText: '9:50 AM' })] }
      now.threads[next.id] = next
      if (!known) {
        now.list = { ...now.list, conversations: [summary({ id: next.id, person: to, lastText: body.text.trim(), lastIsMine: true, lastAtText: '9:50 AM' }), ...now.list.conversations] }
      }

      return HttpResponse.json(next)
    }),
    http.get('*/api/app/messages/:id/new', ({ request, params }) => {
      asked.news++
      return HttpResponse.json(after(now.threads[String(params.id)].messages, new URL(request.url).searchParams.get('after')))
    }),
    http.post('*/api/app/messages/:id/mark-read', ({ params }) => {
      markedRead.push(String(params.id))
      readIt(String(params.id))
      return new HttpResponse(null, { status: 204 })
    }),
    http.get('*/api/app/messages/:id', ({ request, params }) => {
      const thread = now.threads[String(params.id)]
      if (!thread) {
        return HttpResponse.json({ error: { message: 'There is no such conversation.' } }, { status: 404 })
      }

      const before = new URL(request.url).searchParams.get('before')
      if (before) {
        return HttpResponse.json({ ...thread, ...now.earlier[before] })
      }

      readIt(thread.id)
      return HttpResponse.json(thread)
    }),
  )

  return { now, sent, sentToSupport, markedRead, asked }
}

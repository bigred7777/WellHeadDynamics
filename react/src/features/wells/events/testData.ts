import { http, HttpResponse } from 'msw'
import { itemsByKind } from '@/features/setup/testData'
import { server } from '@/test/server'
import type { WellEvent, WellEventDetail } from './api'

/** A rod part that has the fixture well down. */
export const eventRow = (overrides: Partial<WellEvent> = {}): WellEvent => ({
  id: 'ev-1',
  wellId: 'well-1',
  wellName: 'Arroyo State # 14H',
  date: '2026-12-08',
  summary: 'Rod part',
  category: 1,
  reasonId: 'item-12-1',
  reasonName: 'Rod part',
  statusId: 'item-13-2',
  statusName: 'Waiting on rig',
  downFrom: '2026-12-08T14:30:00',
  backOn: null,
  isDown: true,
  isOpen: true,
  hoursDown: 33.47,
  routeName: 'Route A',
  isFieldOnly: false,
  ...overrides,
})

export const eventDetail = (overrides: Partial<WellEventDetail> = {}): WellEventDetail => ({
  ...eventRow({
    id: 'ev-2', date: '2026-05-30', summary: 'Pump change', reasonId: 'item-12-2', reasonName: 'Pump change', statusId: 'item-13-3', statusName: 'Complete',
    downFrom: '2026-05-30T16:00:00', backOn: '2026-06-03T09:15:00', isDown: false, isOpen: false, hoursDown: 89.25,
  }),
  workStarted: '2026-06-02',
  workEnded: '2026-06-03',
  contractor: 'Llano Well Service, rig 7',
  whatFailedId: 'item-14-2',
  whatFailedName: 'Pump',
  whatFailedActive: true,
  failureCauseId: 'item-15-2',
  failureCauseName: 'Wear',
  failureCauseActive: true,
  failureDepth: 5848,
  comments: 'Pump had 14 months in the hole.',
  expenseClass: null,
  afeNumber: null,
  days: [
    { id: 'day-1', workDate: '2026-06-02', hours: 9.5, narrative: 'Rigged up. Pulled rods and pump.' },
    { id: 'day-2', workDate: '2026-06-03', hours: 3, narrative: 'Hung on. Well pumping at 9:15.' },
  ],
  closedDaysLeft: [],
  ...overrides,
})

/** The well's events as its tab lists them: down now, a short outage, a job, and an event that did not stop the well. */
export const wellEvents = (): WellEvent[] => [
  eventRow(),
  eventRow({
    id: 'ev-3', date: '2026-09-19', summary: 'Breaker tripped in storm', category: 2, reasonId: 'item-12-3', reasonName: 'Electrical', statusId: 'item-13-3',
    statusName: 'Complete', downFrom: '2026-09-19T06:10:00', backOn: '2026-09-19T11:40:00', isDown: false, isOpen: false, hoursDown: 5.5, isFieldOnly: true,
  }),
  eventRow({
    id: 'ev-2', date: '2026-05-30', summary: 'Pump change', reasonId: 'item-12-2', reasonName: 'Pump change', statusId: 'item-13-3', statusName: 'Complete',
    downFrom: '2026-05-30T16:00:00', backOn: '2026-06-03T09:15:00', isDown: false, isOpen: false, hoursDown: 89.25,
  }),
  eventRow({
    id: 'ev-4', date: '2026-03-11', summary: 'Replaced stuffing box packing', category: 2, reasonId: null, reasonName: null, statusId: null, statusName: null,
    downFrom: null, isDown: false, isOpen: false, hoursDown: null,
  }),
]

const reason = (n: number, name: string, isActive = true) => ({ id: `item-12-${n}`, kind: 12, name, isActive, sortOrder: n * 10 })
const status = (n: number, name: string) => ({ id: `item-13-${n}`, kind: 13, name, isActive: true, sortOrder: n * 10 })
itemsByKind[12] = [reason(1, 'Rod part'), reason(2, 'Pump change'), reason(3, 'Electrical'), reason(4, 'Old reason', false)]
itemsByKind[13] = [status(1, 'Waiting on orders'), status(2, 'Waiting on rig'), status(3, 'Complete')]
const failed = (n: number, name: string, isActive = true) => ({ id: `item-14-${n}`, kind: 14, name, isActive, sortOrder: n * 10 })
const cause = (n: number, name: string, isActive = true) => ({ id: `item-15-${n}`, kind: 15, name, isActive, sortOrder: n * 10 })
// Kept in the tenant's own order, which is not the alphabet's.
itemsByKind[14] = [failed(1, 'Rods'), failed(2, 'Pump'), failed(3, 'Tubing'), failed(4, 'insert pump', false), failed(5, 'Other')]
itemsByKind[15] = [cause(1, 'Corrosion'), cause(2, 'Wear'), cause(3, 'Sand or solids'), cause(4, 'Rod wear', false)]

export interface SentEvent {
  method: string
  path: string
  body: unknown
}

/**
 * Answers the events of the fixture well and one event's detail, and records every change sent. A change
 * is answered with <paramref name="answer"/> unless <paramref name="refuse"/> gives a response.
 */
export function answerEvents(events: WellEvent[] = wellEvents(), detail: WellEventDetail = eventDetail(), refuse?: () => Response) {
  const sent: SentEvent[] = []
  const record = async ({ request }: { request: Request }) => {
    const url = new URL(request.url)
    const text = await request.text()
    sent.push({ method: request.method, path: url.pathname.replace('/api/app/well-events/', ''), body: text ? JSON.parse(text) : undefined })
    return refuse?.() ?? (request.method === 'DELETE' && !url.pathname.includes('/day/') ? new HttpResponse(null, { status: 204 }) : HttpResponse.json(detail))
  }
  server.use(
    http.get('*/api/app/well-events/well-1/for-well', () => HttpResponse.json({ items: events })),
    http.get('*/api/app/well-events/:id', () => HttpResponse.json(detail)),
    http.get('*/api/app/lists/items', ({ request }) => {
      const kind = Number(new URL(request.url).searchParams.get('kind'))
      return HttpResponse.json({ items: itemsByKind[kind] ?? [] })
    }),
    http.post('*/api/app/well-events/*', record),
    http.put('*/api/app/well-events/*', record),
    http.delete('*/api/app/well-events/*', record),
  )
  return sent
}

import { http, HttpResponse } from 'msw'
import { server } from '@/test/server'
import { eventDetail } from '../testData'
import type { BitRun, DrillBit, DrillingDayPage, DrillingDayRow, DrillingJobPage, TimeLine } from './api'

/** The job of the stage's mockups: ten days from March 2, 2026, to 8,400 ft, three bits, $421,800.00. */
const depths = [420, 1850, 1850, 3460, 5120, 6480, 7390, 8150, 8400, 8400]
const dayCosts = [31200, 25700, 91400, 26850, 26970, 26520, 27260, 27200, 29350, 109350]
const mudWeights = [8.6, 8.8, 8.8, 9.0, 9.2, 9.3, 9.4, 9.5, 9.6, 9.6]
const present = [
  'Spud. Drill 12-1/4 in surface hole', 'Drill surface hole to 1,850 ft. Circulate', 'Run and cement 8-5/8 in casing. WOC',
  'Nipple up, test BOP. Drill out. Drill 7-7/8 in hole', 'Drill 7-7/8 in hole', 'Drill 7-7/8 in hole', 'Drill to 7,390 ft. Trip for bit',
  'Drill 7-7/8 in hole', 'Drill to TD 8,400 ft. Circulate. Log', 'Run and cement 5-1/2 in casing. Release rig',
]

export const jobDays = (withCosts = true): DrillingDayRow[] => {
  let toDate = 0
  return depths.map((depth, i) => {
    toDate += dayCosts[i]
    return {
      dayId: `day-${i + 1}`, number: i + 1, date: `2026-03-${String(i + 2).padStart(2, '0')}`, daysFromSpud: i, depth,
      made: depth - (i === 0 ? 0 : depths[i - 1]), presentOperations: present[i], mudWeight: mudWeights[i], hours: i === 0 ? 18 : 24,
      cost: withCosts ? dayCosts[i] : null, costToDate: withCosts ? toDate : null,
    }
  })
}

const bit = (number: number, size: number, type: string, depthIn: number, depthOut: number, hours: number, mismatch: number | null = null): DrillBit => ({
  id: `bit-${number}`, number, size, make: 'Caprock Bits', type, serialNumber: `CB-${4400 + number}`, depthIn, depthOut, comments: null,
  label: `${number} · ${size} in ${type}`, hours, feet: depthOut - depthIn - (mismatch ?? 0), feetPerHour: Math.round(((depthOut - depthIn - (mismatch ?? 0)) / hours) * 10) / 10,
  runCount: number === 2 ? 4 : 2, mismatch,
})

export const jobBits = (): DrillBit[] => [bit(1, 12.25, 'Tricone', 0, 1850, 21.5), bit(2, 7.875, 'PDC', 1850, 7390, 78), bit(3, 7.875, 'PDC', 7390, 8400, 27.5)]

export const drillingJob = (overrides: Partial<DrillingJobPage> = {}): DrillingJobPage => ({
  eventId: 'ev-9', wellId: 'well-1', proposedDepth: 8400, days: jobDays(), bits: jobBits(),
  costsByClass: [{ class: 1, amount: 268300 }, { class: 2, amount: 153500 }],
  ...overrides,
})

/** The drilling job as the events service answers it. */
export const drillingEvent = (overrides: object = {}) =>
  eventDetail({
    id: 'ev-9', date: '2026-03-02', summary: 'Drill new well', category: 4, reasonId: null, reasonName: null, statusId: 'item-13-3', statusName: 'Complete',
    downFrom: null, backOn: null, isDown: false, isOpen: false, hoursDown: null, workStarted: '2026-03-02', workEnded: '2026-03-11',
    contractor: 'Llano Drilling', whatFailedId: null, whatFailedName: null, whatFailedActive: false, failureCauseId: null, failureCauseName: null, failureCauseActive: false, failureDepth: null, comments: null, expenseClass: 3, afeNumber: 'D-2603',
    days: jobDays().map((x) => ({ id: x.dayId, workDate: x.date, hours: x.hours, narrative: null })),
    drilling: {
      wellboreId: 'bore-1', wellboreName: 'Wellbore 1', rig: 'Rig 14', supervisor: 'R. Castellanos', proposedDepth: 8400,
      spudDate: '2026-03-02', totalDepthDate: '2026-03-10',
    },
    ...overrides,
  })

const line = (n: number, from: string, to: string, hours: number, operationName: string, description: string, depth: number | null = null, isNextDay = false): TimeLine => ({
  id: `line-${n}`, from, to, isNextDay, hours, operationId: `op-${operationName}`, operationName, description, depth,
})

export const dayLines = (): TimeLine[] => [
  line(1, '06:00:00', '14:30:00', 8.5, 'Drilling', 'Drill 7-7/8 in hole 3,460 to 4,210 ft', 4210),
  line(2, '14:30:00', '15:00:00', 0.5, 'Surveying', 'Survey at 4,180 ft: 0.75°'),
  line(3, '15:00:00', '23:00:00', 8, 'Drilling', 'Drill 4,210 to 4,790 ft', 4790),
  line(4, '23:00:00', '23:30:00', 0.5, 'Rig service', 'Service rig, grease crown'),
  line(5, '23:30:00', '05:30:00', 6, 'Drilling', 'Drill 4,790 to 5,120 ft', 5120, true),
  line(6, '05:30:00', '06:00:00', 0.5, 'Circulating', 'Circulate for connection gas', null, true),
]

export const dayRun = (): BitRun => ({
  id: 'run-1', bitId: 'bit-2', bitNumber: 2, bitLabel: '2 · 7.875 in PDC', hours: 22.5, feet: 1660, weightOnBit: 28, rotaryRpm: 65, motorRpm: 120,
  hoursToDate: 43.5, feetToDate: 3270,
})

/** Report 5 of the mockups. */
export const drillingDay = (overrides: Partial<DrillingDayPage> = {}): DrillingDayPage => ({
  eventId: 'ev-9', wellId: 'well-1', wellName: 'Mesa Verde Unit # 9', eventSummary: 'Drill new well', contractor: 'Llano Drilling', rig: 'Rig 14',
  supervisor: 'R. Castellanos', dayId: 'day-5', number: 5, date: '2026-03-06', previousDayId: 'day-4', nextDayId: 'day-6', hours: 24,
  summary: 'Drilled 3,460 to 5,120 ft with one survey and a rig service. No losses.', startTime: '06:00:00', depth: 5120, trueVerticalDepth: 5118, made: 1660,
  presentOperations: 'Drilling 7-7/8 in hole at 5,120 ft', mudType: 'Fresh water gel', mudWeight: 9.2, viscosity: 38, plasticViscosity: 9, yieldPoint: 12,
  waterLoss: 9.5, chlorides: 1800, solids: 5.5, comments: 'Shale shaker screens changed to 140 mesh.', lines: dayLines(), logHours: 24, runs: [dayRun()],
  bits: jobBits(),
  costsToday: [
    { expenseItemName: 'Fuel', serviceCompanyName: null, comment: null, amount: 2480 },
    { expenseItemName: 'Mud and chemicals', serviceCompanyName: 'Pecos Mud Supply', comment: null, amount: 3240 },
    { expenseItemName: 'Rentals', serviceCompanyName: null, comment: null, amount: 1150 },
    { expenseItemName: 'Rig day rate', serviceCompanyName: 'Llano Drilling', comment: null, amount: 18500 },
    { expenseItemName: 'Supervision', serviceCompanyName: null, comment: null, amount: 1600 },
  ],
  costToday: 26970, costToDate: 202120,
  ...overrides,
})

/** The day as someone without Job costs is answered. */
export const withoutCosts = { costsToday: null, costToday: null, costToDate: null }

export const operations = [
  { id: 'op-Rig up and rig down', name: 'Rig up and rig down', code: '01', isActive: true, sortOrder: 10, inUse: false },
  { id: 'op-Drilling', name: 'Drilling', code: '02', isActive: true, sortOrder: 20, inUse: true },
  { id: 'op-Tripping', name: 'Tripping', code: '06', isActive: true, sortOrder: 60, inUse: false },
  { id: 'op-Coring', name: 'Coring', code: '16', isActive: false, sortOrder: 160, inUse: false },
]

export interface SentDrilling {
  method: string
  path: string
  body: unknown
}

/**
 * Answers the drilling job and its days, and records every change sent. A change to a line, a run or a
 * day's figures is answered with the day; a change to a bit with the job; unless <paramref name="refuse"/> answers.
 */
export function answerDrilling(job: DrillingJobPage = drillingJob(), day: DrillingDayPage = drillingDay(), refuse?: () => Response) {
  const sent: SentDrilling[] = []
  const asked: string[] = []
  const record = async ({ request }: { request: Request }) => {
    const path = new URL(request.url).pathname.replace('/api/app/drilling/', '')
    const text = await request.text()
    sent.push({ method: request.method, path, body: text ? JSON.parse(text) : undefined })
    return refuse?.() ?? HttpResponse.json(path.includes('/bit') ? job : day)
  }
  server.use(
    http.get('*/api/app/drilling-operations', () => HttpResponse.json({ items: operations })),
    http.get('*/api/app/drilling/:id/day/:dayId', ({ params }) => {
      asked.push(`day ${String(params.dayId)}`)
      return HttpResponse.json({ ...day, dayId: String(params.dayId) })
    }),
    http.get('*/api/app/drilling/:id', () => {
      asked.push('job')
      return HttpResponse.json(job)
    }),
    http.post('*/api/app/drilling/*', record),
    http.put('*/api/app/drilling/*', record),
    http.delete('*/api/app/drilling/*', record),
  )
  return { sent, asked }
}

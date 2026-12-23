import type { Today, TodayCard, TodayLine } from './api'

const line = (overrides: Partial<TodayLine>): TodayLine => ({ wellId: null, batteryId: null, name: '', what: null, detail: '', marked: false, ...overrides })

export const cards: Record<string, TodayCard> = {
  'down-now': {
    key: 'down-now', count: 6, more: 1, from: null, to: null,
    lines: [
      line({ wellId: 'w5', name: 'Mesa Verde Unit # 5', what: 'Rod part', detail: '12.4 days', marked: true }),
      line({ wellId: 'w3', name: 'Juniper Flat # 3', what: 'Tubing leak', detail: '8.0 days', marked: true }),
      line({ wellId: 'w12', name: 'Cottonwood Draw # 12', what: 'Stuck pump', detail: '3.5 days' }),
      line({ wellId: 'w7', name: 'Sagebrush State # 7', what: 'Electrical', detail: '1.2 days' }),
      line({ wellId: 'w11', name: 'Mesa Verde Unit # 11', what: 'Flowline leak', detail: '0.4 days' }),
    ],
  },
  'no-gauge': {
    key: 'no-gauge', count: 3, more: 0, from: '2026-12-22', to: '2026-12-22',
    lines: [
      line({ batteryId: 'b1', name: 'Mesa Verde Central', what: 'Tank 2, Tank 3', detail: '2 tanks' }),
      line({ batteryId: 'b2', name: 'Juniper Flat Battery', what: 'Sales meter', detail: '1 meter' }),
    ],
  },
  'tests-overdue': {
    key: 'tests-overdue', count: 2, more: 0, from: null, to: null,
    lines: [line({ wellId: 'w4', name: 'Cottonwood Draw # 4', detail: 'never tested' }), line({ wellId: 'w9', name: 'Juniper Flat # 9', detail: '214 days' })],
  },
  'under-target': {
    key: 'under-target', count: 1, more: 0, from: '2026-12-16', to: '2026-12-22',
    lines: [line({ wellId: 'w3', name: 'Juniper Flat # 3', detail: '22 of 91 bbl · 76% under' })],
  },
  'units-due': {
    key: 'units-due', count: 1, more: 0, from: null, to: '2026-12-23',
    lines: [line({ wellId: 'w7', name: 'Sagebrush State # 7', detail: 'due Nov 30 · 23 days over' })],
  },
  'failed-again': {
    key: 'failed-again', count: 0, more: 0, from: '2026-11-24', to: '2026-12-23', lines: [],
  },
}

export const today = (overrides: Partial<Today> = {}): Today => ({
  date: '2026-12-23',
  workedOutAtText: '6:42 AM CST',
  wells: 212,
  things: 13,
  limits: { daysDown: 7, daysBetweenTests: 90, percentUnderTarget: 20 },
  mayRunReports: true,
  cards: Object.values(cards),
  ...overrides,
})

export const tenant = { tenant: { name: 'Caprock Ridge Energy', isAvailable: true } }
export const seesAll = { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Gauging': true, 'WellStrap.Production': true, 'WellStrap.Reports': true } }

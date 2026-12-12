import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * WellStrap's production API, as listed by the site's Swagger page. {id} is a battery or a well, as
 * each line says. A month is written 2026-12.
 *   GET  /api/app/production/month?Month=
 *   GET  /api/app/production/{batteryId}/battery-month?Month=
 *   GET  /api/app/production/{wellId}/for-well
 *   GET  /api/app/production/{wellId}/well-month?Month=
 *   POST /api/app/production/{batteryId}/recalculate
 */

/** Whether a battery's production of one product was shared among its wells on a day, or why not. The numbers are the server's. */
export const allocationStatus = { allocated: 1, notGauged: 2, noTest: 3, noProducingWell: 4 } as const
export type AllocationStatus = (typeof allocationStatus)[keyof typeof allocationStatus]

export interface BatteryMonthSummary {
  id: string
  name: string
  routeId: string | null
  routeName: string | null
  /** Completions taking part on the battery's last gauged day of the month. */
  wells: number
  oil: number
  water: number
  gas: number
  daysGauged: number
  /** Of those, the days on which oil, water or gas could not be shared among the wells. */
  daysNotAllocated: number
}

export interface ProductionMonth {
  month: string
  /** The days of the month that have come. */
  days: number
  /** By route, then name. */
  batteries: BatteryMonthSummary[]
}

export interface BatteryDay {
  date: string
  oil: number
  water: number
  gas: number
  oilStatus: AllocationStatus
  waterStatus: AllocationStatus
  gasStatus: AllocationStatus
  participants: number
  producing: number
  lackingTest: number
  /** The sum of the rates the wells shared by; null when the product was not shared by rates. */
  oilTestTotal: number | null
  waterTestTotal: number | null
  gasTestTotal: number | null
}

/** What a completion was allocated on a day. A volume is null when that product was not allocated. */
export interface WellVolumes {
  date: string
  completionId: string
  oil: number | null
  water: number | null
  gas: number | null
  /** How much of the day the well was down, from its events. Zero when it was not. */
  hoursDown: number
  /**
   * The completion's share of the day: oil by its net oil interest, gas by its net gas interest, water by
   * its working interest. Null when the volume or its interest is missing; it is never the gross figure.
   * Sent with a well's own production; absent on a battery's pages.
   */
  netOil?: number | null
  netWater?: number | null
  netGas?: number | null
}

export interface BatteryMonthWell {
  completionId: string
  wellId: string | null
  name: string
  statusName: string | null
  isProducing: boolean
  testDate: string | null
  testOilRate: number | null
  testWaterRate: number | null
  testGasRate: number | null
  oilShare: number | null
  /** The days it took part; a day it was elsewhere is absent. */
  days: WellVolumes[]
}

export interface BatteryMonth {
  batteryId: string
  batteryName: string
  routeName: string | null
  month: string
  days: number
  closedThrough: string | null
  canRecalculate: boolean
  batteryDays: BatteryDay[]
  wells: BatteryMonthWell[]
}

export interface WellMonth {
  month: string
  completionId: string
  batteryNames: string[]
  oil: number
  water: number
  gas: number
  days: number
  daysAllocated: number
  daysProducing: number
  /** The month's net volumes; null when the interest is not entered. */
  netOil?: number | null
  netWater?: number | null
  netGas?: number | null
  /** The oil target over the days oil was allocated; null when no such day had one. */
  oilTarget?: number | null
  netOilTarget?: number | null
  /** Oil made on the days that had a target, less the target, and as a percentage of it. */
  oilDifference?: number | null
  oilPercent?: number | null
  netOilDifference?: number | null
  netOilPercent?: number | null
  /** Days with production on which the completion was producing and had no target. */
  daysWithoutTarget?: number
}

export interface WellProductionCompletion {
  completionId: string
  name: string
  /** Fractions from 0 to 1, as entered on the completion. */
  workingInterest?: number | null
  netOilInterest?: number | null
  netGasInterest?: number | null
  /** The date of the latest change of interests within what is shown, or null when there was none. */
  interestChangedOn?: string | null
  /** Which interests are not entered, in words, or null when all are. */
  missingInterests?: string | null
  hasTargets?: boolean
}

export interface WellProduction {
  completions: WellProductionCompletion[]
  /** Newest first, then by completion. */
  months: WellMonth[]
}

/** How far back the history graph reaches. The first two are by day, the others by month. */
export type WellHistoryRange = 'days90' | 'year1' | 'years3' | 'all'

/** As the service numbers them. */
export const wellHistoryRanges: WellHistoryRange[] = ['days90', 'year1', 'years3', 'all']

/** What a completion made per day, on a day or on average over a month. */
export interface WellHistoryPoint {
  /** The day, or the first of the month. */
  date: string
  completionId: string
  oil: number | null
  water: number | null
  gas: number | null
  netOil?: number | null
  netWater?: number | null
  netGas?: number | null
  /** The days each figure rests on. */
  oilDays: number
  waterDays: number
  gasDays: number
  /** The days the completion took part in a battery's allocation in the period. */
  days: number
}

export interface WellHistoryTarget {
  id: string
  completionId: string
  from: string
  to: string | null
  oil: number | null
  water: number | null
  gas: number | null
}

export interface WellHistory {
  range: number
  monthly: boolean
  from: string
  to: string
  completions: WellProductionCompletion[]
  /** Oldest first, then by completion. */
  points: WellHistoryPoint[]
  targets: WellHistoryTarget[]
}

export interface WellDay extends WellVolumes {
  batteryId: string
  batteryName: string
  oilShare: number | null
  oilStatus: AllocationStatus
  waterStatus: AllocationStatus
  gasStatus: AllocationStatus
  testDate: string | null
  testOilRate: number | null
  testWaterRate: number | null
  testGasRate: number | null
  isProducing: boolean
}

export const productionKey = ['production'] as const

export function useProductionMonth(month: string) {
  return useQuery({
    queryKey: [...productionKey, 'month', month],
    queryFn: () => apiFetch<ProductionMonth>(`/api/app/production/month?Month=${month}`),
  })
}

const batteryMonthKey = (batteryId: string, month: string) => [...productionKey, 'battery', batteryId, month] as const

export function useBatteryMonth(batteryId: string, month: string) {
  return useQuery({
    queryKey: batteryMonthKey(batteryId, month),
    queryFn: () => apiFetch<BatteryMonth>(`/api/app/production/${batteryId}/battery-month?Month=${month}`),
  })
}

export function useWellProduction(wellId: string) {
  return useQuery({
    queryKey: [...productionKey, 'well', wellId],
    queryFn: () => apiFetch<WellProduction>(`/api/app/production/${wellId}/for-well`),
  })
}

export function useWellHistory(wellId: string, range: WellHistoryRange) {
  return useQuery({
    queryKey: [...productionKey, 'well', wellId, 'history', range],
    queryFn: () => apiFetch<WellHistory>(`/api/app/production/${wellId}/well-history?Range=${wellHistoryRanges.indexOf(range)}`),
  })
}

export function useWellMonth(wellId: string, month: string | null) {
  return useQuery({
    queryKey: [...productionKey, 'well', wellId, month],
    queryFn: async () => (await apiFetch<{ items: WellDay[] }>(`/api/app/production/${wellId}/well-month?Month=${month}`)).items,
    enabled: month !== null,
  })
}

/** Has a battery's month allocated again. The answer is the month as it then is. */
export function useRecalculateMonth(batteryId: string, month: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (includeClosed: boolean) =>
      apiFetch<BatteryMonth>(`/api/app/production/${batteryId}/recalculate`, { method: 'POST', body: { month, includeClosed } }),
    onSuccess: async (result) => {
      queryClient.setQueryData(batteryMonthKey(batteryId, month), result)
      // The month list and the wells' tabs show these days too; this month itself was just answered.
      await queryClient.invalidateQueries({
        queryKey: productionKey,
        predicate: (query) => !(query.queryKey[1] === 'battery' && query.queryKey[2] === batteryId && query.queryKey[3] === month),
      })
    },
  })
}

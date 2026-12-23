import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * What needs a look this morning:
 *   GET /api/app/today
 *   GET /api/app/today/limits
 *   PUT /api/app/today/limits
 */
const base = '/api/app/today'

export interface TodayLimits {
  /** A well down longer than this many days is marked. */
  daysDown: number
  /** A producing well not tested for longer than this many days is overdue. */
  daysBetweenTests: number
  /** A well whose oil over seven days is below target by more than this percent is listed. */
  percentUnderTarget: number
}

export interface TodayLine {
  wellId: string | null
  batteryId: string | null
  /** The well or battery. */
  name: string
  /** What it is about: a reason, the tanks, what failed. */
  what: string | null
  /** The figure: "12.4 days", "2 tanks", "never tested". */
  detail: string
  /** Past the tenant's limit. */
  marked: boolean
}

export type TodayCardKey = 'down-now' | 'no-gauge' | 'tests-overdue' | 'under-target' | 'units-due' | 'failed-again'

export interface TodayCard {
  key: TodayCardKey | string
  /** Everything that qualifies, not only the lines sent. */
  count: number
  /** The first five. */
  lines: TodayLine[]
  /** How many lines there are beyond those sent. One line may be several things, so not always count less lines. */
  more: number
  /** The dates the card used, for the report it leads to. */
  from: string | null
  to: string | null
}

export interface Today {
  /** The tenant's today. */
  date: string
  /** "6:42 AM CST" */
  workedOutAtText: string
  /** How many wells the person may see. */
  wells: number
  things: number
  limits: TodayLimits
  mayRunReports: boolean
  /** Only the cards for data the person may see. None means no Today for them. */
  cards: TodayCard[]
}

export const todayKey = ['today'] as const
export const todayLimitsKey = ['today', 'limits'] as const

export function useToday(enabled: boolean) {
  return useQuery({ queryKey: todayKey, queryFn: () => apiFetch<Today>(base), enabled })
}

export function useTodayLimits() {
  return useQuery({ queryKey: todayLimitsKey, queryFn: () => apiFetch<TodayLimits>(`${base}/limits`) })
}

export function useSaveTodayLimits() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (limits: TodayLimits) => apiFetch<TodayLimits>(`${base}/limits`, { method: 'PUT', body: limits }),
    // What the page marks moves with the limits.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: todayKey }),
  })
}

export const defaultLimits: TodayLimits = { daysDown: 7, daysBetweenTests: 90, percentUnderTarget: 20 }

import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * Well events, as listed by the site's Swagger page. Methods that start an event take the well's id;
 * the others take the event's.
 *   GET    /api/app/well-events?view=&category=&reasonId=&leaseId=&routeId=&from=&to=&skipCount=&maxResultCount=
 *   GET    /api/app/well-events/{wellId}/for-well
 *   POST   /api/app/well-events/{wellId}                 a full event
 *   POST   /api/app/well-events/{wellId}/mark-down
 *   GET, PUT, DELETE /api/app/well-events/{id}
 *   PUT    /api/app/well-events/{id}/field               the down time, back-on time, reason and comments only
 *   POST   /api/app/well-events/{id}/mark-back-on
 *   POST   /api/app/well-events/{id}/day
 *   PUT, DELETE /api/app/well-events/{id}/day/{dayId}
 *
 * Times are wall-clock times with no zone, written 2026-12-08T14:30:00.
 */
const base = '/api/app/well-events'

export const eventCategories = { subsurface: 1, surface: 2, other: 3, drilling: 4 } as const
export type EventCategory = (typeof eventCategories)[keyof typeof eventCategories]
export const categoryLabels: Record<EventCategory, string> = { 1: 'Subsurface', 2: 'Surface', 3: 'Other', 4: 'Drilling' }

export const eventViews = { downNow: 0, open: 1, all: 2 } as const
export type EventView = (typeof eventViews)[keyof typeof eventViews]

export interface WellEvent {
  id: string
  wellId: string
  wellName: string
  /** The day the event is filed under. */
  date: string
  summary: string
  category: EventCategory
  reasonId: string | null
  reasonName: string | null
  statusId: string | null
  statusName: string | null
  downFrom: string | null
  backOn: string | null
  isDown: boolean
  isOpen: boolean
  /** To now for a well still down; null when the event did not stop the well. */
  hoursDown: number | null
  routeName: string | null
  /** Nothing set beyond what field entry sets, so field entry may delete it. */
  isFieldOnly: boolean
}

export interface EventDay {
  id: string
  workDate: string
  hours: number | null
  narrative: string | null
}

export interface WellEventDetail extends WellEvent {
  workStarted: string | null
  workEnded: string | null
  contractor: string | null
  /** An entry of the tenant's "What failed" list. */
  whatFailedId: string | null
  whatFailedName: string | null
  /** False when the entry has been made inactive: it stays on this event and is not offered for others. */
  whatFailedActive: boolean
  /** An entry of the tenant's "Failure causes" list. */
  failureCauseId: string | null
  failureCauseName: string | null
  failureCauseActive: boolean
  failureDepth: number | null
  comments: string | null
  /** How the event's cost is budgeted: 1 lease operating expense, 2 workover, 3 capital. Not money. */
  expenseClass: 1 | 2 | 3 | null
  /** The number of the job's approved budget. Its amount is with the job costs, for those who may see them. */
  afeNumber: string | null
  days: EventDay[]
  /** Closed days this event's downtime covers that were left as they were. */
  closedDaysLeft: string[]
  /** Set for an event of the Drilling category: a drilling job. */
  drilling?: DrillingJob | null
}

/** What a drilling job says beyond what every event says. The spud and TD dates are the wellbore's own. */
export interface DrillingJob {
  wellboreId: string
  wellboreName: string
  rig: string | null
  supervisor: string | null
  proposedDepth: number | null
  spudDate: string | null
  totalDepthDate: string | null
}

export interface EventFields {
  category: EventCategory
  summary: string
  reasonId: string | null
  statusId: string | null
  downFrom: string | null
  backOn: string | null
  workStarted: string | null
  workEnded: string | null
  contractor: string | null
  whatFailedId: string | null
  failureCauseId: string | null
  failureDepth: number | null
  comments: string | null
  expenseClass: 1 | 2 | 3 | null
  /** Needed for the Drilling category; null for any other. */
  drilling: Pick<DrillingJob, 'wellboreId' | 'rig' | 'supervisor' | 'proposedDepth'> | null
}

export type FieldEventFields = Pick<EventFields, 'downFrom' | 'backOn' | 'reasonId' | 'comments'>
export type DayFields = Omit<EventDay, 'id'>

export interface EventListQuery {
  view: EventView
  category?: EventCategory
  reasonId?: string
  leaseId?: string
  routeId?: string
  from?: string
  to?: string
  /** Zero-based. */
  page: number
}

export interface EventList {
  items: WellEvent[]
  totalCount: number
  downNowCount: number
  openCount: number
}

export const eventsPageSize = 50

const eventsKey = ['well-events'] as const

export function useWellEvents(wellId: string) {
  return useQuery({
    queryKey: [...eventsKey, 'well', wellId],
    queryFn: async () => (await apiFetch<{ items: WellEvent[] }>(`${base}/${wellId}/for-well`)).items,
  })
}

export function useWellEvent(id: string) {
  return useQuery({ queryKey: [...eventsKey, 'event', id], queryFn: () => apiFetch<WellEventDetail>(`${base}/${id}`), retry: false })
}

export function useEventList(query: EventListQuery) {
  const params = new URLSearchParams({ view: String(query.view), skipCount: String(query.page * eventsPageSize), maxResultCount: String(eventsPageSize) })
  for (const key of ['category', 'reasonId', 'leaseId', 'routeId', 'from', 'to'] as const) {
    const value = query[key]
    if (value !== undefined && value !== '') {
      params.set(key, String(value))
    }
  }

  return useQuery({
    queryKey: [...eventsKey, 'list', params.toString()],
    queryFn: () => apiFetch<EventList>(`${base}?${params}`),
    placeholderData: keepPreviousData,
  })
}

/**
 * A change to an event can change who is down, the well's heading, and the shares of every day its
 * downtime touches, so everything on screen is read again.
 */
function useEventMutation<TInput, TResult>(mutationFn: (input: TInput) => Promise<TResult>) {
  const queryClient = useQueryClient()
  return useMutation({ mutationFn, onSuccess: () => queryClient.invalidateQueries() })
}

export const useMarkDown = (wellId: string) =>
  useEventMutation((input: { downFrom: string; reasonId: string | null; comments: string | null }) =>
    apiFetch<WellEventDetail>(`${base}/${wellId}/mark-down`, { method: 'POST', body: input }),
  )

export const useMarkBackOn = (eventId: string) =>
  useEventMutation((input: { backOn: string; comments: string | null }) =>
    apiFetch<WellEventDetail>(`${base}/${eventId}/mark-back-on`, { method: 'POST', body: input }),
  )

/** Adds an event to the well, or changes the whole of one. */
export const useSaveEvent = (wellId: string) =>
  useEventMutation(({ id, ...input }: EventFields & { id?: string }) =>
    id ? apiFetch<WellEventDetail>(`${base}/${id}`, { method: 'PUT', body: input }) : apiFetch<WellEventDetail>(`${base}/${wellId}`, { method: 'POST', body: input }),
  )

/** Changes only what is entered from the field. */
export const useSaveFieldEvent = (eventId: string) =>
  useEventMutation((input: FieldEventFields) => apiFetch<WellEventDetail>(`${base}/${eventId}/field`, { method: 'PUT', body: input }))

export const useDeleteEvent = () => useEventMutation((id: string) => apiFetch(`${base}/${id}`, { method: 'DELETE' }))

export const useSaveDay = (eventId: string) =>
  useEventMutation(({ id, ...input }: DayFields & { id?: string }) =>
    id
      ? apiFetch<WellEventDetail>(`${base}/${eventId}/day/${id}`, { method: 'PUT', body: input })
      : apiFetch<WellEventDetail>(`${base}/${eventId}/day`, { method: 'POST', body: input }),
  )

export const useDeleteDay = (eventId: string) =>
  useEventMutation((dayId: string) => apiFetch<WellEventDetail>(`${base}/${eventId}/day/${dayId}`, { method: 'DELETE' }))

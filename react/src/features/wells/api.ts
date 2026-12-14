import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef } from 'react'
import { leavesAccessCode } from '@/features/access/myAccess'
import { ApiError, apiFetch } from '@/lib/api/client'

/*
 * WellStrap's wells API, as listed by the site's Swagger page:
 *   GET    /api/app/wells?filter=&operatorId=&statusId=&classId=&liftTypeId=&routeId=&foremanId=&state=&sorting=&skipCount=&maxResultCount=
 *   POST   /api/app/wells
 *   GET, PUT, DELETE /api/app/wells/{id}
 *   POST   /api/app/wells/{id}/wellbore
 *   PUT, DELETE /api/app/wells/{id}/wellbore/{wellboreId}
 *   PUT    /api/app/wells/{id}/wellbore-location/{wellboreId}
 *   POST   /api/app/wells/{id}/completion/{wellboreId}
 *   PUT, DELETE /api/app/wells/{id}/completion/{completionId}
 *   POST   /api/app/wells/{id}/record-change/{completionId}
 *   POST   /api/app/wells/{id}/correct-assignment?completionId=&assignmentId=
 *   DELETE /api/app/wells/{id}/assignment?completionId=&assignmentId=
 */
const base = '/api/app/wells'

export const wellsPageSize = 25

export const sortFields = ['leaseName', 'wellNumber', 'operatorName', 'apiNumber', 'county', 'state', 'statusName'] as const
export type SortField = (typeof sortFields)[number]

/** Everything that decides what the well list shows. It lives in the page's address. */
export interface WellQuery {
  filter?: string
  operatorId?: string
  statusId?: string
  classId?: string
  liftTypeId?: string
  routeId?: string
  foremanId?: string
  state?: string
  /** A sort field, optionally followed by " desc". */
  sort?: string
  /** Zero-based. */
  page?: number
}

export interface WellListItem {
  id: string
  leaseName: string
  wellNumber: string
  operatorName: string
  apiNumber: string | null
  county: string | null
  state: string | null
  completionCount: number
  statusName: string | null
  statusCode: string | null
  className: string | null
  liftTypeName: string | null
  batteryName: string | null
  routeName: string | null
  foremanName: string | null
}

export interface NamedRef {
  id: string
  name: string
  isActive: boolean
  code?: string | null
}

export interface AssignmentInput {
  /** YYYY-MM-DD */
  effectiveDate: string
  statusId: string
  classId: string | null
  liftTypeId: string | null
  batteryId: string | null
  areaOfficeId: string | null
  superintendentId: string | null
  foremanId: string | null
  engineerId: string | null
  routeId: string | null
  comments: string | null
}

export interface Assignment {
  id: string
  effectiveDate: string
  status: NamedRef
  class: NamedRef | null
  liftType: NamedRef | null
  battery: NamedRef | null
  areaOffice: NamedRef | null
  superintendent: NamedRef | null
  foreman: NamedRef | null
  engineer: NamedRef | null
  route: NamedRef | null
  comments: string | null
}

export interface CompletionFields {
  name: string | null
  fieldId: string | null
  regulatoryId: string | null
  regulatoryLeaseName: string | null
  regulatoryWellNumber: string | null
  workingInterest: number | null
  netOilInterest: number | null
  netGasInterest: number | null
  oilGravity: number | null
  waterSpecificGravity: number | null
  gasSpecificGravity: number | null
  auxId1: string | null
  auxId2: string | null
  comments: string | null
}

export interface Completion extends CompletionFields {
  id: string
  number: number
  field: NamedRef | null
  current: Assignment
  /** Newest first. */
  history: Assignment[]
  /**
   * The completion's interests by date, newest first. The three interest fields above are those in
   * force today; the server reads them only when a completion is created.
   */
  interests: InterestEntry[]
  /** The date of the entry in force today, or null when there is none. */
  interestsSince: string | null
  /** The latest day gauging is closed through at a battery this completion has flowed to, and that battery. */
  closedThrough: string | null
  closedBatteryName: string | null
}

/** A completion's interests from a date, as fractions from 0 to 1. */
export interface InterestEntry {
  id: string
  effectiveDate: string
  workingInterest: number | null
  netOilInterest: number | null
  netGasInterest: number | null
  comments: string | null
}

export type InterestInput = Omit<InterestEntry, 'id'>

/** 1 kelly bushing, 2 ground level, 3 derrick floor. The numbers are the server's. */
export type DepthReference = 1 | 2 | 3

export const depthReferences: { value: DepthReference; label: string }[] = [
  { value: 1, label: 'Kelly bushing (KB)' },
  { value: 2, label: 'Ground level (GL)' },
  { value: 3, label: 'Derrick floor (DF)' },
]

export interface WellboreFields {
  name: string | null
  latitude: number | null
  longitude: number | null
  section: string | null
  block: string | null
  survey: string | null
  footageCalls: string | null
  generalLocation: string | null
  drivingDirections: string | null
  groundElevation: number | null
  kellyBushingHeight: number | null
  depthReference: DepthReference | null
  totalDepth: number | null
  plugBackDepth: number | null
  kickOffPoint: number | null
  /** The day drilling began, the day total depth was reached, and how deep the wellbore was meant to go. */
  spudDate?: string | null
  totalDepthDate?: string | null
  proposedDepth?: number | null
  /** The wellbore of the same well this one was sidetracked from, at the kick-off point. */
  parentWellboreId: string | null
  endOfCurve: number | null
  isHorizontal: boolean
  comments: string | null
}

export interface Wellbore extends WellboreFields {
  id: string
  number: number
  completions: Completion[]
}

export interface WellFields {
  leaseId: string
  wellNumber: string
  officialWellNumber: string | null
  apiNumber: string | null
  state: string | null
  county: string | null
  companyWellId: string | null
  regulatoryId: string | null
  auxId1: string | null
  auxId2: string | null
  wellGroupId: string | null
  comments: string | null
}

export interface WellOverview extends WellFields {
  id: string
  lease: NamedRef
  operator: NamedRef
  wellGroup: NamedRef | null
  wellbores: Wellbore[]
  /** When the well went down, if an event says it is down now: a wall-clock time with no zone. */
  downSince?: string | null
  downEventId?: string | null
  downSummary?: string | null
}

export interface CreateWellInput extends WellFields {
  wellbore: Partial<WellboreFields>
  completion: Partial<CompletionFields>
  assignment: AssignmentInput
}

const wellsKey = ['wells'] as const
const detailKey = (id: string) => [...wellsKey, 'detail', id] as const

/** Where a well's downhole records are kept. The hooks that read them are in detail/api.ts. */
export const downholeKey = (id: string) => [...wellsKey, 'downhole', id] as const

export function useWells(query: WellQuery) {
  return useQuery({
    queryKey: [...wellsKey, 'list', query],
    queryFn: () => {
      const params = new URLSearchParams()
      const add = (name: string, value: string | undefined) => value && params.set(name, value)
      add('filter', query.filter)
      add('operatorId', query.operatorId)
      add('statusId', query.statusId)
      add('classId', query.classId)
      add('liftTypeId', query.liftTypeId)
      add('routeId', query.routeId)
      add('foremanId', query.foremanId)
      add('state', query.state)
      add('sorting', query.sort)
      params.set('skipCount', String((query.page ?? 0) * wellsPageSize))
      params.set('maxResultCount', String(wellsPageSize))
      return apiFetch<{ totalCount: number; items: WellListItem[] }>(`${base}?${params}`)
    },
    // Keeps the current rows on screen while the next page or filter loads.
    placeholderData: keepPreviousData,
  })
}

export function useWell(id: string, enabled = true) {
  return useQuery({ queryKey: detailKey(id), queryFn: () => apiFetch<WellOverview>(`${base}/${id}`), retry: false, enabled })
}

/**
 * Every change answers with the well as it now stands; that replaces what is on screen, and the list is read again.
 *
 * A change can take the well out of a limited user's own access. The server refuses it the first time;
 * `leavesAccess` is then true, and `saveAndLeave` sends the same change again saying the user knows. After
 * that the well is no longer theirs to read, so what is held of it is dropped instead of replaced.
 */
function useWellMutation<TInput>(mutationFn: (input: TInput, confirmLeavesAccess: boolean) => Promise<WellOverview>) {
  const queryClient = useQueryClient()
  const confirmed = useRef(false)
  const mutation = useMutation({
    mutationFn: (input: TInput) => mutationFn(input, confirmed.current),
    onSuccess: async (well) => {
      if (confirmed.current) {
        queryClient.removeQueries({ queryKey: detailKey(well.id) })
        queryClient.removeQueries({ queryKey: downholeKey(well.id) })
      } else {
        queryClient.setQueryData(detailKey(well.id), well)
        // Wellbores and completions carry the downhole records, so adding or deleting one changes those too.
        await queryClient.invalidateQueries({ queryKey: downholeKey(well.id) })
      }

      await queryClient.invalidateQueries({ queryKey: [...wellsKey, 'list'] })
      await queryClient.invalidateQueries({ queryKey: ['setup', 'leases'] })
    },
    onSettled: () => {
      confirmed.current = false
    },
  })
  return {
    ...mutation,
    leavesAccess: mutation.error instanceof ApiError && mutation.error.code === leavesAccessCode,
    saveAndLeave: (onSaved: () => void) => {
      confirmed.current = true
      mutation.mutate(mutation.variables as TInput, { onSuccess: onSaved })
    },
  }
}

/** The query string that says the user knows the change takes the well out of their access. */
const leaving = (confirm: boolean, first: boolean) => (confirm ? `${first ? '?' : '&'}confirmLeavesAccess=true` : '')

export function useCreateWell() {
  return useWellMutation((input: CreateWellInput) => apiFetch<WellOverview>(base, { method: 'POST', body: input }))
}

export function useUpdateWell(id: string) {
  return useWellMutation((input: WellFields, confirm) =>
    apiFetch<WellOverview>(`${base}/${id}`, { method: 'PUT', body: confirm ? { ...input, confirmLeavesAccess: true } : input }),
  )
}

export function useDeleteWell() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch(`${base}/${id}`, { method: 'DELETE' }),
    onSuccess: async (_, id) => {
      queryClient.removeQueries({ queryKey: detailKey(id) })
      queryClient.removeQueries({ queryKey: downholeKey(id) })
      await queryClient.invalidateQueries({ queryKey: [...wellsKey, 'list'] })
      await queryClient.invalidateQueries({ queryKey: ['setup', 'leases'] })
    },
  })
}

export function useSaveWellbore(wellId: string) {
  return useWellMutation(({ wellboreId, ...input }: Partial<WellboreFields> & { wellboreId?: string }) =>
    wellboreId
      ? apiFetch<WellOverview>(`${base}/${wellId}/wellbore/${wellboreId}`, { method: 'PUT', body: input })
      : apiFetch<WellOverview>(`${base}/${wellId}/wellbore`, { method: 'POST', body: input }),
  )
}

/** Changes how a wellbore is found, and nothing else about it. Open to those who enter field readings. */
export function useSaveWellboreLocation(wellId: string) {
  return useWellMutation(({ wellboreId, ...input }: { wellboreId: string; generalLocation: string | null; drivingDirections: string | null }) =>
    apiFetch<WellOverview>(`${base}/${wellId}/wellbore-location/${wellboreId}`, { method: 'PUT', body: input }),
  )
}

export function useDeleteWellbore(wellId: string) {
  return useWellMutation((wellboreId: string, confirm) =>
    apiFetch<WellOverview>(`${base}/${wellId}/wellbore/${wellboreId}${leaving(confirm, true)}`, { method: 'DELETE' }),
  )
}

export type SaveCompletionInput = Partial<CompletionFields> &
  ({ completionId: string } | { wellboreId: string; firstAssignment: AssignmentInput })

export function useSaveCompletion(wellId: string) {
  return useWellMutation((input: SaveCompletionInput) => {
    if ('completionId' in input) {
      const { completionId, ...body } = input
      return apiFetch<WellOverview>(`${base}/${wellId}/completion/${completionId}`, { method: 'PUT', body })
    }

    const { wellboreId, ...body } = input
    return apiFetch<WellOverview>(`${base}/${wellId}/completion/${wellboreId}`, { method: 'POST', body })
  })
}

export function useDeleteCompletion(wellId: string) {
  return useWellMutation((completionId: string, confirm) =>
    apiFetch<WellOverview>(`${base}/${wellId}/completion/${completionId}${leaving(confirm, true)}`, { method: 'DELETE' }),
  )
}

export function useRecordChange(wellId: string, completionId: string) {
  return useWellMutation((input: AssignmentInput, confirm) =>
    apiFetch<WellOverview>(`${base}/${wellId}/record-change/${completionId}`, {
      method: 'POST',
      body: confirm ? { ...input, confirmLeavesAccess: true } : input,
    }),
  )
}

/** A new status and nothing else: the server carries the rest over from the entry in force on the date. */
export interface ChangeStatusInput {
  effectiveDate: string
  statusId: string
  comments: string | null
}

export function useChangeStatus(wellId: string, completionId: string) {
  // A user limited by status can change a well out of their own access this way, so it asks like the rest.
  return useWellMutation((input: ChangeStatusInput, confirm) =>
    apiFetch<WellOverview>(`${base}/${wellId}/change-status/${completionId}`, {
      method: 'POST',
      body: confirm ? { ...input, confirmLeavesAccess: true } : input,
    }),
  )
}

export function useRecordInterest(wellId: string, completionId: string) {
  return useWellMutation((input: InterestInput) =>
    apiFetch<WellOverview>(`${base}/${wellId}/record-interest/${completionId}`, { method: 'POST', body: input }),
  )
}

export function useCorrectInterest(wellId: string, completionId: string) {
  return useWellMutation(({ entryId, ...input }: InterestInput & { entryId: string }) =>
    apiFetch<WellOverview>(`${base}/${wellId}/correct-interest?completionId=${completionId}&entryId=${entryId}`, { method: 'POST', body: input }),
  )
}

export function useDeleteInterest(wellId: string, completionId: string) {
  return useWellMutation((entryId: string) =>
    apiFetch<WellOverview>(`${base}/${wellId}/interest?completionId=${completionId}&entryId=${entryId}`, { method: 'DELETE' }),
  )
}

export function useCorrectAssignment(wellId: string, completionId: string) {
  return useWellMutation(({ assignmentId, ...input }: AssignmentInput & { assignmentId: string }, confirm) =>
    apiFetch<WellOverview>(
      `${base}/${wellId}/correct-assignment?completionId=${completionId}&assignmentId=${assignmentId}`,
      { method: 'POST', body: confirm ? { ...input, confirmLeavesAccess: true } : input },
    ),
  )
}

export function useDeleteAssignment(wellId: string, completionId: string) {
  return useWellMutation((assignmentId: string, confirm) =>
    apiFetch<WellOverview>(`${base}/${wellId}/assignment?completionId=${completionId}&assignmentId=${assignmentId}${leaving(confirm, false)}`, {
      method: 'DELETE',
    }),
  )
}

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * WellStrap's setup API, as listed by the site's Swagger page:
 *   GET /api/app/operators             POST /api/app/operators
 *   PUT /api/app/operators/{id}        DELETE /api/app/operators/{id}
 *   GET /api/app/leases?operatorId=    POST, PUT /{id}, DELETE /{id} as above
 *   GET /api/app/batteries?includeInactive=   POST, PUT /{id}, DELETE /{id} as above
 *   (a battery's tanks and meters are in features/gauging/api.ts)
 *   GET /api/app/lists/items?kind=&includeInactive=
 *   POST /api/app/lists/item           PUT, DELETE /api/app/lists/{id}/item
 *   GET /api/app/lists/statuses        POST /api/app/lists/status       PUT, DELETE /api/app/lists/{id}/status
 *   GET /api/app/lists/classes         POST /api/app/lists/class        PUT, DELETE /api/app/lists/{id}/class
 *   GET /api/app/lists/lift-types      POST /api/app/lists/lift-type    PUT, DELETE /api/app/lists/{id}/lift-type
 *   GET /api/app/lists/string-types    POST /api/app/lists/string-type  PUT, DELETE /api/app/lists/{id}/string-type
 *   GET /api/app/lists/component-types?kind=   POST /api/app/lists/component-type   PUT, DELETE /api/app/lists/{id}/component-type
 *   GET /api/app/lists/plug-types      POST /api/app/lists/plug-type    PUT, DELETE /api/app/lists/{id}/plug-type
 *   GET /api/app/lists/cement-top-methods   POST /api/app/lists/cement-top-method   PUT, DELETE /api/app/lists/{id}/cement-top-method
 */

export interface Operator {
  id: string
  name: string
  leaseIdLabel: string | null
  wellIdLabel: string | null
  auxId1Label: string | null
  auxId2Label: string | null
  isActive: boolean
}

export interface Lease {
  id: string
  operatorId: string
  operatorName: string
  name: string
  officialName: string | null
  regulatoryId: string | null
  /** The regulator's district the lease is in, as the monthly statement groups leases. */
  regulatoryDistrict?: string | null
  companyLeaseId: string | null
  comments: string | null
  wellCount: number
}

export interface Battery {
  id: string
  operatorId: string
  operatorName: string
  name: string
  isActive: boolean
  /** The pumper's route the battery is gauged on. */
  routeId: string | null
  routeName: string | null
  closedThrough: string | null
  latitude: number | null
  longitude: number | null
  /** The permit under which production of more than one lease is commingled here. */
  comminglePermit?: string | null
  comments: string | null
}

/** The name-only lists. The numbers are the server's. */
export const listKinds = {
  field: 1,
  areaOffice: 2,
  superintendent: 3,
  foreman: 4,
  engineer: 5,
  route: 6,
  wellGroup: 7,
  formation: 8,
  meterType: 9,
  purchaserTransporter: 10,
  runTicketDisposition: 11,
  eventReason: 12,
  eventStatus: 13,
  failedItem: 14,
  failureCause: 15,
} as const

export type ListKind = (typeof listKinds)[keyof typeof listKinds]

export interface ListItem {
  id: string
  kind: ListKind
  name: string
  isActive: boolean
  sortOrder: number
  /** The disposition code oil is reported under: a meter type's oil meters, or a run ticket disposition's tickets. */
  oilDispositionCodeId?: string | null
  /** The disposition code a meter type's gas meters are reported under. */
  gasDispositionCodeId?: string | null
}

export interface CodedEntry {
  id: string
  code: string
  name: string
  isActive: boolean
  sortOrder: number
}

export interface CompletionStatus extends CodedEntry {
  isProducing: boolean
  includeInAllocation: boolean
  injectionReportingRequired: boolean
  /** Whether someone who may only change a well's status may put a well in this status. */
  statusOnlyMaySet: boolean
}

export interface CompletionClass extends CodedEntry {
  isProducing: boolean
  isInjection: boolean
}

export type LiftType = CodedEntry

/** The three lists whose entries carry a code. */
export type CodedList = 'status' | 'class' | 'lift-type'

const codedPlural: Record<CodedList, string> = { status: 'statuses', class: 'classes', 'lift-type': 'lift-types' }

/** What a string is. The numbers are the server's. */
export const stringKinds = { casing: 1, liner: 2, tubing: 3, rods: 4 } as const

export type StringKind = (typeof stringKinds)[keyof typeof stringKinds]

export const stringKindLabels: Record<StringKind, string> = { 1: 'Casing', 2: 'Liner', 3: 'Tubing', 4: 'Rods' }

/** A liner is built from casing parts, so component types come in three kinds, not four. */
export const componentKinds: StringKind[] = [stringKinds.casing, stringKinds.tubing, stringKinds.rods]

/** The kind of component a string of this kind is built from. */
export function componentKindFor(kind: StringKind): StringKind {
  return kind === stringKinds.liner ? stringKinds.casing : kind
}

export interface StringType extends CodedEntry {
  kind: StringKind
}

export interface SimpleEntry {
  id: string
  name: string
  isActive: boolean
  sortOrder: number
}

/** How the schematic draws a component. The numbers are the server's. */
export const componentSymbols = {
  generic: 0,
  pipe: 1,
  collar: 2,
  shoe: 3,
  hanger: 4,
  packer: 5,
  anchor: 6,
  nipple: 7,
  pump: 8,
  espPump: 9,
  espMotor: 10,
  gasSeparator: 11,
  sinkerBar: 12,
  polishedRod: 13,
  crossover: 14,
} as const

export type ComponentSymbol = (typeof componentSymbols)[keyof typeof componentSymbols]

export const componentSymbolLabels: Record<ComponentSymbol, string> = {
  0: 'Plain box',
  1: 'Pipe or rod',
  2: 'Collar',
  3: 'Shoe',
  4: 'Liner hanger',
  5: 'Packer',
  6: 'Anchor',
  7: 'Nipple',
  8: 'Pump',
  9: 'ESP pump',
  10: 'ESP motor',
  11: 'Gas separator',
  12: 'Sinker bar',
  13: 'Polished rod',
  14: 'Crossover',
}

/** How the schematic draws a plug or a piece of junk. The numbers are the server's. */
export const plugSymbols = { generic: 0, cementPlug: 1, bridgePlug: 2, retainer: 3, packer: 4, fish: 5, fill: 6 } as const

export type PlugSymbol = (typeof plugSymbols)[keyof typeof plugSymbols]

export const plugSymbolLabels: Record<PlugSymbol, string> = {
  0: 'Plain box',
  1: 'Cement plug',
  2: 'Bridge plug',
  3: 'Cement retainer',
  4: 'Packer',
  5: 'Fish or junk',
  6: 'Fill or sand',
}

export interface ComponentType extends SimpleEntry {
  kind: StringKind
  /** True for the pipe or rod itself, as opposed to the tools run with it. */
  isMainPipe: boolean
  symbol: ComponentSymbol
}

export interface PlugType extends SimpleEntry {
  symbol: PlugSymbol
}

export type CementTopMethod = SimpleEntry

/** The four lists that describe what is run in a well. */
export type DetailList = 'string-type' | 'component-type' | 'plug-type' | 'cement-top-method'

type Saved<T> = Omit<T, 'id'> & { id?: string }

const setupKey = ['setup'] as const

async function items<T>(path: string): Promise<T[]> {
  return (await apiFetch<{ items: T[] }>(path)).items
}

/** Every change on a setup screen can alter what other screens show, so all of them are read again. */
function useSetupMutation<TInput>(mutationFn: (input: TInput) => Promise<unknown>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: setupKey })
      await queryClient.invalidateQueries({ queryKey: ['wells'] })
      await queryClient.invalidateQueries({ queryKey: ['gauging'] })
    },
  })
}

function save<T>(base: string, suffix = '') {
  return ({ id, ...input }: Saved<T>) =>
    id
      ? apiFetch<T>(`${base}/${id}${suffix}`, { method: 'PUT', body: input })
      : apiFetch<T>(`${base}${suffix}`, { method: 'POST', body: input })
}

// Operators

export function useOperators() {
  return useQuery({ queryKey: [...setupKey, 'operators'], queryFn: () => items<Operator>('/api/app/operators') })
}

export function useSaveOperator() {
  return useSetupMutation(save<Operator>('/api/app/operators'))
}

export function useDeleteOperator() {
  return useSetupMutation((id: string) => apiFetch(`/api/app/operators/${id}`, { method: 'DELETE' }))
}

// Leases

export function useLeases(operatorId?: string) {
  return useQuery({
    queryKey: [...setupKey, 'leases', operatorId ?? 'all'],
    queryFn: () => items<Lease>(operatorId ? `/api/app/leases?operatorId=${operatorId}` : '/api/app/leases'),
  })
}

export function useSaveLease() {
  return useSetupMutation(save<Omit<Lease, 'operatorName' | 'wellCount'>>('/api/app/leases'))
}

export function useDeleteLease() {
  return useSetupMutation((id: string) => apiFetch(`/api/app/leases/${id}`, { method: 'DELETE' }))
}

// Batteries (always read with the inactive ones; screens decide what to show)

export function useBatteries() {
  return useQuery({
    queryKey: [...setupKey, 'batteries'],
    queryFn: () => items<Battery>('/api/app/batteries?includeInactive=true'),
  })
}

export function useSaveBattery() {
  return useSetupMutation(save<Omit<Battery, 'operatorName' | 'routeName' | 'closedThrough'>>('/api/app/batteries'))
}

export function useDeleteBattery() {
  return useSetupMutation((id: string) => apiFetch(`/api/app/batteries/${id}`, { method: 'DELETE' }))
}

// Lists (always read with the inactive entries; screens decide what to show)

export function useListItems(kind: ListKind, enabled = true) {
  return useQuery({
    queryKey: [...setupKey, 'items', kind],
    queryFn: () => items<ListItem>(`/api/app/lists/items?kind=${kind}&includeInactive=true`),
    enabled,
  })
}

export function useSaveListItem() {
  return useSetupMutation(({ id, ...input }: Saved<ListItem>) =>
    id
      ? apiFetch<ListItem>(`/api/app/lists/${id}/item`, { method: 'PUT', body: input })
      : apiFetch<ListItem>('/api/app/lists/item', { method: 'POST', body: input }),
  )
}

export function useDeleteListItem() {
  return useSetupMutation((id: string) => apiFetch(`/api/app/lists/${id}/item`, { method: 'DELETE' }))
}

function useCoded<T extends CodedEntry>(list: CodedList, enabled = true) {
  return useQuery({
    queryKey: [...setupKey, list],
    queryFn: () => items<T>(`/api/app/lists/${codedPlural[list]}?includeInactive=true`),
    enabled,
  })
}

export const useStatuses = (enabled = true) => useCoded<CompletionStatus>('status', enabled)
export const useClasses = (enabled = true) => useCoded<CompletionClass>('class', enabled)
export const useLiftTypes = (enabled = true) => useCoded<LiftType>('lift-type', enabled)

export function useStringTypes(enabled = true) {
  return useQuery({
    queryKey: [...setupKey, 'string-type'],
    queryFn: () => items<StringType>('/api/app/lists/string-types?includeInactive=true'),
    enabled,
  })
}

/** Component types, of one kind or of every kind. */
export function useComponentTypes(kind?: StringKind, enabled = true) {
  return useQuery({
    queryKey: [...setupKey, 'component-type', kind ?? 'all'],
    queryFn: () =>
      items<ComponentType>(`/api/app/lists/component-types?includeInactive=true${kind ? `&kind=${kind}` : ''}`),
    enabled,
  })
}

export function usePlugTypes(enabled = true) {
  return useQuery({
    queryKey: [...setupKey, 'plug-type'],
    queryFn: () => items<PlugType>('/api/app/lists/plug-types?includeInactive=true'),
    enabled,
  })
}

export function useCementTopMethods(enabled = true) {
  return useQuery({
    queryKey: [...setupKey, 'cement-top-method'],
    queryFn: () => items<CementTopMethod>('/api/app/lists/cement-top-methods?includeInactive=true'),
    enabled,
  })
}

type SavedEntry =
  | Saved<CompletionStatus>
  | Saved<CompletionClass>
  | Saved<LiftType>
  | Saved<StringType>
  | Saved<ComponentType>
  | Saved<PlugType>
  | Saved<SimpleEntry>

export function useSaveCodedEntry(list: CodedList | DetailList) {
  return useSetupMutation(({ id, ...input }: SavedEntry) =>
    id
      ? apiFetch(`/api/app/lists/${id}/${list}`, { method: 'PUT', body: input })
      : apiFetch(`/api/app/lists/${list}`, { method: 'POST', body: input }),
  )
}

export function useDeleteCodedEntry(list: CodedList | DetailList) {
  return useSetupMutation((id: string) => apiFetch(`/api/app/lists/${id}/${list}`, { method: 'DELETE' }))
}

/**
 * The entries to offer in a form: the active ones, plus the one already chosen
 * even if it has since been made inactive, so saving does not silently drop it.
 */
export function offered<T extends { id: string; isActive: boolean }>(all: T[] | undefined, chosenId?: string | null): T[] {
  return (all ?? []).filter((x) => x.isActive || x.id === chosenId)
}

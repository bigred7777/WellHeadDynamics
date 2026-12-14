import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * As listed by the site's Swagger page:
 *   GET  /api/app/user-access            every limited user, with counts by kind
 *   GET  /api/app/user-access/{id}       one user's switch and assignments
 *   PUT  /api/app/user-access/{id}       replace them (not one's own)
 *   POST /api/app/user-access/preview    what a selection reaches
 *   GET  /api/app/user-access/wells      wells to name one by one, searched for by text
 */
const base = '/api/app/user-access'

/** Whether a user is limited to what is assigned, and what is. */
export interface UserAccess {
  userId: string
  isLimited: boolean
  operatorIds: string[]
  leaseIds: string[]
  routeIds: string[]
  batteryIds: string[]
  foremanIds: string[]
  superintendentIds: string[]
  areaOfficeIds: string[]
  engineerIds: string[]
  wellGroupIds: string[]
  statusIds: string[]
  wellIds: string[]
  /** The wells named, for showing. Read from the server; what is saved is `wellIds`. */
  wells: AccessWell[]
}

/** A well as the Access dialog shows it. One the reader cannot see themselves comes without a name. */
export interface AccessWell {
  id: string
  name: string | null
  leaseName: string | null
}

export interface AccessSummary {
  userId: string
  isLimited: boolean
  operators: number
  leases: number
  routes: number
  batteries: number
  foremen: number
  superintendents: number
  areaOffices: number
  engineers: number
  wellGroups: number
  statuses: number
  wells: number
}

export interface AccessPreview {
  wells: number
  batteries: number
}

const key = ['user-access'] as const

/** The limited users by id. A user who is not in it sees everything. */
export function useAccessSummaries(enabled: boolean) {
  return useQuery({
    queryKey: [...key, 'list'],
    enabled,
    queryFn: async () => {
      const { items } = await apiFetch<{ items: AccessSummary[] }>(base)
      return new Map(items.map((x) => [x.userId, x]))
    },
  })
}

export function useUserAccess(userId: string) {
  // Always read fresh: the dialog starts from what is saved now, not from what was saved last time it was open.
  return useQuery({ queryKey: [...key, 'user', userId], queryFn: () => apiFetch<UserAccess>(`${base}/${userId}`), gcTime: 0 })
}

/** What a selection reaches, worked out by the server before anything is saved. */
export function useAccessPreview(selection: UserAccess | null) {
  return useQuery({
    queryKey: [...key, 'preview', selection],
    enabled: selection !== null,
    placeholderData: keepPreviousData,
    queryFn: () => apiFetch<AccessPreview>(`${base}/preview`, { method: 'POST', body: selection }),
  })
}

/** Wells to name one by one: up to twenty the server finds for the text, asked for from two letters on. */
export function useWellSearch(text: string) {
  return useQuery({
    queryKey: [...key, 'wells', text],
    enabled: text.length >= 2,
    placeholderData: keepPreviousData,
    queryFn: async () => (await apiFetch<{ items: AccessWell[] }>(`${base}/wells?filter=${encodeURIComponent(text)}`)).items,
  })
}

export function useSaveUserAccess(userId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (input: UserAccess) => apiFetch<UserAccess>(`${base}/${userId}`, { method: 'PUT', body: input }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: key }),
  })
}

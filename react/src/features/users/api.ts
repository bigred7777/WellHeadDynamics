import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * ABP's identity API, as listed by the site's Swagger page:
 *   GET   /api/identity/users?filter=&skipCount=&maxResultCount=
 *   POST  /api/identity/users
 *   PUT   /api/identity/users/{id}
 *   GET   /api/identity/users/{id}/roles
 *   GET   /api/identity/users/assignable-roles
 */
const base = '/api/identity/users'

export const usersPageSize = 20

export interface User {
  id: string
  userName: string
  email: string
  name: string | null
  surname: string | null
  phoneNumber: string | null
  isActive: boolean
  lockoutEnabled: boolean
  /** Sent back on update so two people editing the same user do not overwrite each other. */
  concurrencyStamp: string
}

export interface RoleName {
  id: string
  name: string
}

export interface SaveUserInput {
  /** Present when editing. */
  id?: string
  userName: string
  email: string
  name: string | null
  surname: string | null
  phoneNumber: string | null
  isActive: boolean
  lockoutEnabled: boolean
  roleNames: string[]
  /** Required for a new user. Omitted on edit to leave the password unchanged. */
  password?: string
  concurrencyStamp?: string
}

const usersKey = ['users'] as const

export function useUsers(filter: string, page: number) {
  return useQuery({
    queryKey: [...usersKey, 'list', filter, page],
    queryFn: () => {
      const query = new URLSearchParams({
        filter,
        skipCount: String(page * usersPageSize),
        maxResultCount: String(usersPageSize),
      })
      return apiFetch<{ totalCount: number; items: User[] }>(`${base}?${query}`)
    },
    // Keeps the current page on screen while the next one loads.
    placeholderData: keepPreviousData,
  })
}

export function useAssignableRoles() {
  return useQuery({
    queryKey: [...usersKey, 'assignable-roles'],
    queryFn: async () => (await apiFetch<{ items: RoleName[] }>(`${base}/assignable-roles`)).items,
  })
}

/** The names of the roles a user holds. Not fetched for a new user. */
export function useUserRoleNames(userId: string | undefined) {
  return useQuery({
    queryKey: [...usersKey, userId, 'roles'],
    queryFn: async () => (await apiFetch<{ items: RoleName[] }>(`${base}/${userId}/roles`)).items.map((r) => r.name),
    enabled: userId !== undefined,
    // Always read fresh, so the dialog never starts from an out-of-date set of roles.
    staleTime: 0,
    gcTime: 0,
  })
}

export function useSaveUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, ...input }: SaveUserInput) =>
      id
        ? apiFetch<User>(`${base}/${id}`, { method: 'PUT', body: input })
        : apiFetch<User>(base, { method: 'POST', body: input }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: usersKey }),
  })
}

/*
 * The locks wrong passwords put on accounts, the product's own:
 *   GET  /api/app/user-locks
 *   POST /api/app/user-locks/{id}/unlock
 */
export interface UserLock {
  userId: string
  /** "Locked until 9:47 AM", by the organization's clock. */
  untilText: string
}

const locksKey = ['users', 'locks'] as const

/** The accounts locked at this moment. An account whose time has passed is simply not among them. */
export function useUserLocks() {
  return useQuery({ queryKey: locksKey, queryFn: () => apiFetch<UserLock[]>('/api/app/user-locks') })
}

/** Ends an account's lock. Its password and everything else stay as they were. */
export function useUnlockUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/api/app/user-locks/${id}/unlock`, { method: 'POST' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: locksKey }),
  })
}

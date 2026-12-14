import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/** The kinds of thing a limited user can be assigned, as the server numbers them. */
export const accessKinds = {
  operator: 1,
  lease: 2,
  route: 3,
  battery: 4,
  foreman: 5,
  superintendent: 6,
  areaOffice: 7,
  engineer: 8,
  wellGroup: 9,
  status: 10,
  well: 11,
} as const

export type AccessKind = (typeof accessKinds)[keyof typeof accessKinds]

export interface MyAccess {
  isLimited: boolean
  assigned: { kind: AccessKind; name: string }[]
}

/** What the signed-in user is limited to, if they are: GET /api/app/user-access/mine. */
export function useMyAccess() {
  return useQuery({
    queryKey: ['user-access', 'mine'],
    queryFn: () => apiFetch<MyAccess>('/api/app/user-access/mine'),
    staleTime: 60 * 1000,
  })
}

/** The refusal that says a change would take a well out of the user's own access. */
export const leavesAccessCode = 'WellStrap:Access:WouldLeaveYourAccess'

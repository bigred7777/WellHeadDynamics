import { http, HttpResponse } from 'msw'
import { server } from '@/test/server'
import type { AccessSummary, UserAccess } from './accessApi'

export function userAccess(overrides: Partial<UserAccess> = {}): UserAccess {
  return {
    userId: 'id-2',
    isLimited: false,
    operatorIds: [],
    leaseIds: [],
    routeIds: [],
    batteryIds: [],
    foremanIds: [],
    superintendentIds: [],
    areaOfficeIds: [],
    engineerIds: [],
    wellGroupIds: [],
    statusIds: [],
    wellIds: [],
    wells: [],
    ...overrides,
  }
}

export function accessSummary(userId: string, overrides: Partial<AccessSummary> = {}): AccessSummary {
  return { userId, isLimited: true, operators: 0, leases: 0, routes: 0, batteries: 0, foremen: 0, superintendents: 0, areaOffices: 0, engineers: 0, wellGroups: 0, statuses: 0, wells: 0, ...overrides }
}

/** Answers everything the Access dialog's pickers read. */
export function answerPickers() {
  const item = (id: string, name: string) => ({ id, name, isActive: true })
  server.use(
    http.get('*/api/app/operators', () => HttpResponse.json({ items: [item('op-1', 'Caprock Ridge Energy'), item('op-2', 'Outside Partners')] })),
    http.get('*/api/app/leases', () => HttpResponse.json({ items: [item('lease-1', 'Mesa Verde Unit'), item('lease-2', 'Cottonwood Draw')] })),
    http.get('*/api/app/batteries', () => HttpResponse.json({ items: [item('bat-1', 'Mesa Verde Central'), item('bat-2', 'Cottonwood North')] })),
    http.get('*/api/app/lists/statuses', () =>
      HttpResponse.json({ items: [{ ...item('st-a', 'Active'), code: 'A' }, { ...item('st-tbp', 'To be plugged'), code: 'TBP' }] }),
    ),
    http.get('*/api/app/lists/items', ({ request }) => {
      const kind = new URL(request.url).searchParams.get('kind')
      const byKind: Record<string, object[]> = {
        '6': [item('route-1', 'North Loop'), item('route-2', 'South Loop'), item('route-3', 'River Road')],
        '4': [item('foreman-1', 'Rosa Delacroix'), item('foreman-2', 'Hank Oyelaran')],
        '3': [item('super-1', 'Marisol Whitaker')],
        '2': [item('office-1', 'Midland'), item('office-2', 'Hobbs')],
        '5': [item('eng-1', 'E. Okafor')],
        '7': [item('group-1', 'Waterflood pilot')],
      }
      return HttpResponse.json({ items: byKind[kind ?? ''] ?? [] })
    }),
  )
}

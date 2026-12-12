import { http, HttpResponse } from 'msw'
import { answerLists, battery, lease, operator } from '@/features/setup/testData'
import { server } from '@/test/server'

export const viewOnly = { grantedPolicies: { 'WellStrap.Wells': true } }
/** A pumper: sees wells and may enter field readings, and may not edit them. */
export const fieldEntry = { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Wells.FieldEntry': true } }
/** A foreman: may change a well's status and may not edit the well. */
export const statusOnly = { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Wells.Status': true } }
export const canEdit = { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Wells.Edit': true } }
export const canAll = {
  grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Wells.Edit': true, 'WellStrap.Wells.Delete': true },
}

export const row = (n: number, overrides: object = {}) => ({
  id: `well-${n}`,
  leaseName: 'Arroyo State',
  wellNumber: String(n),
  operatorName: 'Juniper Basin Oil',
  apiNumber: `30015${91000 + n}`,
  county: 'Eddy',
  state: 'NM',
  completionCount: 1,
  statusName: 'Active',
  statusCode: 'A',
  className: 'Oil',
  liftTypeName: 'Rod pump',
  batteryName: 'Arroyo Central',
  routeName: 'Route A',
  foremanName: 'Dana Ortiz',
  ...overrides,
})

const ref = (id: string, name: string, extra: object = {}) => ({ id, name, isActive: true, ...extra })

export const entry = (id: string, effectiveDate: string, overrides: object = {}) => ({
  id,
  effectiveDate,
  status: ref('st-a', 'Active', { code: 'A' }),
  class: ref('cl-oil', 'Oil', { code: 'OIL' }),
  liftType: ref('lt-rod', 'Rod pump', { code: 'ROD' }),
  battery: ref('bat-1', 'Battery 1'),
  areaOffice: null,
  superintendent: null,
  foreman: ref('item-4-1', 'Dana Ortiz'),
  engineer: null,
  route: ref('item-6-1', 'Route A'),
  comments: null,
  ...overrides,
})

/** An entry of a completion's interests, as fractions. */
export const interest = (id: string, effectiveDate: string, overrides: object = {}) => ({
  id,
  effectiveDate,
  workingInterest: null as number | null,
  netOilInterest: null as number | null,
  netGasInterest: null as number | null,
  comments: null as string | null,
  ...overrides,
})

export const completion = (n: number, history: object[], overrides: object = {}) => ({
  id: `comp-${n}`,
  number: n,
  name: null,
  fieldId: null,
  field: null,
  regulatoryId: null,
  regulatoryLeaseName: null,
  regulatoryWellNumber: null,
  workingInterest: 0.875,
  netOilInterest: null,
  netGasInterest: null,
  oilGravity: null,
  waterSpecificGravity: null,
  gasSpecificGravity: null,
  auxId1: null,
  auxId2: null,
  comments: null,
  current: history[0],
  history,
  interests: [interest('in-1', '2024-01-01', { workingInterest: 0.875 })],
  interestsSince: '2024-01-01',
  closedThrough: null,
  closedBatteryName: null,
  ...overrides,
})

export const wellbore = (n: number, completions: object[], overrides: object = {}) => ({
  id: `bore-${n}`,
  number: n,
  name: null,
  latitude: null,
  longitude: null,
  section: null,
  block: null,
  survey: null,
  footageCalls: null,
  generalLocation: null,
  drivingDirections: null,
  groundElevation: null,
  kellyBushingHeight: null,
  depthReference: null,
  totalDepth: 9000,
  plugBackDepth: null,
  kickOffPoint: null,
  parentWellboreId: null,
  endOfCurve: null,
  isHorizontal: false,
  comments: null,
  completions,
  ...overrides,
})

export const overview = (overrides: object = {}) => ({
  id: 'well-1',
  leaseId: 'lease-1',
  lease: ref('lease-1', 'Arroyo State'),
  operator: ref('op-1', 'Juniper Basin Oil'),
  wellNumber: '14H',
  officialWellNumber: null,
  apiNumber: '3001591234',
  state: 'NM',
  county: 'Eddy',
  companyWellId: null,
  regulatoryId: null,
  auxId1: null,
  auxId2: null,
  wellGroupId: null,
  wellGroup: null,
  comments: null,
  wellbores: [
    wellbore(1, [
      completion(1, [
        entry('as-2', '2025-06-01', { status: ref('st-si', 'Shut-in', { code: 'SI' }), comments: 'Waiting on workover.' }),
        entry('as-1', '2024-01-01'),
      ]),
    ]),
  ],
  ...overrides,
})

/** Answers everything a well form reads: the lists, the leases, the operators and the batteries. */
export function answerFormData() {
  answerLists()
  server.use(
    http.get('*/api/app/operators', () => HttpResponse.json({ items: [operator(1, { name: 'Juniper Basin Oil' })] })),
    http.get('*/api/app/leases', () => HttpResponse.json({ items: [lease(1, { name: 'Arroyo State' })] })),
    http.get('*/api/app/batteries', () => HttpResponse.json({ items: [battery(1), battery(2, { isActive: false })] })),
  )
}

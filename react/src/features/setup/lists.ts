import { listKinds, type CodedList, type DetailList, type ListKind } from './api'

/** One of the twenty lists a tenant manages, as the setup screen shows it. */
export interface ListDefinition {
  key: string
  label: string
  /** What one entry is called, for buttons and titles. */
  singular: string
  /** Set for the three lists whose entries carry a code. */
  coded?: CodedList
  /** Set for the thirteen name-only lists. */
  kind?: ListKind
  /** Set for the four lists that describe what is run in a well. */
  detail?: DetailList
}

export const listDefinitions: ListDefinition[] = [
  { key: 'status', label: 'Statuses', singular: 'status', coded: 'status' },
  { key: 'class', label: 'Classes', singular: 'class', coded: 'class' },
  { key: 'lift-type', label: 'Lift types', singular: 'lift type', coded: 'lift-type' },
  { key: 'field', label: 'Fields', singular: 'field', kind: listKinds.field },
  { key: 'area-office', label: 'Area offices', singular: 'area office', kind: listKinds.areaOffice },
  { key: 'superintendent', label: 'Superintendents', singular: 'superintendent', kind: listKinds.superintendent },
  { key: 'foreman', label: 'Foremen', singular: 'foreman', kind: listKinds.foreman },
  { key: 'engineer', label: 'Engineers', singular: 'engineer', kind: listKinds.engineer },
  { key: 'route', label: 'Routes', singular: 'route', kind: listKinds.route },
  { key: 'well-group', label: 'Well groups', singular: 'well group', kind: listKinds.wellGroup },
  { key: 'formation', label: 'Formations', singular: 'formation', kind: listKinds.formation },
  { key: 'string-type', label: 'String types', singular: 'string type', detail: 'string-type' },
  { key: 'component-type', label: 'Component types', singular: 'component type', detail: 'component-type' },
  { key: 'plug-type', label: 'Plug types', singular: 'plug type', detail: 'plug-type' },
  { key: 'cement-top-method', label: 'Cement top methods', singular: 'cement top method', detail: 'cement-top-method' },
  { key: 'meter-type', label: 'Meter types', singular: 'meter type', kind: listKinds.meterType },
  {
    key: 'purchaser-transporter',
    label: 'Purchasers and transporters',
    singular: 'purchaser or transporter',
    kind: listKinds.purchaserTransporter,
  },
  { key: 'disposition', label: 'Run ticket dispositions', singular: 'disposition', kind: listKinds.runTicketDisposition },
  { key: 'event-reason', label: 'Event reasons', singular: 'event reason', kind: listKinds.eventReason },
  { key: 'event-status', label: 'Event statuses', singular: 'event status', kind: listKinds.eventStatus },
  { key: 'failed-item', label: 'What failed', singular: 'entry', kind: listKinds.failedItem },
  { key: 'failure-cause', label: 'Failure causes', singular: 'failure cause', kind: listKinds.failureCause },
]

import { accessKinds, useMyAccess, type AccessKind } from './myAccess'

const words: Record<AccessKind, [string, string]> = {
  [accessKinds.operator]: ['operator', 'operators'],
  [accessKinds.lease]: ['lease', 'leases'],
  [accessKinds.route]: ['route', 'routes'],
  [accessKinds.battery]: ['battery', 'batteries'],
  [accessKinds.foreman]: ['foreman', 'foremen'],
  [accessKinds.superintendent]: ['superintendent', 'superintendents'],
  [accessKinds.areaOffice]: ['area office', 'area offices'],
  [accessKinds.engineer]: ['engineer', 'engineers'],
  [accessKinds.wellGroup]: ['well group', 'well groups'],
  [accessKinds.status]: ['status', 'statuses'],
  [accessKinds.well]: ['well', 'wells'],
}

/** Wells can be many: past this number the first is named and the rest are counted. */
const mostWellsNamed = 3

const counted = (kind: AccessKind, names: string[]) => kind === accessKinds.well && names.length > mostWellsNamed
const shown = (kind: AccessKind, names: string[]) => (counted(kind, names) ? names[0] : names.join(', '))
const rest = (kind: AccessKind, names: string[]) => (counted(kind, names) ? ` and ${names.length - 1} more` : '')

/**
 * Tells a limited user that they are, and to what, so a well they expected and do not see is
 * explained. Shows nothing to someone who sees everything.
 */
export function AccessNote() {
  const access = useMyAccess().data
  if (!access?.isLimited) {
    return null
  }

  if (access.assigned.length === 0) {
    return (
      <div role="note" className="mb-4 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
        <p className="font-semibold">Nothing has been assigned to you yet.</p>
        <p>Your access is limited and no routes, batteries, leases, wells or people are assigned. Ask an administrator.</p>
      </div>
    )
  }

  const kinds = [...new Set(access.assigned.map((x) => x.kind))]
  return (
    <p role="note" className="mb-4 rounded-md border border-slate-200 bg-slate-100 px-4 py-2 text-sm text-slate-700">
      Your access is limited to:{' '}
      {kinds.map((kind, index) => {
        const names = access.assigned.filter((x) => x.kind === kind).map((x) => x.name)
        return (
          <span key={kind}>
            {index > 0 && '; '}
            <span className="font-semibold">{shown(kind, names)}</span>
            {rest(kind, names)} ({words[kind][names.length === 1 ? 0 : 1]})
          </span>
        )
      })}
      . Wells elsewhere are not shown.
    </p>
  )
}

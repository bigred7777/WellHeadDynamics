import { Link, Outlet } from '@tanstack/react-router'
import { usePermission } from '@/lib/permissions'

const pages = [
  { label: 'Operators', to: '/setup/operators' },
  { label: 'Leases', to: '/setup/leases' },
  { label: 'Batteries', to: '/setup/batteries' },
  { label: 'Lists', to: '/setup/lists' },
  { label: 'Partners', to: '/setup/partners' },
  { label: 'Expense items', to: '/setup/expense-items' },
  { label: 'Service companies', to: '/setup/service-companies' },
  { label: 'Drilling operations', to: '/setup/drilling-operations' },
  { label: 'Disposition codes', to: '/setup/disposition-codes' },
  { label: 'Pumping units', to: '/setup/pumping-units' },
  { label: 'Time zone', to: '/setup/time-zone' },
  { label: "Today's limits", to: '/setup/today-limits' },
  { label: 'Scheduled mail', to: '/setup/scheduled-mail' },
] as const

/** The frame around the setup screens: one row of links to move between them. */
export function SetupLayout() {
  const canLoadDemoData = usePermission('WellStrap.DemoData')
  // Importing adds wells, so it is for someone who may also edit them.
  const canImportWells = usePermission('WellStrap.Wells.Edit')
  const shown = [
    ...pages,
    ...(canImportWells ? [{ label: 'Import wells', to: '/setup/import-wells' } as const] : []),
    ...(canLoadDemoData ? [{ label: 'Demo data', to: '/setup/demo-data' } as const] : []),
  ]
  return (
    <div>
      <nav aria-label="Setup" className="mb-6 flex gap-1 border-b border-slate-200 pb-2">
        {shown.map((page) => (
          <Link
            key={page.to}
            to={page.to}
            className="rounded-md px-3 py-1.5 text-sm font-medium text-slate-600 hover:bg-slate-100 hover:text-slate-900"
            activeProps={{ className: 'bg-slate-100 text-slate-900' }}
          >
            {page.label}
          </Link>
        ))}
      </nav>
      <Outlet />
    </div>
  )
}

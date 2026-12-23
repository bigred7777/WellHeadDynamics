import { Link, Outlet } from '@tanstack/react-router'
import { Button } from '@/components/ui/button'
import { useAppConfig } from '@/lib/api/appConfig'
import { useSession } from '@/lib/auth/session'
import { navItems } from './navItems'

/** The frame around every signed-in page: product name, tenant, navigation and the signed-in user. */
const todayPermissions = ['WellStrap.Wells', 'WellStrap.Gauging', 'WellStrap.Production']

export function AppLayout() {
  const { data: config } = useAppConfig()
  const { signOut } = useSession()

  const granted = config?.auth.grantedPolicies ?? {}
  // Today is a tenant's page, for anyone who has a card on it. It comes first.
  const hasToday = config?.currentTenant.isAvailable === true && todayPermissions.some((x) => granted[x] === true)
  const visibleItems = [
    ...(hasToday ? [{ label: 'Today', to: '/' } as const] : []),
    ...navItems.filter((item) => granted[item.permission] === true),
  ]

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900">
      <header className="border-b border-slate-200 bg-white print:hidden">
        <div className="mx-auto flex h-14 max-w-7xl items-center gap-6 px-4">
          <Link to="/" className="text-lg font-bold tracking-tight text-brand-700">
            WellStrap
          </Link>

          {config && (
            <span className="rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-medium text-slate-600">
              {config.currentTenant.name ?? 'Host'}
            </span>
          )}

          <nav aria-label="Main" className="flex flex-1 items-center gap-1">
            {visibleItems.map((item) => (
              <Link
                key={item.to}
                to={item.to}
                className="rounded-md px-3 py-1.5 text-sm font-medium text-slate-600 hover:bg-slate-100 hover:text-slate-900"
                activeProps={{ className: 'bg-slate-100 text-slate-900' }}
                // Every address is under "/", so Today is lit only on its own page.
                activeOptions={{ exact: item.to === '/' }}
              >
                {item.label}
              </Link>
            ))}
          </nav>

          <div className="flex items-center gap-3">
            {config?.currentUser.userName && (
              <span className="text-sm text-slate-600">{config.currentUser.userName}</span>
            )}
            {/* What a person has mailed to them is their own, so it sits by their name. The host side has none. */}
            {config?.currentTenant.isAvailable === true && (
              <Link to="/my-mail" className="text-sm font-medium text-brand-700 underline" activeProps={{ className: 'no-underline text-slate-900' }}>
                My mail
              </Link>
            )}
            <Button variant="outline" size="sm" onClick={signOut}>
              Sign out
            </Button>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-7xl px-4 py-8">
        <Outlet />
      </main>
    </div>
  )
}

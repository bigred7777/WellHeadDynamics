import { ErrorMessage } from '@/components/ui/error-message'
import { useToday } from '@/features/today/api'
import { TodayPage } from '@/features/today/TodayPage'
import { useAppConfig } from '@/lib/api/appConfig'

/** The permissions that give someone a card on the Today page. */
const cardPermissions = ['WellStrap.Wells', 'WellStrap.Gauging', 'WellStrap.Production']

/**
 * A tenant's people land on Today: what needs a look this morning. The host side, and someone in
 * a tenant who may see none of what Today counts, get the welcome.
 */
export function Home() {
  const { data: config } = useAppConfig()
  const inTenant = config?.currentTenant.isAvailable === true
  const granted = config?.auth.grantedPolicies ?? {}
  const hasCards = inTenant && cardPermissions.some((x) => granted[x] === true)
  const today = useToday(hasCards)

  if (hasCards && today.error) {
    return <ErrorMessage error={today.error} />
  }

  if (hasCards && today.data && today.data.cards.length > 0) {
    return <TodayPage today={today.data} />
  }

  if (hasCards && !today.data) {
    return <p className="text-sm text-slate-500">Working out today…</p>
  }

  return (
    <div>
      <h1 className="text-2xl font-semibold">Welcome{config?.currentUser.userName ? `, ${config.currentUser.userName}` : ''}</h1>
      <p className="mt-2 text-slate-600">
        {inTenant ? 'Use the navigation above to manage your organization.' : 'You are on the host side. Use the navigation above to manage tenants.'}
      </p>
    </div>
  )
}

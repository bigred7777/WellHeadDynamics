import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router'
import { render, renderHook } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import type { ReactElement, ReactNode } from 'react'
import { vi } from 'vitest'
import type { AppConfig } from '@/lib/api/appConfig'
import { SessionContext, type Session } from '@/lib/auth/session'
import { server } from './server'

export interface TestOptions {
  /** Permissions the signed-in user holds. Default: none. */
  grantedPolicies?: Record<string, boolean>
  /** The current tenant. Default: the host side (no tenant). */
  tenant?: { name: string; isAvailable: boolean }
  /** The sign-in state. Default: signed in. */
  auth?: { isAuthenticated: boolean; isLoading?: boolean; signInFailed?: boolean; signIn?: () => void; signOut?: () => void }
  /** The address the app starts at. Default: "/". */
  route?: string
  /** The tenant's time zone, as the server names it. Default: none, so today is the device's. */
  timeZone?: string
}

export function buildAppConfig(options: TestOptions = {}): AppConfig {
  return {
    currentUser: { isAuthenticated: true, userName: 'admin', email: 'admin@example.test' },
    currentTenant: options.tenant
      ? { id: '11111111-1111-1111-1111-111111111111', ...options.tenant }
      : { id: null, name: null, isAvailable: false },
    auth: { grantedPolicies: options.grantedPolicies ?? {} },
    extraProperties: options.timeZone ? { timeZone: options.timeZone } : {},
  }
}

function buildSession(options: TestOptions): Session {
  return {
    isLoading: options.auth?.isLoading ?? false,
    isAuthenticated: options.auth?.isAuthenticated ?? true,
    signInFailed: options.auth?.signInFailed ?? false,
    signIn: options.auth?.signIn ?? vi.fn(),
    signOut: options.auth?.signOut ?? vi.fn(),
  }
}

function Providers({ options, children }: { options: TestOptions; children: ReactNode }) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return (
    <QueryClientProvider client={queryClient}>
      <SessionContext.Provider value={buildSession(options)}>{children}</SessionContext.Provider>
    </QueryClientProvider>
  )
}

function answerAppConfig(options: TestOptions) {
  server.use(http.get('*/api/abp/application-configuration', () => HttpResponse.json(buildAppConfig(options))))
}

/**
 * Renders a component as it runs in the app: signed in (unless told
 * otherwise), inside a router, with the application configuration request
 * answered from the options.
 */
export function renderWithProviders(ui: ReactElement, options: TestOptions = {}) {
  answerAppConfig(options)

  // Whatever the address, the component under test is what is shown. Links
  // inside it need real routes to point at, so the app's paths are declared.
  const rootRoute = createRootRoute({ component: () => ui })
  const paths = [
    '/', '/tenants', '/users', '/roles', '/auth/callback',
    '/wells', '/wells/new', '/wells/$wellId',
    '/wells/$wellId/schematic', '/wells/$wellId/strings', '/wells/$wellId/hole', '/wells/$wellId/perforations', '/wells/$wellId/plugs',
    '/wells/$wellId/formations', '/wells/$wellId/fluid-levels', '/wells/$wellId/pumping-unit', '/setup/pumping-units', '/setup/time-zone', '/setup/today-limits', '/setup/scheduled-mail', '/setup/import-wells', '/my-mail',
    '/messages', '/messages/support', '/messages/$conversationId', '/support', '/support/$conversationId',
    '/wells/$wellId/tests', '/wells/$wellId/injection',
    '/setup/operators', '/setup/leases', '/setup/batteries', '/setup/batteries/$batteryId', '/setup/lists', '/setup/demo-data', '/setup/expense-items', '/setup/partners', '/setup/service-companies',
    '/gauging', '/gauging/$batteryId/$date',
    '/gauging/tests', '/gauging/tests/$batteryId/$date', '/gauging/injection',
    '/production', '/production/$batteryId/$month', '/wells/$wellId/production', '/wells/$wellId/surveys',
    '/reports', '/reports/$key',
    '/wells/$wellId/events', '/wells/$wellId/events/$eventId', '/wells/$wellId/events/$eventId/days/$dayId', '/events', '/setup/drilling-operations', '/setup/disposition-codes', '/reports/regulatory',
  ]
  const routeTree = rootRoute.addChildren(
    paths.map((path) => createRoute({ getParentRoute: () => rootRoute, path, component: () => null })),
  )
  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: [options.route ?? '/'] }),
  })

  const result = render(
    <Providers options={options}>
      <RouterProvider router={router as never} />
    </Providers>,
  )

  // The router is handed back so a test can check where the page went.
  return { ...result, router }
}

/** Runs a hook with the same providers as `renderWithProviders`, without a router. */
export function renderHookWithProviders<T>(hook: () => T, options: TestOptions = {}) {
  answerAppConfig(options)
  return renderHook(hook, {
    wrapper: ({ children }) => <Providers options={options}>{children}</Providers>,
  })
}

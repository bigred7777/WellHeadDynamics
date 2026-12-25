import { createRootRoute, createRoute, createRouter, Outlet } from '@tanstack/react-router'
import { AppLayout } from '@/components/layout/AppLayout'
import { DemoDataPage } from '@/features/demo-data/DemoDataPage'
import { GaugingPage } from '@/features/gauging/GaugingPage'
import { BatteryMonthPage } from '@/features/production/BatteryMonthPage'
import { parseProductionSearch } from '@/features/production/month'
import { ProductionPage } from '@/features/production/ProductionPage'
import { InjectionSheetPage } from '@/features/gauging/InjectionSheetPage'
import { parseGaugingSearch } from '@/features/gauging/search'
import { SheetPage } from '@/features/gauging/SheetPage'
import { TestBatteriesPage } from '@/features/gauging/TestBatteriesPage'
import { TestSheetPage } from '@/features/gauging/TestSheetPage'
import { ReportPage } from '@/features/reports/ReportPage'
import { ReportsPage } from '@/features/reports/ReportsPage'
import { parseRegulatorySearch } from '@/features/reports/regulatory/api'
import { RegulatoryMonthPage } from '@/features/reports/regulatory/RegulatoryMonthPage'
import { EventsPage } from '@/features/events/EventsPage'
import { parseEventsSearch, toEventsSearch } from '@/features/events/search'
import { parseReportSearch } from '@/features/reports/search'
import { RolesPage } from '@/features/roles/RolesPage'
import { BatteriesPage } from '@/features/setup/BatteriesPage'
import { BatteryEquipmentPage } from '@/features/setup/BatteryEquipmentPage'
import { DispositionCodesPage } from '@/features/setup/DispositionCodesPage'
import { PumpingUnitsSettingsPage } from '@/features/setup/PumpingUnitsSettingsPage'
import { TimeZonePage } from '@/features/setup/TimeZonePage'
import { TodayLimitsPage } from '@/features/setup/TodayLimitsPage'
import { ScheduledMailPage } from '@/features/setup/ScheduledMailPage'
import { ImportWellsPage } from '@/features/setup/import/ImportWellsPage'
import { MessagesPage } from '@/features/messages/MessagesPage'
import { MyMailPage } from '@/features/my-mail/MyMailPage'
import { SupportInboxPage } from '@/features/support/SupportInboxPage'
import { PumpingUnitTab } from '@/features/wells/pumping-unit/PumpingUnitTab'
import { DrillingOperationsPage } from '@/features/setup/DrillingOperationsPage'
import { ExpenseItemsPage } from '@/features/setup/ExpenseItemsPage'
import { LeasesPage } from '@/features/setup/LeasesPage'
import { ListsPage } from '@/features/setup/ListsPage'
import { OperatorsPage } from '@/features/setup/OperatorsPage'
import { PartnersPage } from '@/features/setup/PartnersPage'
import { ServiceCompaniesPage } from '@/features/setup/ServiceCompaniesPage'
import { SetupLayout } from '@/features/setup/SetupLayout'
import { EmailPage } from '@/features/email/EmailPage'
import { TenantsPage } from '@/features/tenants/TenantsPage'
import { UsersPage } from '@/features/users/UsersPage'
import { NewWellPage } from '@/features/wells/NewWellPage'
import { parseWellSearch } from '@/features/wells/search'
import { FluidLevelsTab } from '@/features/wells/detail/FluidLevelsTab'
import { InjectionTab } from '@/features/wells/detail/InjectionTab'
import { ProductionTab } from '@/features/wells/detail/ProductionTab'
import { SurveysTab } from '@/features/wells/surveys/SurveysTab'
import { EventsTab } from '@/features/wells/events/EventsTab'
import { DrillingDayPage } from '@/features/wells/events/drilling/DrillingDayPage'
import { EventPage } from '@/features/wells/events/EventPage'
import { TestsTab } from '@/features/wells/detail/TestsTab'
import { FormationsTab } from '@/features/wells/detail/FormationsTab'
import { HoleCementTab } from '@/features/wells/detail/HoleCementTab'
import { PerforationsTab } from '@/features/wells/detail/PerforationsTab'
import { PlugsTab } from '@/features/wells/detail/PlugsTab'
import { StringsTab } from '@/features/wells/detail/StringsTab'
import { SchematicTab } from '@/features/wells/schematic/SchematicTab'
import { parseSchematicSearch } from '@/features/wells/schematic/search'
import { WellLayout } from '@/features/wells/WellLayout'
import { WellOverviewPage } from '@/features/wells/WellOverviewPage'
import { WellsPage } from '@/features/wells/WellsPage'
import { RequireAuth } from '@/lib/auth/RequireAuth'
import { AuthCallback } from './AuthCallback'
import { Home } from './Home'

const rootRoute = createRootRoute({ component: Outlet })

// The sign-in callback sits outside the signed-in area: the user is not signed in yet when it loads.
const authCallbackRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/auth/callback',
  component: AuthCallback,
})

const signedInRoute = createRoute({
  getParentRoute: () => rootRoute,
  id: 'signed-in',
  component: () => (
    <RequireAuth>
      <AppLayout />
    </RequireAuth>
  ),
})

const homeRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/', component: Home })

const tenantsRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/tenants',
  component: TenantsPage,
})

const emailRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/email',
  component: EmailPage,
})

const usersRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/users',
  component: UsersPage,
})

const rolesRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/roles',
  component: RolesPage,
})

const wellsRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/wells',
  component: WellsPage,
  // What the list shows lives in the address, so it can be bookmarked and survives Back.
  validateSearch: parseWellSearch,
})
const newWellRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/wells/new', component: NewWellPage })
const wellRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/wells/$wellId', component: WellLayout })
const wellOverviewRoute = createRoute({ getParentRoute: () => wellRoute, path: '/', component: WellOverviewPage })
const wellSchematicRoute = createRoute({
  getParentRoute: () => wellRoute,
  path: 'schematic',
  component: SchematicTab,
  validateSearch: parseSchematicSearch,
})
const wellStringsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'strings', component: StringsTab })

const wellHoleRoute = createRoute({ getParentRoute: () => wellRoute, path: 'hole', component: HoleCementTab })
const wellPerforationsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'perforations', component: PerforationsTab })
const wellPlugsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'plugs', component: PlugsTab })
const wellFormationsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'formations', component: FormationsTab })
const wellFluidLevelsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'fluid-levels', component: FluidLevelsTab })
const wellPumpingUnitRoute = createRoute({ getParentRoute: () => wellRoute, path: 'pumping-unit', component: PumpingUnitTab })
const wellTestsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'tests', component: TestsTab })
const wellInjectionRoute = createRoute({ getParentRoute: () => wellRoute, path: 'injection', component: InjectionTab })
const wellProductionRoute = createRoute({
  getParentRoute: () => wellRoute,
  path: 'production',
  component: ProductionTab,
  // Gross is the address with nothing added; anything but "net" is dropped.
  validateSearch: (raw: Record<string, unknown>): { view?: 'net' } => (raw.view === 'net' ? { view: 'net' } : {}),
})
const wellSurveysRoute = createRoute({ getParentRoute: () => wellRoute, path: 'surveys', component: SurveysTab })
const wellEventsRoute = createRoute({ getParentRoute: () => wellRoute, path: 'events', component: EventsTab })
const wellEventRoute = createRoute({ getParentRoute: () => wellRoute, path: 'events/$eventId', component: EventPage })
const wellDrillingDayRoute = createRoute({ getParentRoute: () => wellRoute, path: 'events/$eventId/days/$dayId', component: DrillingDayPage })

const wellRoutes = [
  wellOverviewRoute,
  wellSchematicRoute,
  wellStringsRoute,
  wellHoleRoute,
  wellPerforationsRoute,
  wellPlugsRoute,
  wellFormationsRoute,
  wellFluidLevelsRoute, wellPumpingUnitRoute,
  wellTestsRoute,
  wellInjectionRoute,
  wellProductionRoute,
  wellSurveysRoute,
  wellEventsRoute,
  wellEventRoute,
  wellDrillingDayRoute,
]

const gaugingRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/gauging',
  component: GaugingPage,
  // The day, route and filter live in the address, so the list can be bookmarked and survives Back.
  validateSearch: parseGaugingSearch,
})
const sheetRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/gauging/$batteryId/$date',
  component: SheetPage,
})
const injectionSheetRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/gauging/injection',
  component: InjectionSheetPage,
  // The day, route and filter live in the address, as on the battery list.
  validateSearch: parseGaugingSearch,
})
const productionRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/production',
  component: ProductionPage,
  // The month and route live in the address.
  validateSearch: parseProductionSearch,
})
const eventsRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/events',
  component: EventsPage,
  // Which events are listed lives in the address, so "down now on the north route" can be bookmarked.
  validateSearch: (raw: Record<string, unknown>) => toEventsSearch(parseEventsSearch(raw)),
})
const reportsRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/reports', component: ReportsPage })
const myMailRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/my-mail', component: MyMailPage })
const messagesRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/messages', component: () => <MessagesPage /> })
const messagesSupportRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/messages/support', component: () => <MessagesPage support /> })
const messagesConversationRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/messages/$conversationId', component: () => <MessagesPage /> })
const supportRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/support', component: SupportInboxPage })
const supportConversationRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/support/$conversationId', component: SupportInboxPage })
const regulatoryMonthRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/reports/regulatory',
  component: RegulatoryMonthPage,
  // The month and the operator live in the address, so a month can be bookmarked or sent to someone.
  validateSearch: parseRegulatorySearch,
})
const reportRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/reports/$key',
  component: ReportPage,
  // What a report was last run with lives in the address, so it can be bookmarked or sent to someone.
  validateSearch: parseReportSearch,
})
const batteryMonthRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/production/$batteryId/$month',
  component: BatteryMonthPage,
})
const testBatteriesRoute = createRoute({ getParentRoute: () => signedInRoute, path: '/gauging/tests', component: TestBatteriesPage })
const testSheetRoute = createRoute({
  getParentRoute: () => signedInRoute,
  path: '/gauging/tests/$batteryId/$date',
  component: TestSheetPage,
})

const setupRoute = createRoute({ getParentRoute: () => signedInRoute, id: 'setup', component: SetupLayout })
const operatorsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/operators', component: OperatorsPage })
const leasesRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/leases', component: LeasesPage })
const batteriesRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/batteries', component: BatteriesPage })
const batteryEquipmentRoute = createRoute({
  getParentRoute: () => setupRoute,
  path: '/setup/batteries/$batteryId',
  component: BatteryEquipmentPage,
})
const listsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/lists', component: ListsPage })

const demoDataRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/demo-data', component: DemoDataPage })

const partnersRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/partners', component: PartnersPage })
const expenseItemsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/expense-items', component: ExpenseItemsPage })
const serviceCompaniesRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/service-companies', component: ServiceCompaniesPage })
const drillingOperationsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/drilling-operations', component: DrillingOperationsPage })
const dispositionCodesRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/disposition-codes', component: DispositionCodesPage })
const pumpingUnitsSettingsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/pumping-units', component: PumpingUnitsSettingsPage })
const timeZoneRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/time-zone', component: TimeZonePage })
const todayLimitsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/today-limits', component: TodayLimitsPage })
const scheduledMailRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/scheduled-mail', component: ScheduledMailPage })
const importWellsRoute = createRoute({ getParentRoute: () => setupRoute, path: '/setup/import-wells', component: ImportWellsPage })
const setupRoutes = [scheduledMailRoute, importWellsRoute, drillingOperationsRoute, dispositionCodesRoute, pumpingUnitsSettingsRoute, timeZoneRoute, todayLimitsRoute, operatorsRoute, leasesRoute, batteriesRoute, batteryEquipmentRoute, listsRoute, partnersRoute, expenseItemsRoute, serviceCompaniesRoute, demoDataRoute]

const routeTree = rootRoute.addChildren([
  authCallbackRoute,
  signedInRoute.addChildren([
    homeRoute,
    tenantsRoute,
    emailRoute,
    usersRoute,
    rolesRoute,
    wellsRoute,
    newWellRoute,
    wellRoute.addChildren(wellRoutes),
    gaugingRoute,
    testBatteriesRoute,
    productionRoute,
    batteryMonthRoute,
    eventsRoute,
    reportsRoute,
    myMailRoute,
    messagesRoute,
    messagesSupportRoute,
    messagesConversationRoute,
    supportRoute,
    supportConversationRoute,
    regulatoryMonthRoute,
    reportRoute,
    injectionSheetRoute,
    testSheetRoute,
    sheetRoute,
    setupRoute.addChildren(setupRoutes),
  ]),
])

export const router = createRouter({ routeTree, basepath: '/app' })

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}

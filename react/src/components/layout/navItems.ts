/** The main navigation. An item is shown only to a user who holds its permission. */
export const navItems = [
  { label: 'Wells', to: '/wells', permission: 'WellStrap.Wells' },
  { label: 'Gauging', to: '/gauging', permission: 'WellStrap.Gauging' },
  { label: 'Production', to: '/production', permission: 'WellStrap.Production' },
  { label: 'Events', to: '/events', permission: 'WellStrap.Wells' },
  { label: 'Reports', to: '/reports', permission: 'WellStrap.Reports' },
  { label: 'Setup', to: '/setup/operators', permission: 'WellStrap.Setup' },
  { label: 'Tenants', to: '/tenants', permission: 'WellStrap.Tenants' },
  { label: 'Users', to: '/users', permission: 'AbpIdentity.Users' },
  { label: 'Roles', to: '/roles', permission: 'AbpIdentity.Roles' },
  // Host side only: the permission to manage tenants is never held inside a tenant.
  { label: 'Email', to: '/email', permission: 'WellStrap.Tenants' },
  // Host side only: what tenants' people have written to support, for those who answer.
  { label: 'Support', to: '/support', permission: 'WellStrap.Support' },
] as const

export type NavItem = (typeof navItems)[number]

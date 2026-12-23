import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { AppLayout } from './AppLayout'

describe('AppLayout', () => {
  it('shows only navigation the user is granted', async () => {
    renderWithProviders(<AppLayout />, { grantedPolicies: { 'AbpIdentity.Users': true } })

    expect(await screen.findByRole('link', { name: 'Users' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Tenants' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Roles' })).not.toBeInTheDocument()
  })

  it('shows every item to a user granted all of them', async () => {
    renderWithProviders(<AppLayout />, {
      grantedPolicies: { 'WellStrap.Tenants': true, 'AbpIdentity.Users': true, 'AbpIdentity.Roles': true },
    })

    expect(await screen.findByRole('link', { name: 'Tenants' })).toHaveAttribute('href', '/tenants')
    expect(screen.getByRole('link', { name: 'Users' })).toHaveAttribute('href', '/users')
    expect(screen.getByRole('link', { name: 'Roles' })).toHaveAttribute('href', '/roles')
  })

  it('offers Email to whoever may manage tenants, and to nobody else', async () => {
    const { unmount } = renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Tenants': true } })
    expect(await screen.findByRole('link', { name: 'Email' })).toHaveAttribute('href', '/email')
    unmount()

    // Inside a tenant nobody holds that permission, whatever else they hold.
    renderWithProviders(<AppLayout />, {
      grantedPolicies: { 'AbpIdentity.Users': true, 'AbpIdentity.Roles': true, 'WellStrap.Setup': true },
      tenant: { name: 'acme', isAvailable: true },
    })
    await screen.findByRole('link', { name: 'Users' })
    expect(screen.queryByRole('link', { name: 'Email' })).not.toBeInTheDocument()
  })

  it('hides Setup without the WellStrap.Setup permission', async () => {
    renderWithProviders(<AppLayout />, { grantedPolicies: { 'AbpIdentity.Users': true } })

    await screen.findByRole('link', { name: 'Users' })
    expect(screen.queryByRole('link', { name: 'Setup' })).not.toBeInTheDocument()
  })

  it('shows Setup with the WellStrap.Setup permission', async () => {
    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Setup': true } })

    expect(await screen.findByRole('link', { name: 'Setup' })).toHaveAttribute('href', '/setup/operators')
  })

  it('shows Production only with the WellStrap.Production permission', async () => {
    const view = renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Gauging': true } })
    await screen.findByRole('link', { name: 'Gauging' })
    expect(screen.queryByRole('link', { name: 'Production' })).not.toBeInTheDocument()
    view.unmount()

    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Production': true } })
    expect(await screen.findByRole('link', { name: 'Production' })).toHaveAttribute('href', '/production')
  })

  it('shows Reports only with the WellStrap.Reports permission, after Production', async () => {
    const view = renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Production': true } })
    await screen.findByRole('link', { name: 'Production' })
    expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument()
    view.unmount()

    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Production': true, 'WellStrap.Reports': true, 'WellStrap.Setup': true } })
    expect(await screen.findByRole('link', { name: 'Reports' })).toHaveAttribute('href', '/reports')
    const names = screen.getAllByRole('link').map((x) => x.textContent)
    expect(names.indexOf('Reports')).toBe(names.indexOf('Production') + 1)
  })

  it('shows the tenant name', async () => {
    renderWithProviders(<AppLayout />, { tenant: { name: 'acme', isAvailable: true } })

    expect(await screen.findByText('acme')).toBeInTheDocument()
  })

  it('shows Host when there is no tenant', async () => {
    renderWithProviders(<AppLayout />)

    expect(await screen.findByText('Host')).toBeInTheDocument()
  })

  it('shows who is signed in and signs them out', async () => {
    const signOut = vi.fn()
    renderWithProviders(<AppLayout />, { auth: { isAuthenticated: true, signOut } })

    expect(await screen.findByText('admin')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(signOut).toHaveBeenCalledOnce()
  })
  it('shows Events to anyone who may see wells, between Production and Reports', async () => {
    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Production': true, 'WellStrap.Reports': true } })
    expect(await screen.findByRole('link', { name: 'Events' })).toHaveAttribute('href', '/events')
    const names = screen.getAllByRole('link').map((x) => x.textContent)
    expect(names.indexOf('Events')).toBe(names.indexOf('Production') + 1)
    expect(names.indexOf('Reports')).toBe(names.indexOf('Events') + 1)
  })

  it('puts Today first for a tenant\'s people who have a card on it, and not on the host side', async () => {
    const first = renderWithProviders(<AppLayout />, {
      tenant: { name: 'Caprock Ridge Energy', isAvailable: true },
      grantedPolicies: { 'WellStrap.Gauging': true, 'WellStrap.Reports': true },
    })
    expect(await screen.findByRole('link', { name: 'Today' })).toHaveAttribute('href', '/')
    expect(within(screen.getByRole('navigation', { name: 'Main' })).getAllByRole('link').map((x) => x.textContent)).toEqual(['Today', 'Gauging', 'Reports'])
    first.unmount()

    // In a tenant, but with nothing Today counts.
    const second = renderWithProviders(<AppLayout />, { tenant: { name: 'Caprock Ridge Energy', isAvailable: true }, grantedPolicies: { 'AbpIdentity.Users': true } })
    expect(await screen.findByRole('link', { name: 'Users' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Today' })).not.toBeInTheDocument()
    second.unmount()

    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Tenants': true, 'WellStrap.Wells': true } })
    expect(await screen.findByRole('link', { name: 'Tenants' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Today' })).not.toBeInTheDocument()
  })

  it('offers My mail beside the name to a tenant\'s people, and not on the host side', async () => {
    const tenant = renderWithProviders(<AppLayout />, { tenant: { name: 'Caprock', isAvailable: true }, grantedPolicies: {} })
    expect(await screen.findByRole('link', { name: 'My mail' })).toHaveAttribute('href', '/my-mail')
    // It is the person's own, not a place in the product: not among the main links.
    expect(within(screen.getByRole('navigation', { name: 'Main' })).queryByRole('link', { name: 'My mail' })).not.toBeInTheDocument()
    tenant.unmount()

    renderWithProviders(<AppLayout />, { grantedPolicies: { 'WellStrap.Tenants': true } })
    await screen.findByRole('link', { name: 'Tenants' })
    expect(screen.queryByRole('link', { name: 'My mail' })).not.toBeInTheDocument()
  })
})

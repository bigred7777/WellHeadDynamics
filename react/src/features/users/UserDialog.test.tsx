import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import type { User } from './api'
import { UserDialog } from './UserDialog'

const existing: User = {
  id: 'id-7',
  userName: 'jdoe',
  email: 'j@d.test',
  name: 'Jane',
  surname: 'Doe',
  phoneNumber: '555-0100',
  isActive: true,
  lockoutEnabled: true,
  concurrencyStamp: 'stamp-7',
}

function rolesAre(assignable: string[], held: string[] = []) {
  server.use(
    http.get('*/api/identity/users/assignable-roles', () =>
      HttpResponse.json({ items: assignable.map((name) => ({ id: name, name })) }),
    ),
    http.get('*/api/identity/users/id-7/roles', () =>
      HttpResponse.json({ items: held.map((name) => ({ id: name, name })) }),
    ),
  )
}

describe('UserDialog', () => {
  it('creates a user with selected roles', async () => {
    rolesAre(['admin', 'pumper'])
    let body: unknown
    server.use(
      http.post('*/api/identity/users', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({ ...existing, id: 'new' })
      }),
    )
    const onOpenChange = vi.fn()
    renderWithProviders(<UserDialog open onOpenChange={onOpenChange} />)

    await userEvent.type(await screen.findByLabelText('User name'), 'jdoe')
    await userEvent.type(screen.getByLabelText('Email'), 'j@d.test')
    await userEvent.type(screen.getByLabelText('Password'), '1q2w3E*')
    await userEvent.click(await screen.findByRole('checkbox', { name: 'pumper' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(onOpenChange).toHaveBeenCalledWith(false))
    expect(body).toMatchObject({
      userName: 'jdoe',
      email: 'j@d.test',
      password: '1q2w3E*',
      roleNames: ['pumper'],
      isActive: true,
    })
  })

  it('requires a password for a new user but not when editing', async () => {
    rolesAre([])
    const { unmount } = renderWithProviders(<UserDialog open onOpenChange={() => {}} />)
    expect(await screen.findByLabelText('Password')).toBeRequired()
    unmount()

    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)
    expect(await screen.findByLabelText('New password')).not.toBeRequired()
  })

  it('fills in the existing user and ticks the roles they hold', async () => {
    rolesAre(['admin', 'pumper'], ['admin'])
    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)

    expect(await screen.findByLabelText('User name')).toHaveValue('jdoe')
    expect(screen.getByLabelText('Email')).toHaveValue('j@d.test')
    expect(screen.getByLabelText('Active')).toBeChecked()
    await waitFor(() => expect(screen.getByRole('checkbox', { name: 'admin' })).toBeChecked())
    expect(screen.getByRole('checkbox', { name: 'pumper' })).not.toBeChecked()
  })

  it('edits without sending a password when the field is left blank, and keeps fields it does not show', async () => {
    rolesAre(['admin'], ['admin'])
    let body: Record<string, unknown> = {}
    server.use(
      http.put('*/api/identity/users/id-7', async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json(existing)
      }),
    )
    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)

    await waitFor(() => expect(screen.getByRole('checkbox', { name: 'admin' })).toBeChecked())
    const email = screen.getByLabelText('Email')
    await userEvent.clear(email)
    await userEvent.type(email, 'jane@d.test')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(body.email).toBe('jane@d.test'))
    expect(body.password).toBeUndefined()
    expect(body).toMatchObject({
      userName: 'jdoe',
      name: 'Jane',
      surname: 'Doe',
      phoneNumber: '555-0100',
      lockoutEnabled: true,
      roleNames: ['admin'],
      concurrencyStamp: 'stamp-7',
    })
  })

  it('lets an account be set never to lock, and says what the tick means', async () => {
    rolesAre([])
    let body: Record<string, unknown> = {}
    server.use(
      http.put('*/api/identity/users/id-7', async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json(existing)
      }),
    )
    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)

    const box = await screen.findByLabelText('Locks after wrong passwords')
    expect(box).toBeChecked()
    expect(screen.getByText('After 5 wrong passwords in a row the account is locked for 5 minutes. Untick only for an account that must never lock.')).toBeInTheDocument()
    await userEvent.click(box)
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(body.lockoutEnabled).toBe(false))
  })

  it('ticks it for a new user', async () => {
    rolesAre([])
    renderWithProviders(<UserDialog open onOpenChange={() => {}} />)

    expect(await screen.findByLabelText('Locks after wrong passwords')).toBeChecked()
  })

  it('deactivates a user by saving isActive false', async () => {
    rolesAre([])
    let body: Record<string, unknown> = {}
    server.use(
      http.put('*/api/identity/users/id-7', async ({ request }) => {
        body = (await request.json()) as Record<string, unknown>
        return HttpResponse.json(existing)
      }),
    )
    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)

    await userEvent.click(await screen.findByLabelText('Active'))
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(body.isActive).toBe(false))
  })

  it("shows the server's validation message on a duplicate user name and stays open", async () => {
    rolesAre([])
    server.use(
      http.post('*/api/identity/users', () =>
        HttpResponse.json(
          { error: { code: 'Volo.Abp.Identity:DuplicateUserName', message: "Username 'jdoe' is already taken." } },
          { status: 403 },
        ),
      ),
    )
    const onOpenChange = vi.fn()
    renderWithProviders(<UserDialog open onOpenChange={onOpenChange} />)

    await userEvent.type(await screen.findByLabelText('User name'), 'jdoe')
    await userEvent.type(screen.getByLabelText('Email'), 'j@d.test')
    await userEvent.type(screen.getByLabelText('Password'), '1q2w3E*')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent("Username 'jdoe' is already taken.")
    expect(onOpenChange).not.toHaveBeenCalledWith(false)
  })

  it('does not save an edit until the roles the user holds have loaded', async () => {
    // If the roles request has not answered, saving would send an empty list and strip every role.
    server.use(
      http.get('*/api/identity/users/assignable-roles', () => HttpResponse.json({ items: [{ id: 'a', name: 'admin' }] })),
      http.get('*/api/identity/users/id-7/roles', () => new Promise(() => {})),
    )
    renderWithProviders(<UserDialog user={existing} open onOpenChange={() => {}} />)

    expect(await screen.findByRole('button', { name: 'Save' })).toBeDisabled()
  })
})

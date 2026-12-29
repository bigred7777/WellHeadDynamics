import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { accessSummary, answerPickers, userAccess } from './accessTestData'
import { UsersPage } from './UsersPage'

const view = { grantedPolicies: { 'AbpIdentity.Users': true } }
const all = {
  grantedPolicies: { 'AbpIdentity.Users': true, 'AbpIdentity.Users.Create': true, 'AbpIdentity.Users.Update': true },
}

function user(n: number, overrides: object = {}) {
  return {
    id: `id-${n}`,
    userName: `user${n}`,
    email: `user${n}@acme.test`,
    name: null,
    surname: null,
    phoneNumber: null,
    isActive: true,
    lockoutEnabled: true,
    concurrencyStamp: `stamp-${n}`,
    ...overrides,
  }
}

/** Answers the list request and records each request's query string. */
function listReturns(items: object[], totalCount = items.length) {
  const requests: URLSearchParams[] = []
  server.use(
    http.get('*/api/identity/users', ({ request }) => {
      requests.push(new URL(request.url).searchParams)
      return HttpResponse.json({ totalCount, items })
    }),
  )
  return requests
}

describe('UsersPage', () => {
  it('says what each user can see, and marks a limited user with nothing assigned', async () => {
    listReturns([user(1), user(2), user(3)])
    server.use(
      http.get('*/api/app/user-access', () =>
        HttpResponse.json({ items: [accessSummary('id-2', { routes: 2, foremen: 1 }), accessSummary('id-3')] }),
      ),
    )
    renderWithProviders(<UsersPage />, all)

    expect(await screen.findByRole('columnheader', { name: 'Access' })).toBeInTheDocument()
    expect(within(await screen.findByRole('row', { name: /user1@/ })).getByText('Everything')).toBeInTheDocument()
    expect(await screen.findByText('Limited: 2 routes, 1 foreman')).toBeInTheDocument()
    expect(screen.getByText('Limited: nothing assigned')).toHaveClass('text-amber-700')
  })

  it('offers Access on every row but your own, and opens the dialog for that user', async () => {
    // The signed-in user in tests is "admin".
    listReturns([user(1, { userName: 'admin' }), user(2)])
    server.use(
      http.get('*/api/app/user-access', () => HttpResponse.json({ items: [] })),
      http.get('*/api/app/user-access/id-2', () => HttpResponse.json(userAccess())),
    )
    answerPickers()
    renderWithProviders(<UsersPage />, all)

    const mine = await screen.findByRole('row', { name: /admin/ })
    expect(within(mine).queryByRole('button', { name: 'Access' })).not.toBeInTheDocument()
    expect(within(mine).getByRole('button', { name: 'Edit' })).toBeInTheDocument()
    await userEvent.click(within(screen.getByRole('row', { name: /user2@/ })).getByRole('button', { name: 'Access' }))
    expect(await screen.findByRole('dialog', { name: 'Access for user2' })).toBeInTheDocument()
  })

  it('has no Access column or action for someone who may not edit users', async () => {
    listReturns([user(1), user(2)])
    let asked = 0
    server.use(http.get('*/api/app/user-access', () => (asked++, HttpResponse.json({ items: [] }))))
    renderWithProviders(<UsersPage />, view)

    await screen.findByRole('row', { name: /user1@/ })
    expect(screen.queryByRole('columnheader', { name: 'Access' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Access' })).not.toBeInTheDocument()
    expect(asked).toBe(0)
  })

  it('lists users with name, email and active state', async () => {
    listReturns([user(1), user(2, { isActive: false })])
    renderWithProviders(<UsersPage />, view)

    const first = await screen.findByRole('row', { name: /user1/ })
    expect(within(first).getByText('user1@acme.test')).toBeInTheDocument()
    expect(within(first).getByText('Active')).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /user2/ })).getByText('Inactive')).toBeInTheDocument()
  })

  it('says so when no user matches', async () => {
    listReturns([])
    renderWithProviders(<UsersPage />, view)

    expect(await screen.findByText('No users found.')).toBeInTheDocument()
  })

  it('shows the error when the list cannot be loaded', async () => {
    server.use(
      http.get('*/api/identity/users', () =>
        HttpResponse.json({ error: { message: 'You are not allowed to do that.' } }, { status: 403 }),
      ),
    )
    renderWithProviders(<UsersPage />, view)

    expect(await screen.findByRole('alert')).toHaveTextContent('You are not allowed to do that.')
  })

  it('searches by sending the filter to the server', async () => {
    const requests = listReturns([user(1)])
    renderWithProviders(<UsersPage />, view)
    await screen.findByRole('row', { name: /user1/ })

    await userEvent.type(screen.getByLabelText('Search users'), 'smith')
    await userEvent.click(screen.getByRole('button', { name: 'Search' }))

    await waitFor(() => expect(requests.at(-1)?.get('filter')).toBe('smith'))
    expect(requests.at(-1)?.get('skipCount')).toBe('0')
  })

  it('pages 20 at a time', async () => {
    const requests = listReturns(
      Array.from({ length: 20 }, (_, i) => user(i + 1)),
      45,
    )
    renderWithProviders(<UsersPage />, view)

    expect(await screen.findByText('Showing 1 to 20 of 45')).toBeInTheDocument()
    expect(requests[0].get('maxResultCount')).toBe('20')
    expect(requests[0].get('skipCount')).toBe('0')
    expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled()

    await userEvent.click(screen.getByRole('button', { name: 'Next' }))

    await waitFor(() => expect(requests.at(-1)?.get('skipCount')).toBe('20'))
    expect(await screen.findByText('Showing 21 to 40 of 45')).toBeInTheDocument()
  })

  it('disables Next on the last page', async () => {
    listReturns([user(1), user(2)], 2)
    renderWithProviders(<UsersPage />, view)

    await screen.findByRole('row', { name: /user1/ })
    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled()
  })

  it('hides New user without the create permission and Edit without the update permission', async () => {
    listReturns([user(1)])
    renderWithProviders(<UsersPage />, view)

    await screen.findByRole('row', { name: /user1/ })
    expect(screen.queryByRole('button', { name: 'New user' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument()
  })

  it('opens the dialog for a new user and for an existing one', async () => {
    listReturns([user(1)])
    server.use(
      http.get('*/api/identity/users/assignable-roles', () => HttpResponse.json({ items: [] })),
      http.get('*/api/identity/users/id-1/roles', () => HttpResponse.json({ items: [] })),
    )
    renderWithProviders(<UsersPage />, all)

    await userEvent.click(await screen.findByRole('button', { name: 'New user' }))
    expect(screen.getByRole('dialog', { name: 'New user' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    expect(await screen.findByRole('dialog', { name: 'Edit user1' })).toBeInTheDocument()
  })

  describe('an account locked by wrong passwords', () => {
    function locks(now: { userId: string; untilText: string }[]) {
      const state = { now, unlocked: [] as string[], refuse: false }
      server.use(
        http.get('*/api/app/user-locks', () => HttpResponse.json(state.now)),
        http.post('*/api/app/user-locks/:id/unlock', ({ params }) => {
          if (state.refuse) {
            return HttpResponse.json({ error: { message: 'You may not unlock accounts.' } }, { status: 403 })
          }

          state.unlocked.push(String(params.id))
          state.now = state.now.filter((x) => x.userId !== params.id)
          return new HttpResponse(null, { status: 204 })
        }),
      )
      return state
    }

    const row = async (name: string) => within((await screen.findByText(name)).closest('tr') as HTMLElement)

    it('says until when beside its state, and offers Unlock on that row only', async () => {
      listReturns([user(1), user(2), user(3, { isActive: false })])
      server.use(http.get('*/api/app/user-access', () => HttpResponse.json({ items: [] })))
      locks([{ userId: 'id-2', untilText: 'Locked until 9:47 AM' }])
      renderWithProviders(<UsersPage />, all)

      const locked = await row('user2')
      expect(await locked.findByText('Locked until 9:47 AM')).toBeInTheDocument()
      expect(locked.getByText('Active')).toBeInTheDocument()
      expect(locked.getByRole('button', { name: 'Unlock' })).toBeInTheDocument()
      for (const name of ['user1', 'user3']) {
        expect((await row(name)).queryByText(/Locked until/)).not.toBeInTheDocument()
        expect((await row(name)).queryByRole('button', { name: 'Unlock' })).not.toBeInTheDocument()
      }
    })

    it('unlocks, and the mark and the button go', async () => {
      listReturns([user(1), user(2)])
      server.use(http.get('*/api/app/user-access', () => HttpResponse.json({ items: [] })))
      const state = locks([{ userId: 'id-2', untilText: 'Locked until 9:47 AM' }])
      renderWithProviders(<UsersPage />, all)

      await userEvent.click(await (await row('user2')).findByRole('button', { name: 'Unlock' }))

      await waitFor(() => expect(state.unlocked).toEqual(['id-2']))
      await waitFor(async () => expect((await row('user2')).queryByText(/Locked until/)).not.toBeInTheDocument())
      expect((await row('user2')).queryByRole('button', { name: 'Unlock' })).not.toBeInTheDocument()
    })

    it('shows why when unlocking is refused, and leaves the mark', async () => {
      listReturns([user(2)])
      server.use(http.get('*/api/app/user-access', () => HttpResponse.json({ items: [] })))
      const state = locks([{ userId: 'id-2', untilText: 'Locked until 9:47 AM' }])
      state.refuse = true
      renderWithProviders(<UsersPage />, all)

      await userEvent.click(await (await row('user2')).findByRole('button', { name: 'Unlock' }))

      expect(await screen.findByText('You may not unlock accounts.')).toBeInTheDocument()
      expect((await row('user2')).getByText('Locked until 9:47 AM')).toBeInTheDocument()
    })

    it('shows the mark without the button to someone who may not edit users', async () => {
      listReturns([user(2)])
      locks([{ userId: 'id-2', untilText: 'Locked until 9:47 AM' }])
      renderWithProviders(<UsersPage />, view)

      expect(await (await row('user2')).findByText('Locked until 9:47 AM')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Unlock' })).not.toBeInTheDocument()
    })

    it('still lists the users when the locks cannot be read', async () => {
      listReturns([user(1), user(2)])
      server.use(http.get('*/api/app/user-locks', () => HttpResponse.json({ error: { message: 'boom' } }, { status: 500 })))
      renderWithProviders(<UsersPage />, view)

      expect(await screen.findByText('user1')).toBeInTheDocument()
      expect(screen.getByText('user2')).toBeInTheDocument()
      expect(screen.queryByText('boom')).not.toBeInTheDocument()
      expect(screen.queryByText(/Locked until/)).not.toBeInTheDocument()
    })
  })
})

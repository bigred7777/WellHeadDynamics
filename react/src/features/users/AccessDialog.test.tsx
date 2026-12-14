import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { AccessDialog } from './AccessDialog'
import { answerPickers, userAccess } from './accessTestData'
import type { UserAccess } from './accessApi'

const who = { id: 'id-2', userName: 'pumper.north' }

function setUp(saved: UserAccess = userAccess()) {
  answerPickers()
  const previews: UserAccess[] = []
  const puts: UserAccess[] = []
  server.use(
    http.get('*/api/app/user-access/id-2', () => HttpResponse.json(saved)),
    http.post('*/api/app/user-access/preview', async ({ request }) => {
      const body = (await request.json()) as UserAccess
      previews.push(body)
      const routes = body.routeIds.length
      return HttpResponse.json(body.isLimited ? { wells: routes * 24, batteries: routes } : { wells: 300, batteries: 12 })
    }),
    http.put('*/api/app/user-access/id-2', async ({ request }) => {
      const body = (await request.json()) as UserAccess
      puts.push(body)
      return HttpResponse.json(body)
    }),
  )
  let closed = 0
  renderWithProviders(<AccessDialog user={who} onClose={() => closed++} />, { grantedPolicies: { 'AbpIdentity.Users.Update': true } })
  return { previews, puts, closed: () => closed }
}

describe('AccessDialog', () => {
  it('opens on Everything for a user who is not limited, with no pickers', async () => {
    setUp()
    const dialog = await screen.findByRole('dialog', { name: 'Access for pumper.north' })
    expect(await within(dialog).findByRole('radio', { name: /Everything in this tenant/ })).toBeChecked()
    expect(within(dialog).getByRole('radio', { name: /Only what is assigned/ })).not.toBeChecked()
    expect(within(dialog).queryByRole('combobox')).not.toBeInTheDocument()
    expect(within(dialog).queryByText(/This reaches/)).not.toBeInTheDocument()
  })

  it('opens on what was saved for a limited user and says what it reaches', async () => {
    const { previews } = setUp(userAccess({ isLimited: true, routeIds: ['route-1', 'route-2'] }))
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByRole('radio', { name: /Only what is assigned/ })).toBeChecked()
    expect(within(dialog).getAllByRole('combobox').map((x) => x.getAttribute('aria-label'))).toEqual([
      'Routes', 'Foremen', 'Superintendents', 'Batteries', 'Leases', 'Operators', 'Area offices', 'Engineers', 'Well groups', 'Statuses',
      'Single wells',
    ])
    const chosen = await within(dialog).findByRole('list', { name: 'Routes chosen' })
    await waitFor(() => expect(within(chosen).getAllByRole('listitem').map((x) => x.textContent)).toEqual(['North Loop', 'South Loop']))
    expect(await within(dialog).findByText('This reaches 48 wells and 2 batteries.')).toBeInTheDocument()
    expect(previews.at(-1)?.routeIds).toEqual(['route-1', 'route-2'])
  })

  it('follows the selection with the preview and saves what was chosen', async () => {
    const { puts, closed } = setUp(userAccess({ isLimited: true, routeIds: ['route-1'] }))
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByText('This reaches 24 wells and 1 battery.')).toBeInTheDocument()

    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Routes' }))
    await userEvent.click(screen.getByRole('option', { name: 'River Road' }))
    expect(await within(dialog).findByText('This reaches 48 wells and 2 batteries.')).toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Foremen' }))
    await userEvent.click(screen.getByRole('option', { name: 'Hank Oyelaran' }))

    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(closed()).toBe(1))
    expect(puts).toHaveLength(1)
    expect(puts[0]).toMatchObject({ isLimited: true, routeIds: ['route-1', 'route-3'], foremanIds: ['foreman-2'], batteryIds: [] })
  })

  it('switching to Everything hides the pickers but keeps what was assigned in the save', async () => {
    const { puts } = setUp(userAccess({ isLimited: true, routeIds: ['route-1'] }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(await within(dialog).findByRole('radio', { name: /Everything in this tenant/ }))
    expect(within(dialog).queryByRole('combobox')).not.toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0]).toMatchObject({ isLimited: false, routeIds: ['route-1'] })
  })

  it('asks before saving a limited user with nothing assigned', async () => {
    const { puts, closed } = setUp()
    const dialog = await screen.findByRole('dialog', { name: 'Access for pumper.north' })
    await userEvent.click(await within(dialog).findByRole('radio', { name: /Only what is assigned/ }))
    expect(await within(dialog).findByText('This reaches no wells and no batteries.')).toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    const ask = await screen.findByRole('dialog', { name: 'This user will see no wells' })
    expect(puts).toHaveLength(0)
    await userEvent.click(within(ask).getByRole('button', { name: 'Go back' }))
    expect(screen.queryByRole('dialog', { name: 'This user will see no wells' })).not.toBeInTheDocument()
    expect(puts).toHaveLength(0)

    await userEvent.click(screen.getByRole('button', { name: 'Save' }))
    await userEvent.click(within(await screen.findByRole('dialog', { name: 'This user will see no wells' })).getByRole('button', { name: 'Save anyway' }))
    await waitFor(() => expect(closed()).toBe(1))
    expect(puts[0]).toMatchObject({ isLimited: true, routeIds: [] })
  })

  it('shows a refusal from the server and stays open', async () => {
    const { closed } = setUp(userAccess({ isLimited: true, routeIds: ['route-1'] }))
    server.use(
      http.put('*/api/app/user-access/id-2', () =>
        HttpResponse.json({ error: { code: 'WellStrap:Access:UnknownAssignment', message: 'One of the assignments no longer exists. Reload and try again.' } }, { status: 403 }),
      ),
    )
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Save' }))
    expect(await within(dialog).findByText('One of the assignments no longer exists. Reload and try again.')).toBeInTheDocument()
    expect(closed()).toBe(0)
  })

  it('offers the further ways under their own heading and saves what is chosen', async () => {
    const { puts } = setUp(userAccess({ isLimited: true, statusIds: ['st-tbp'] }))
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByRole('heading', { name: 'More ways' })).toBeInTheDocument()
    const chosen = await within(dialog).findByRole('list', { name: 'Statuses chosen' })
    await waitFor(() => expect(within(chosen).getAllByRole('listitem').map((x) => x.textContent)).toEqual(['To be plugged']))
    expect(within(dialog).getByText('Wells come and go as their status changes.')).toBeInTheDocument()

    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Engineers' }))
    await userEvent.click(screen.getByRole('option', { name: 'E. Okafor' }))
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Area offices' }))
    await userEvent.click(screen.getByRole('option', { name: 'Hobbs' }))
    await userEvent.click(within(dialog).getByRole('combobox', { name: 'Well groups' }))
    await userEvent.click(screen.getByRole('option', { name: 'Waterflood pilot' }))

    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0]).toMatchObject({
      isLimited: true, statusIds: ['st-tbp'], engineerIds: ['eng-1'], areaOfficeIds: ['office-2'], wellGroupIds: ['group-1'], wellIds: [],
    })
  })

  it('names wells one by one through a search, and saves their ids', async () => {
    const searches: string[] = []
    const { puts, previews } = setUp(
      userAccess({ isLimited: true, wellIds: ['well-1', 'well-9'], wells: [{ id: 'well-1', name: '1', leaseName: 'Juniper Flat' }, { id: 'well-9', name: null, leaseName: null }] }),
    )
    server.use(
      http.get('*/api/app/user-access/wells', ({ request }) => {
        searches.push(new URL(request.url).searchParams.get('filter') ?? '')
        return HttpResponse.json({
          items: [
            { id: 'well-1', name: '1', leaseName: 'Juniper Flat' },
            { id: 'well-3', name: '3', leaseName: 'Juniper Flat' },
          ],
        })
      }),
    )
    const dialog = await screen.findByRole('dialog')
    const picked = await within(dialog).findByRole('list', { name: 'Single wells chosen' })
    // A well the administrator cannot see themselves is there without a name, and can still be removed.
    expect(within(picked).getAllByRole('listitem').map((x) => x.textContent)).toEqual([
      'Juniper Flat # 1Remove', 'A well outside your own accessRemove',
    ])

    const box = within(dialog).getByRole('combobox', { name: 'Single wells' })
    await userEvent.type(box, 'j')
    expect(searches).toEqual([])
    await userEvent.type(box, 'un')
    const added = await screen.findByRole('option', { name: 'Juniper Flat # 1 · already added' })
    expect(added).toHaveAttribute('aria-disabled', 'true')
    expect(searches.at(-1)).toBe('jun')
    await userEvent.click(screen.getByRole('option', { name: 'Juniper Flat # 3' }))
    expect(within(picked).getAllByRole('listitem')).toHaveLength(3)
    expect(box).toHaveValue('')
    await waitFor(() => expect(previews.at(-1)?.wellIds).toEqual(['well-1', 'well-9', 'well-3']))

    await userEvent.click(within(within(picked).getByText('A well outside your own access').closest('li')!).getByRole('button', { name: 'Remove' }))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0]).toMatchObject({ wellIds: ['well-1', 'well-3'] })
  })
})

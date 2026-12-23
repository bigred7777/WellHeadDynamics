import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ListsPage } from './ListsPage'
import { dispositionCodes } from './dispositionCodes.testData'
import { answerLists, itemsByKind, setupGranted } from './testData'

describe('ListsPage', () => {
  it('switches between the twenty-two lists', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)

    expect(await screen.findByRole('row', { name: /Shut-in/ })).toBeInTheDocument()
    const choice = screen.getByLabelText('List')
    expect(within(choice).getAllByRole('option').map((x) => x.textContent)).toEqual([
      'Statuses', 'Classes', 'Lift types', 'Fields', 'Area offices', 'Superintendents', 'Foremen', 'Engineers', 'Routes', 'Well groups',
      'Formations', 'String types', 'Component types', 'Plug types', 'Cement top methods',
      'Meter types', 'Purchasers and transporters', 'Run ticket dispositions', 'Event reasons', 'Event statuses',
      'What failed', 'Failure causes',
    ])

    await userEvent.selectOptions(choice, 'Foremen')
    expect(await screen.findByRole('row', { name: /Dana Ortiz/ })).toBeInTheDocument()
    expect(screen.queryByRole('row', { name: /Shut-in/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New foreman' })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Lift types')
    expect(await screen.findByRole('row', { name: /Rod pump/ })).toBeInTheDocument()
  })

  it('offers meter types, purchasers and transporters, and run ticket dispositions', async () => {
    answerLists()
    const posted: unknown[] = []
    server.use(
      http.post('*/api/app/lists/item', async ({ request }) => {
        posted.push(await request.json())
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)
    await screen.findByRole('row', { name: /Shut-in/ })
    const choice = screen.getByLabelText('List')

    await userEvent.selectOptions(choice, 'Meter types')
    expect(await screen.findByRole('row', { name: /Orifice/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New meter type' })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Purchasers and transporters')
    expect(await screen.findByRole('row', { name: /Plains Transport/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New purchaser or transporter' })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Run ticket dispositions')
    expect(await screen.findByRole('row', { name: /Sale/ })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'New disposition' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Skim')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(posted).toEqual([{ name: 'Skim', isActive: true, sortOrder: 0, kind: 11, oilDispositionCodeId: null }]))
  })

  it('shows the flag columns only for statuses and classes', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)

    await screen.findByRole('row', { name: /Shut-in/ })
    expect(screen.getByRole('columnheader', { name: 'In allocation' })).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Producing' })).toBeInTheDocument()

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Classes')
    await screen.findByRole('row', { name: /Water injection/ })
    expect(screen.getByRole('columnheader', { name: 'Injection' })).toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'In allocation' })).not.toBeInTheDocument()

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Routes')
    await screen.findByRole('row', { name: /Route A/ })
    expect(screen.queryByRole('columnheader', { name: 'Producing' })).not.toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'Code' })).not.toBeInTheDocument()
  })

  it('hides inactive entries until "Show inactive" is ticked', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)

    await screen.findByRole('row', { name: /Shut-in/ })
    expect(screen.queryByRole('row', { name: /Retired status/ })).not.toBeInTheDocument()

    await userEvent.click(screen.getByLabelText('Show inactive'))
    expect(within(screen.getByRole('row', { name: /Retired status/ })).getByText('Inactive')).toBeInTheDocument()
  })

  it('saves a new route to the route list and a status with its flags', async () => {
    answerLists()
    const posts: { path: string; body: unknown }[] = []
    server.use(
      http.post('*/api/app/lists/:what', async ({ request, params }) => {
        posts.push({ path: String(params.what), body: await request.json() })
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)

    await userEvent.click(await screen.findByRole('button', { name: 'New status' }))
    let dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Code'), 'DRL')
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Drilling')
    await userEvent.click(within(dialog).getByLabelText('Producing'))
    // A new status is open to people who may only change status, until the tick is taken off.
    const open = within(dialog).getByLabelText('May be set by someone who can only change status')
    expect(open).toBeChecked()
    await userEvent.click(open)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('row', { name: /Shut-in/ })

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Routes')
    await userEvent.click(await screen.findByRole('button', { name: 'New route' }))
    dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText('Code')).not.toBeInTheDocument()
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Route C')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('row', { name: /Route A/ })

    expect(posts).toEqual([
      {
        path: 'status',
        body: { name: 'Drilling', isActive: true, sortOrder: 0, code: 'DRL', isProducing: true, includeInAllocation: false, injectionReportingRequired: false, statusOnlyMaySet: false },
      },
      { path: 'item', body: { name: 'Route C', isActive: true, sortOrder: 0, kind: 6 } },
    ])
  })

  it('shows which statuses a status-only user may set, and opens the dialog on what is stored', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)

    const active = await screen.findByRole('row', { name: /^A Active/ })
    const shutIn = screen.getByRole('row', { name: /^SI Shut-in/ })
    const column = screen.getAllByRole('columnheader').findIndex((x) => x.textContent === 'Status-only users may set')
    expect(column).toBeGreaterThan(-1)
    expect(within(active).getAllByRole('cell')[column]).toHaveTextContent('Yes')
    // As in the other yes-or-no columns of this list, a no is left blank.
    expect(within(shutIn).getAllByRole('cell')[column]).not.toHaveTextContent('Yes')

    await userEvent.click(within(shutIn).getByRole('button', { name: /Edit/ }))
    expect(within(await screen.findByRole('dialog')).getByLabelText('May be set by someone who can only change status')).not.toBeChecked()

    // Other lists have no such column.
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await userEvent.selectOptions(screen.getByLabelText('List'), 'Routes')
    await screen.findByRole('row', { name: /Route A/ })
    expect(screen.queryByRole('columnheader', { name: 'Status-only users may set' })).not.toBeInTheDocument()
  })

  it('offers the five new lists', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)
    const choice = await screen.findByLabelText('List')

    await userEvent.selectOptions(choice, 'Formations')
    expect(await screen.findByRole('row', { name: /San Andres/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New formation' })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'String types')
    expect(await screen.findByRole('row', { name: /Production liner/ })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Component types')
    expect(await screen.findByRole('row', { name: /Float shoe/ })).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Plug types')
    expect(await screen.findByRole('row', { name: /Cast iron bridge plug/ })).toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'Kind' })).not.toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Cement top methods')
    expect(await screen.findByRole('row', { name: /Cement bond log/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New cement top method' })).toBeInTheDocument()
  })

  it('shows kind for string types and kind and main pipe for component types', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)
    const choice = await screen.findByLabelText('List')

    await userEvent.selectOptions(choice, 'String types')
    const liner = await screen.findByRole('row', { name: /Production liner/ })
    expect(within(liner).getByText('LINER')).toBeInTheDocument()
    expect(within(liner).getByText('Liner')).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Kind' })).toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'Main pipe' })).not.toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Component types')
    const pipe = await screen.findByRole('row', { name: /^Casing/ })
    expect(within(pipe).getAllByText('Casing')).toHaveLength(2)
    expect(within(pipe).getByText('Yes')).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /Packer/ })).queryByText('Yes')).not.toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Main pipe' })).toBeInTheDocument()
    expect(screen.queryByRole('columnheader', { name: 'Code' })).not.toBeInTheDocument()
  })

  it('filters component types by kind', async () => {
    answerLists()
    renderWithProviders(<ListsPage />, setupGranted)

    expect(screen.queryByLabelText('Kind')).not.toBeInTheDocument()
    await userEvent.selectOptions(await screen.findByLabelText('List'), 'Component types')
    await screen.findByRole('row', { name: /Float shoe/ })
    expect(screen.getAllByRole('row')).toHaveLength(7)

    const kind = screen.getByLabelText('Kind')
    expect(within(kind).getAllByRole('option').map((x) => x.textContent)).toEqual(['All kinds', 'Casing', 'Tubing', 'Rods'])
    await userEvent.selectOptions(kind, 'Rods')
    expect(screen.getAllByRole('row')).toHaveLength(3)
    expect(screen.getByRole('row', { name: /Insert pump/ })).toBeInTheDocument()
    expect(screen.queryByRole('row', { name: /Float shoe/ })).not.toBeInTheDocument()
  })

  it('saves a component type with its kind and main-pipe flag', async () => {
    answerLists()
    const posts: { path: string; body: unknown }[] = []
    server.use(
      http.post('*/api/app/lists/:what', async ({ request, params }) => {
        posts.push({ path: String(params.what), body: await request.json() })
        return HttpResponse.json({})
      }),
      http.put('*/api/app/lists/:id/:what', async ({ request, params }) => {
        posts.push({ path: `${String(params.id)}/${String(params.what)}`, body: await request.json() })
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)

    await userEvent.selectOptions(await screen.findByLabelText('List'), 'Component types')
    await userEvent.click(await screen.findByRole('button', { name: 'New component type' }))
    let dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText('Code')).not.toBeInTheDocument()
    expect(within(within(dialog).getByLabelText('Kind')).getAllByRole('option').map((x) => x.textContent)).toEqual([
      'Casing', 'Tubing', 'Rods',
    ])
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Fiberglass rods')
    await userEvent.selectOptions(within(dialog).getByLabelText('Kind'), 'Rods')
    await userEvent.click(within(dialog).getByLabelText('Main pipe or rod'))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('row', { name: /Float shoe/ })

    await userEvent.selectOptions(screen.getByLabelText('List'), 'String types')
    await userEvent.click(await screen.findByRole('button', { name: 'Edit Production liner' }))
    dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Kind')).toHaveValue('2')
    await userEvent.selectOptions(within(dialog).getByLabelText('Kind'), 'Casing')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('row', { name: /Surface casing/ })

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Plug types')
    await userEvent.click(await screen.findByRole('button', { name: 'New plug type' }))
    dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText('Kind')).not.toBeInTheDocument()
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Sand plug')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('row', { name: /Cement plug/ })

    expect(posts).toEqual([
      { path: 'component-type', body: { name: 'Fiberglass rods', isActive: true, sortOrder: 0, kind: 4, isMainPipe: true, symbol: 0 } },
      { path: 'sty-liner/string-type', body: { name: 'Production liner', isActive: true, sortOrder: 50, code: 'LINER', kind: 1 } },
      { path: 'plug-type', body: { name: 'Sand plug', isActive: true, sortOrder: 0, symbol: 0 } },
    ])
  })

  it('shows and saves "Drawn as" for component types and plug types', async () => {
    answerLists()
    const sent: { path: string; body: unknown }[] = []
    server.use(
      http.post('*/api/app/lists/:what', async ({ request, params }) => {
        sent.push({ path: String(params.what), body: await request.json() })
        return HttpResponse.json({})
      }),
      http.put('*/api/app/lists/:id/:what', async ({ request, params }) => {
        sent.push({ path: `${String(params.id)}/${String(params.what)}`, body: await request.json() })
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)
    const choice = await screen.findByLabelText('List')

    await userEvent.selectOptions(choice, 'String types')
    await screen.findByRole('row', { name: /Production liner/ })
    expect(screen.queryByRole('columnheader', { name: 'Drawn as' })).not.toBeInTheDocument()

    await userEvent.selectOptions(choice, 'Component types')
    const packer = await screen.findByRole('row', { name: /^Packer/ })
    expect(screen.getByRole('columnheader', { name: 'Drawn as' })).toBeInTheDocument()
    expect(within(packer).getAllByRole('cell')[3]).toHaveTextContent('Packer')
    expect(within(screen.getByRole('row', { name: /Float shoe/ })).getAllByRole('cell')[3]).toHaveTextContent('Shoe')

    await userEvent.click(screen.getByRole('button', { name: 'Edit Packer' }))
    let dialog = await screen.findByRole('dialog')
    const drawnAs = within(dialog).getByLabelText('Drawn as')
    expect(drawnAs).toHaveValue('5')
    expect(within(drawnAs).getAllByRole('option')).toHaveLength(15)
    await userEvent.selectOptions(drawnAs, 'Anchor')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Plug types')
    const bridge = await screen.findByRole('row', { name: /Cast iron bridge plug/ })
    expect(within(bridge).getAllByRole('cell')[1]).toHaveTextContent('Bridge plug')
    await userEvent.click(screen.getByRole('button', { name: 'New plug type' }))
    dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Drawn as')).toHaveValue('0')
    expect(within(within(dialog).getByLabelText('Drawn as')).getAllByRole('option').map((x) => x.textContent)).toEqual([
      'Plain box', 'Cement plug', 'Bridge plug', 'Cement retainer', 'Packer', 'Fish or junk', 'Fill or sand',
    ])
    await userEvent.type(within(dialog).getByLabelText('Name'), 'Lost tools')
    await userEvent.selectOptions(within(dialog).getByLabelText('Drawn as'), 'Fish or junk')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(2))

    expect(sent).toEqual([
      { path: 'ct-packer/component-type', body: { name: 'Packer', isActive: true, sortOrder: 40, kind: 3, isMainPipe: false, symbol: 6 } },
      { path: 'plug-type', body: { name: 'Lost tools', isActive: true, sortOrder: 0, symbol: 5 } },
    ])

    await userEvent.selectOptions(screen.getByLabelText('List'), 'Cement top methods')
    await userEvent.click(await screen.findByRole('button', { name: 'New cement top method' }))
    expect(within(await screen.findByRole('dialog')).queryByLabelText('Drawn as')).not.toBeInTheDocument()
  })

  /** Meter types and ticket dispositions with codes on some, and the codes themselves. */
  function answerCodedLists() {
    answerLists()
    server.use(
      http.get('*/api/app/disposition-codes', () => HttpResponse.json({ items: dispositionCodes })),
      http.get('*/api/app/lists/items', ({ request }) => {
        const kind = Number(new URL(request.url).searchParams.get('kind'))
        const coded: Record<string, object> = {
          'item-9-1': { oilDispositionCodeId: 'oil-0', gasDispositionCodeId: 'gas-2' },
          'item-9-2': { oilDispositionCodeId: null, gasDispositionCodeId: null },
          'item-11-1': { oilDispositionCodeId: 'oil-8', gasDispositionCodeId: null },
          'item-11-2': { oilDispositionCodeId: null, gasDispositionCodeId: null },
        }
        return HttpResponse.json({ items: (itemsByKind[kind] ?? []).map((x) => ({ ...x, ...coded[(x as { id: string }).id] })) })
      }),
    )
  }

  it('shows a meter type with its oil and gas codes and saves them', async () => {
    answerCodedLists()
    const put: unknown[] = []
    server.use(
      http.put('*/api/app/lists/item-9-2/item', async ({ request }) => {
        put.push(await request.json())
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)
    await userEvent.selectOptions(await screen.findByLabelText('List'), 'Meter types')

    const orifice = await screen.findByRole('row', { name: /Orifice/ })
    expect(screen.getAllByRole('columnheader').map((x) => x.textContent)).toEqual(['Name', 'Oil code', 'Gas code', 'State', 'Actions'])
    await within(orifice).findByText('0 Pipeline')
    expect(within(orifice).getAllByRole('cell').slice(0, 3).map((x) => x.textContent)).toEqual(['Orifice', '0 Pipeline', '2 Transmission line'])
    expect(within(screen.getByRole('row', { name: /Turbine/ })).getAllByRole('cell').slice(1, 3).map((x) => x.textContent)).toEqual(['none', 'none'])

    await userEvent.click(screen.getByRole('button', { name: 'Edit Turbine' }))
    const dialog = await screen.findByRole('dialog')
    const oil = within(dialog).getByLabelText('Oil disposition code')
    // Only active codes of the product are offered.
    expect(within(oil).getAllByRole('option').map((x) => x.textContent)).toEqual(['None', '0 Pipeline', '1 Truck'])
    expect(within(within(dialog).getByLabelText('Gas disposition code')).getAllByRole('option').map((x) => x.textContent)).toEqual(['None', '2 Transmission line', '3 Processing plant'])
    await userEvent.selectOptions(oil, '1 Truck')
    await userEvent.selectOptions(within(dialog).getByLabelText('Gas disposition code'), '3 Processing plant')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(put).toEqual([{ name: 'Turbine', isActive: true, sortOrder: 20, kind: 9, oilDispositionCodeId: 'oil-1', gasDispositionCodeId: 'gas-3' }]),
    )
  })

  it('shows a run ticket disposition with its one code, keeping an inactive code it already has', async () => {
    answerCodedLists()
    const put: unknown[] = []
    server.use(
      http.put('*/api/app/lists/item-11-1/item', async ({ request }) => {
        put.push(await request.json())
        return HttpResponse.json({})
      }),
    )
    renderWithProviders(<ListsPage />, setupGranted)
    await userEvent.selectOptions(await screen.findByLabelText('List'), 'Run ticket dispositions')

    const sale = await screen.findByRole('row', { name: /Sale/ })
    expect(screen.getAllByRole('columnheader').map((x) => x.textContent)).toEqual(['Name', 'Code', 'State', 'Actions'])
    await within(sale).findByText('8 Skim')
    expect(within(screen.getByRole('row', { name: /Disposal/ })).getAllByRole('cell')[1]).toHaveTextContent('none')

    await userEvent.click(screen.getByRole('button', { name: 'Edit Sale' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText('Gas disposition code')).not.toBeInTheDocument()
    const code = within(dialog).getByLabelText('Disposition code')
    expect(within(code).getAllByRole('option').map((x) => x.textContent)).toEqual(['None', '0 Pipeline', '1 Truck', '8 Skim (inactive)'])
    expect(code).toHaveValue('oil-8')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(put).toEqual([{ name: 'Sale', isActive: true, sortOrder: 10, kind: 11, oilDispositionCodeId: 'oil-8' }]))
  })

  it('keeps disposition codes off every other list', async () => {
    answerCodedLists()
    renderWithProviders(<ListsPage />, setupGranted)
    await userEvent.selectOptions(await screen.findByLabelText('List'), 'Foremen')
    await screen.findByRole('row', { name: /Dana Ortiz/ })
    expect(screen.getAllByRole('columnheader').map((x) => x.textContent)).toEqual(['Name', 'State', 'Actions'])
    await userEvent.click(screen.getByRole('button', { name: 'Edit Dana Ortiz' }))
    expect(within(await screen.findByRole('dialog')).queryByLabelText(/isposition code/)).not.toBeInTheDocument()
  })
})

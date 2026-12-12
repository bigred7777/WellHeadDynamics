import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { terms } from '@/lib/terms'
import { answerWellDetail, wellDetailWith } from './detail/testData'
import { wellPath } from './surveys/testData'
import { answerFormData, canAll, canEdit, completion, entry, fieldEntry, overview, statusOnly, viewOnly, wellbore } from './testData'
import { WellOverviewPage } from './WellOverviewPage'

function wellReturns(well: object) {
  server.use(http.get('*/api/app/wells/well-1', () => HttpResponse.json(well)))
}

const at = { route: '/wells/well-1' }
const fieldEntryToo = { grantedPolicies: { ...canEdit.grantedPolicies, 'WellStrap.Wells.FieldEntry': true } }

describe('WellOverviewPage', () => {
  // The page also reads the well's downhole records, for what the surveys say; by default there are no surveys.
  beforeEach(() => answerWellDetail(wellDetailWith(() => undefined)))

  it('sets what the survey says beside the depths that were entered', async () => {
    wellReturns(overview())
    answerWellDetail(
      wellDetailWith((x) => {
        // The same wellbore as the overview's.
        x.wellbores[0].id = 'bore-1'
        x.wellbores[0].path = wellPath()
        x.wellbores[0].totalDepthTvd = 7972.96
        x.wellbores[0].totalDepthTvdIsProjected = true
      }),
    )
    renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })

    expect(await screen.findByText('7,973 ft TVD')).toBeInTheDocument()
    expect(screen.getByText('projected')).toBeInTheDocument()
    expect(screen.getByText('survey: kicks off about 7,500 ft')).toBeInTheDocument()
    expect(screen.getByText('survey: lands about 8,300 ft')).toBeInTheDocument()
  })

  it('adds nothing about surveys to a wellbore without a path', async () => {
    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })
    await screen.findByText('Total depth')
    expect(screen.queryByText(/TVD|survey:/)).not.toBeInTheDocument()
  })

  it('shows each wellbore with its completions, and history newest first', async () => {
    wellReturns(
      overview({
        wellbores: [
          wellbore(1, [completion(1, [entry('as-2', '2025-06-01'), entry('as-1', '2024-01-01')], { name: 'Vertical' })], { name: 'Original hole' }),
          wellbore(2, [completion(1, [entry('as-3', '2021-09-01')], { id: 'comp-2', name: 'Lateral' })], { name: 'Sidetrack 1', isHorizontal: true }),
        ],
      }),
    )
    renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })

    expect(await screen.findByRole('region', { name: 'Wellbore 1 · Original hole' })).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Wellbore 2 · Sidetrack 1' })).getByText('Horizontal')).toBeInTheDocument()

    const first = screen.getByRole('region', { name: 'Completion 1 · Vertical · wellbore 1' })
    // The first table in the card is the status and assignment history; the interests have their own below it.
    const dates = within(within(first).getAllByRole('table')[0]).getAllByRole('row').slice(1).map((x) => within(x).getAllByRole('cell')[0].textContent)
    expect(dates).toEqual(['Jun 1, 2025', 'Jan 1, 2024'])
    expect(screen.getByRole('region', { name: 'Completion 1 · Lateral · wellbore 2' })).toBeInTheDocument()
  })

  it('uses the word from terms.completion in headings and buttons', async () => {
    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })

    expect(await screen.findByRole('heading', { level: 2, name: terms.completions })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: `${terms.completion} 1` })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: `Add a ${terms.completion.toLowerCase()}` })).toBeInTheDocument()
  })

  it('shows an inactive foreman on the record, marked "(inactive)"', async () => {
    wellReturns(
      overview({
        wellbores: [
          wellbore(1, [completion(1, [entry('as-1', '2024-01-01', { foreman: { id: 'item-4-3', name: 'Gone Foreman', isActive: false } })])]),
        ],
      }),
    )
    renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })

    expect((await screen.findAllByText('Gone Foreman (inactive)')).length).toBeGreaterThan(0)
  })

  it('hides the edit and delete actions without their permissions', async () => {
    wellReturns(overview())
    const view = renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })
    await screen.findByRole('region', { name: 'Identification' })
    for (const name of ['Edit identification', 'Record a change', 'Add a wellbore', 'Delete well', 'Edit']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
    expect(screen.queryByRole('button', { name: /Correct the entry/ })).not.toBeInTheDocument()
    view.unmount()

    wellReturns(overview())
    const edit = renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })
    expect(await screen.findByRole('button', { name: 'Record a change' })).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: /Correct the entry/ })).toHaveLength(2)
    expect(screen.queryByRole('button', { name: 'Delete well' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Delete the entry/ })).not.toBeInTheDocument()
    edit.unmount()

    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...canAll, ...at })
    expect(await screen.findByRole('button', { name: 'Delete well' })).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: /Delete the entry/ })).toHaveLength(2)
  })

  it('shows each completion\'s interests in their own section, and edits them only with Edit wells', async () => {
    wellReturns(overview())
    const view = renderWithProviders(<WellOverviewPage />, { ...viewOnly, ...at })
    const section = await screen.findByRole('region', { name: 'Interests' })
    expect(within(section).getByText('Working interest').nextSibling).toHaveTextContent('87.5%')
    expect(within(section).queryByRole('button')).not.toBeInTheDocument()
    view.unmount()

    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })
    expect(within(await screen.findByRole('region', { name: 'Interests' })).getByRole('button', { name: 'Record a change of interest' })).toBeInTheDocument()
  })

  it('gives someone who may only change status one button, Change status', async () => {
    wellReturns(overview())
    const view = renderWithProviders(<WellOverviewPage />, { ...statusOnly, ...at })
    expect(await screen.findByRole('button', { name: 'Change status' })).toBeInTheDocument()
    for (const name of ['Edit identification', 'Record a change', 'Add a wellbore', 'Delete well', 'Edit']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
    expect(screen.queryByRole('button', { name: /Correct the entry/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Delete the entry/ })).not.toBeInTheDocument()
    view.unmount()

    // Someone who may edit wells has the full dialog and no second button, even holding both permissions.
    wellReturns(overview())
    const both = { grantedPolicies: { ...canEdit.grantedPolicies, 'WellStrap.Wells.Status': true } }
    const edit = renderWithProviders(<WellOverviewPage />, { ...both, ...at })
    expect(await screen.findByRole('button', { name: 'Record a change' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Change status' })).not.toBeInTheDocument()
    edit.unmount()

    // Field entry alone gives neither.
    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...fieldEntry, ...at })
    await screen.findByRole('region', { name: 'Identification' })
    expect(screen.queryByRole('button', { name: 'Change status' })).not.toBeInTheDocument()
  })

  it('opens the Change status dialog for the completion', async () => {
    wellReturns(overview())
    server.use(http.get('*/api/app/lists/statuses', () => HttpResponse.json({ items: [] })))
    renderWithProviders(<WellOverviewPage />, { ...statusOnly, ...at })
    await userEvent.click(await screen.findByRole('button', { name: 'Change status' }))
    expect(await screen.findByRole('dialog', { name: /^Change status · / })).toBeInTheDocument()
  })

  it('gives someone who enters field readings a Location button on the wellbore and nothing else to change', async () => {
    wellReturns(overview())
    const view = renderWithProviders(<WellOverviewPage />, { ...fieldEntry, ...at })
    await screen.findByRole('region', { name: 'Identification' })
    for (const name of ['Edit identification', 'Record a change', 'Add a wellbore', 'Delete well', 'Edit']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
    }
    expect(screen.queryByRole('button', { name: /Correct the entry/ })).not.toBeInTheDocument()

    await userEvent.click(screen.getAllByRole('button', { name: 'Location' })[0])
    const dialog = await screen.findByRole('dialog', { name: /^Location · Wellbore/ })
    expect(within(dialog).getAllByRole('textbox')).toHaveLength(2)
    view.unmount()

    // Someone who may edit wells has the whole wellbore dialog, which carries the same two fields.
    wellReturns(overview())
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...fieldEntryToo, ...at })
    expect(await screen.findByRole('button', { name: 'Record a change' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Location' })).not.toBeInTheDocument()
  })

  it("asks for the well's name to be typed before deleting it", async () => {
    wellReturns(overview())
    let deleted = 0
    server.use(
      http.delete('*/api/app/wells/well-1', () => {
        deleted++
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router } = renderWithProviders(<WellOverviewPage />, { ...canAll, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Delete well' }))
    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: 'Delete well' })
    expect(confirm).toBeDisabled()

    await userEvent.type(within(dialog).getByLabelText(/Type the well.s name/), 'Arroyo State # 14')
    expect(confirm).toBeDisabled()
    await userEvent.type(within(dialog).getByLabelText(/Type the well.s name/), 'h')
    expect(confirm).toBeEnabled()
    await userEvent.click(confirm)

    await waitFor(() => expect(router.state.location.pathname).toBe('/wells'))
    expect(deleted).toBe(1)
  })

  it('adds a sidetrack through the wellbore dialog and shows it', async () => {
    wellReturns(overview())
    answerFormData()
    const posted: unknown[] = []
    server.use(
      http.post('*/api/app/wells/well-1/wellbore', async ({ request }) => {
        posted.push(await request.json())
        return HttpResponse.json(
          overview({ wellbores: [...(overview().wellbores as object[]), wellbore(2, [], { name: 'Sidetrack 1', isHorizontal: true })] }),
        )
      }),
    )
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Add a wellbore' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.type(within(dialog).getByLabelText('Wellbore name'), 'Sidetrack 1')
    await userEvent.click(within(dialog).getByLabelText('Horizontal'))
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('region', { name: 'Wellbore 2 · Sidetrack 1' })).toBeInTheDocument()
    expect(posted[0]).toMatchObject({ name: 'Sidetrack 1', isHorizontal: true, totalDepth: null })
  })

  it('offers "Sidetracked from" only when the well has another wellbore, and saves it', async () => {
    // One wellbore: editing it offers no parent, adding a second one does.
    wellReturns(overview())
    answerFormData()
    const sent: { path: string; body: Record<string, unknown> }[] = []
    const withSidetrack = overview({
      wellbores: [...(overview().wellbores as object[]), wellbore(2, [], { name: 'Sidetrack 1', parentWellboreId: 'bore-1', kickOffPoint: 5200 })],
    })
    server.use(
      http.post('*/api/app/wells/well-1/wellbore', async ({ request }) => {
        sent.push({ path: 'add', body: (await request.json()) as Record<string, unknown> })
        return HttpResponse.json(withSidetrack)
      }),
      http.put('*/api/app/wells/well-1/wellbore/:id', async ({ request, params }) => {
        sent.push({ path: String(params.id), body: (await request.json()) as Record<string, unknown> })
        return HttpResponse.json(withSidetrack)
      }),
    )
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })

    await userEvent.click(within(await screen.findByRole('region', { name: /^Wellbore 1/ })).getAllByRole('button', { name: 'Edit' })[0])
    let dialog = await screen.findByRole('dialog')
    expect(within(dialog).queryByLabelText('Sidetracked from')).not.toBeInTheDocument()
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    await userEvent.click(screen.getByRole('button', { name: 'Add a wellbore' }))
    dialog = await screen.findByRole('dialog')
    const parent = within(dialog).getByLabelText('Sidetracked from')
    expect(within(parent).getAllByRole('option').map((x) => x.textContent)).toEqual(['Not a sidetrack', 'Wellbore 1'])
    await userEvent.selectOptions(parent, 'Wellbore 1')
    await userEvent.type(within(dialog).getByLabelText('Kick-off point (ft)'), '5200')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await screen.findByRole('region', { name: 'Wellbore 2 · Sidetrack 1' })

    // Editing the sidetrack shows its parent and can clear it; a wellbore is never offered itself.
    await userEvent.click(within(screen.getByRole('region', { name: /^Wellbore 2/ })).getAllByRole('button', { name: 'Edit' })[0])
    dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Sidetracked from')).toHaveValue('bore-1')
    expect(within(within(dialog).getByLabelText('Sidetracked from')).getAllByRole('option')).toHaveLength(2)
    await userEvent.selectOptions(within(dialog).getByLabelText('Sidetracked from'), 'Not a sidetrack')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(2))

    expect(sent[0]).toMatchObject({ path: 'add', body: { parentWellboreId: 'bore-1', kickOffPoint: 5200 } })
    expect(sent[1]).toMatchObject({ path: 'bore-2', body: { parentWellboreId: null, kickOffPoint: 5200 } })
  })

  it('shows a refused parent beside the choice', async () => {
    wellReturns(overview({ wellbores: [...(overview().wellbores as object[]), wellbore(2, [], { name: 'Sidetrack 1', parentWellboreId: 'bore-1' })] }))
    answerFormData()
    server.use(
      http.put('*/api/app/wells/well-1/wellbore/bore-1', () =>
        HttpResponse.json(
          { error: { code: 'WellStrap:Wellbores:ParentLoop', message: 'That would make two wellbores each the sidetrack of the other.' } },
          { status: 403 },
        ),
      ),
    )
    renderWithProviders(<WellOverviewPage />, { ...canEdit, ...at })

    await userEvent.click(within(await screen.findByRole('region', { name: /^Wellbore 1/ })).getAllByRole('button', { name: 'Edit' })[0])
    const dialog = await screen.findByRole('dialog')
    await userEvent.selectOptions(within(dialog).getByLabelText('Sidetracked from'), 'Wellbore 2 · Sidetrack 1')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    const alert = await within(dialog).findByRole('alert')
    expect(alert).toHaveTextContent('each the sidetrack of the other')
    expect(within(dialog).getByLabelText('Sidetracked from').parentElement).toContainElement(alert)
    expect(within(dialog).getAllByRole('alert')).toHaveLength(1)
  })
})

import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { canAll, canEdit, fieldEntry, viewOnly } from '../testData'
import { EventPage } from './EventPage'
import { answerEvents, eventDetail, wellEvents } from './testData'

const at = { route: '/wells/well-1/events/ev-2' }
const facts = () => screen.getAllByRole('term').map((x) => `${x.textContent}: ${x.nextElementSibling?.textContent}`)
const buttons = () => screen.queryAllByRole('button').map((x) => x.getAttribute('aria-label') ?? x.textContent)

describe('EventPage', () => {
  it('shows everything about the event and its log in the order the work was done', async () => {
    answerEvents(wellEvents(), eventDetail({ days: [...eventDetail().days].reverse() }))
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })

    expect(await screen.findByRole('heading', { level: 2, name: 'Pump change' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: '← Events' })).toHaveAttribute('href', '/wells/well-1/events')
    expect(facts()).toEqual([
      'Category: Subsurface', 'Reason: Pump change', 'Status: Complete', 'Down from: May 30, 2026, 4:00 PM', 'Back on: Jun 3, 2026, 9:15 AM · 89.3 hours down',
      'Work: Jun 2, 2026 to Jun 3, 2026', 'Rig or contractor: Llano Well Service, rig 7', 'What failed: Pump', 'Cause: Wear',
      'Depth: 5,848 ft', 'Comments: Pump had 14 months in the hole.',
    ])

    const log = screen.getByRole('region', { name: 'Daily log' })
    const rows = within(log).getAllByRole('row').slice(1).map((x) => within(x).getAllByRole('cell').slice(0, 3).map((c) => c.textContent))
    expect(rows).toEqual([['Jun 2, 2026', '9.5', 'Rigged up. Pulled rods and pump.'], ['Jun 3, 2026', '3.0', 'Hung on. Well pumping at 9:15.']])

    // A viewer changes nothing.
    expect(buttons()).toEqual([])
  })

  it('says a well is still down, and leaves out what was not recorded', async () => {
    answerEvents(wellEvents(), eventDetail({
      summary: 'Rod part', backOn: null, isDown: true, isOpen: true, hoursDown: 33.47, statusId: null, statusName: null, workStarted: null, workEnded: null,
      contractor: null, whatFailedId: null, whatFailedName: null, failureCauseId: null, failureCauseName: null, failureDepth: null, comments: null, days: [],
    }))
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })

    await screen.findByRole('heading', { level: 2, name: 'Rod part' })
    expect(facts()).toEqual(['Category: Subsurface', 'Reason: Pump change', 'Down from: May 30, 2026, 4:00 PM', 'Back on: Still down · 33.5 hours so far'])
    expect(within(screen.getByRole('region', { name: 'Daily log' })).getByText('No work has been logged.')).toBeInTheDocument()
  })

  it('keeps an entry that is no longer offered on the event that has it, and lets it be cleared', async () => {
    const sent = answerEvents(wellEvents(), eventDetail({
      whatFailedId: 'item-14-4', whatFailedName: 'insert pump', whatFailedActive: false,
      failureCauseId: 'item-15-4', failureCauseName: 'Rod wear', failureCauseActive: false,
    }))
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    await screen.findByRole('heading', { level: 2, name: 'Pump change' })
    expect(facts()).toContain('What failed: insert pump')
    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    const dialog = await screen.findByRole('dialog', { name: 'Edit event' })
    const options = (label: string) => within(within(dialog).getByLabelText(label)).getAllByRole('option').map((x) => x.textContent)
    await waitFor(() => expect(options('What failed')).toEqual(['', 'Rods', 'Pump', 'Tubing', 'insert pump (no longer offered)', 'Other']))
    expect(options('Cause')).toEqual(['', 'Corrosion', 'Wear', 'Sand or solids', 'Rod wear (no longer offered)'])
    expect(within(dialog).getByLabelText('What failed')).toHaveValue('item-14-4')

    await userEvent.selectOptions(within(dialog).getByLabelText('Cause'), '')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ body: { whatFailedId: 'item-14-4', failureCauseId: null } })
  })

  it('lets someone who may edit wells change the event and keep its log', async () => {
    const sent = answerEvents()
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    await screen.findByRole('heading', { level: 2, name: 'Pump change' })
    expect(buttons()).toEqual(['Edit', 'Delete', 'Add a day', 'Edit Jun 2, 2026', 'Delete Jun 2, 2026', 'Edit Jun 3, 2026', 'Delete Jun 3, 2026'])

    await userEvent.click(screen.getByRole('button', { name: 'Edit' }))
    let dialog = await screen.findByRole('dialog', { name: 'Edit event' })
    expect(within(dialog).getByLabelText('Summary')).toHaveValue('Pump change')
    expect(within(dialog).getByLabelText('Down from')).toHaveValue('2026-05-30')
    // What failed and why are picked, in the tenant's order; an entry made inactive is not offered.
    const options = (label: string) => within(within(dialog).getByLabelText(label)).getAllByRole('option').map((x) => x.textContent)
    expect(options('What failed')).toEqual(['', 'Rods', 'Pump', 'Tubing', 'Other'])
    expect(options('Cause')).toEqual(['', 'Corrosion', 'Wear', 'Sand or solids'])
    expect(within(dialog).getByLabelText('What failed')).toHaveValue('item-14-2')
    await userEvent.selectOptions(within(dialog).getByLabelText('Cause'), 'Sand or solids')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ method: 'PUT', path: 'ev-2', body: { summary: 'Pump change', whatFailedId: 'item-14-2', failureCauseId: 'item-15-3', downFrom: '2026-05-30T16:00:00', backOn: '2026-06-03T09:15:00', failureDepth: 5848 } })

    await userEvent.click(screen.getByRole('button', { name: 'Add a day' }))
    dialog = await screen.findByRole('dialog', { name: 'Add a day' })
    await userEvent.clear(within(dialog).getByLabelText('Date'))
    await userEvent.type(within(dialog).getByLabelText('Date'), '2026-06-04')
    await userEvent.type(within(dialog).getByLabelText('Hours'), '2.5')
    await userEvent.type(within(dialog).getByLabelText('What was done'), 'Checked pump action.')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(2))
    expect(sent[1]).toEqual({ method: 'POST', path: 'ev-2/day', body: { workDate: '2026-06-04', hours: 2.5, narrative: 'Checked pump action.' } })

    await userEvent.click(screen.getByRole('button', { name: 'Edit Jun 3, 2026' }))
    dialog = await screen.findByRole('dialog', { name: 'Edit day' })
    expect(within(dialog).getByLabelText('Hours')).toHaveValue(3)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(3))
    expect(sent[2]).toMatchObject({ method: 'PUT', path: 'ev-2/day/day-2' })

    await userEvent.click(screen.getByRole('button', { name: 'Delete Jun 2, 2026' }))
    await userEvent.click(within(await screen.findByRole('dialog', { name: /^Delete/ })).getByRole('button', { name: 'Delete' }))
    await waitFor(() => expect(sent).toHaveLength(4))
    expect(sent[3]).toMatchObject({ method: 'DELETE', path: 'ev-2/day/day-1' })
  })

  it('deletes the event and goes back to the well\'s events', async () => {
    const sent = answerEvents()
    const view = renderWithProviders(<EventPage />, { ...canAll, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    const confirm = await screen.findByRole('dialog', { name: /^Delete/ })
    expect(within(confirm).getByText(/allocated again/)).toBeInTheDocument()
    await userEvent.click(within(confirm).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(sent).toEqual([{ method: 'DELETE', path: 'ev-2', body: undefined }]))
    await waitFor(() => expect(view.router.state.location.pathname).toBe('/wells/well-1/events'))
  })

  it('gives field entry the times, the reason and the comments, and sends only those', async () => {
    const sent = answerEvents()
    renderWithProviders(<EventPage />, { ...fieldEntry, ...at })

    await screen.findByRole('heading', { level: 2, name: 'Pump change' })
    // This event has a log and a failure record: not theirs to delete, and no log buttons.
    expect(buttons()).toEqual(['Edit times and reason'])

    await userEvent.click(screen.getByRole('button', { name: 'Edit times and reason' }))
    const dialog = await screen.findByRole('dialog', { name: 'Edit times and reason' })
    expect(within(dialog).queryByLabelText('Summary')).not.toBeInTheDocument()
    expect(within(dialog).queryByLabelText('What failed')).not.toBeInTheDocument()
    // The reasons arrive a moment after the dialog opens.
    await within(dialog).findByRole('option', { name: 'Pump change' })
    expect(within(dialog).getByLabelText('Reason')).toHaveValue('item-12-2')
    await userEvent.clear(within(dialog).getByLabelText('Comments'))
    await userEvent.type(within(dialog).getByLabelText('Comments'), 'Back at 9:15.')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toEqual({
      method: 'PUT', path: 'ev-2/field', body: { downFrom: '2026-05-30T16:00:00', backOn: '2026-06-03T09:15:00', reasonId: 'item-12-2', comments: 'Back at 9:15.' },
    })
  })

  it('lets field entry delete a bare mark, and someone who may only edit not delete at all', async () => {
    answerEvents(wellEvents(), eventDetail({ isFieldOnly: true, days: [] }))
    const view = renderWithProviders(<EventPage />, { ...fieldEntry, ...at })
    await screen.findByRole('heading', { level: 2, name: 'Pump change' })
    expect(buttons()).toEqual(['Edit times and reason', 'Delete'])
    view.unmount()

    answerEvents()
    renderWithProviders(<EventPage />, { ...canEdit, ...at })
    await screen.findByRole('heading', { level: 2, name: 'Pump change' })
    expect(buttons()).toEqual(['Edit', 'Add a day', 'Edit Jun 2, 2026', 'Edit Jun 3, 2026'])
  })

  it('says which closed days were left as they were', async () => {
    answerEvents(wellEvents(), eventDetail({ closedDaysLeft: ['2026-05-30', '2026-05-31'] }))
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })

    const note = await screen.findByRole('note')
    expect(note).toHaveTextContent('May 30, 2026 and May 31, 2026 are in a closed period')
    expect(note).toHaveTextContent('Production')
  })

  it('says so when the event is not there or not in the user\'s access', async () => {
    const { http, HttpResponse } = await import('msw')
    const { server } = await import('@/test/server')
    server.use(http.get('*/api/app/well-events/ev-2', () => HttpResponse.json({ error: { message: 'There is no such entity.' } }, { status: 404 })))
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })
    expect(await screen.findByText('This event was not found. It may have been deleted.')).toBeInTheDocument()
  })
})

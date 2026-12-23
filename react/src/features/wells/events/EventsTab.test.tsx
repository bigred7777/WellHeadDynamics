import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { refusal } from '@/features/setup/testData'
import { renderWithProviders } from '@/test/render'
import { canAll, canEdit, fieldEntry, viewOnly } from '../testData'
import { EventsTab } from './EventsTab'
import { nowLocal } from './format'
import { answerEvents, eventRow, wellEvents } from './testData'

const at = { route: '/wells/well-1/events' }
const cells = (row: HTMLElement) => within(row).getAllByRole('cell').map((x) => x.textContent)
const upEvents = () => wellEvents().slice(1)

describe('EventsTab', () => {
  it('lists the well\'s events with when it went down and came back', async () => {
    answerEvents()
    renderWithProviders(<EventsTab />, { ...viewOnly, ...at })

    const rows = await screen.findAllByRole('row')
    expect(within(rows[0]).getAllByRole('columnheader').map((x) => x.textContent)).toEqual([
      'Date', 'Summary', 'Category', 'Reason', 'Status', 'Down from', 'Back on', 'Hours down',
    ])
    expect(cells(rows[1])).toEqual(['Dec 8, 2026', 'Rod part', 'Subsurface', 'Rod part', 'Waiting on rig', 'Dec 8, 2026, 2:30 PM', 'Down', '33.5'])
    expect(cells(rows[2])).toEqual(['Sep 19, 2026', 'Breaker tripped in storm', 'Surface', 'Electrical', 'Complete', 'Sep 19, 2026, 6:10 AM', 'Sep 19, 2026, 11:40 AM', '5.5'])
    expect(cells(rows[4])).toEqual(['Mar 11, 2026', 'Replaced stuffing box packing', 'Surface', '', '', 'Not down', '', ''])
    expect(within(rows[3]).getByRole('link', { name: 'Pump change' })).toHaveAttribute('href', '/wells/well-1/events/ev-2')

    // A viewer has nothing to press.
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('says so when nothing has happened yet', async () => {
    answerEvents([])
    renderWithProviders(<EventsTab />, { ...viewOnly, ...at })
    expect(await screen.findByText('No events are recorded for this well yet.')).toBeInTheDocument()
  })

  it('lets a pumper mark an up well down, with the time now and only the three fields', async () => {
    const sent = answerEvents(upEvents())
    renderWithProviders(<EventsTab />, { ...fieldEntry, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Mark down' }))
    expect(screen.queryByRole('button', { name: 'Back on' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add an event' })).not.toBeInTheDocument()

    const dialog = await screen.findByRole('dialog', { name: 'Mark down · Arroyo State # 14H' })
    const now = nowLocal()
    expect(within(dialog).getByLabelText('Down from')).toHaveValue(now.date)
    expect((within(dialog).getByLabelText('Time') as HTMLInputElement).value).toMatch(/^\d\d:\d\d$/)
    // Only reasons still in use are offered.
    await within(dialog).findByRole('option', { name: 'Electrical' })
    expect(within(dialog).queryByRole('option', { name: 'Old reason' })).not.toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('Time'))
    await userEvent.type(within(dialog).getByLabelText('Time'), '06:45')
    await userEvent.selectOptions(within(dialog).getByLabelText('Reason'), 'Electrical')
    await userEvent.type(within(dialog).getByLabelText('Comments'), 'Breaker out.')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Mark down' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toEqual({ method: 'POST', path: 'well-1/mark-down', body: { downFrom: `${now.date}T06:45:00`, reasonId: 'item-12-3', comments: 'Breaker out.' } })
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('opens on the organization\'s day and time and says which zone the time is in', async () => {
    // The device is already in Saturday (UTC); in Chicago it is still Friday evening.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-12T03:12:00Z'))
    try {
      answerEvents(upEvents())
      renderWithProviders(<EventsTab />, { ...fieldEntry, ...at, timeZone: 'America/Chicago' })

      await userEvent.click(await screen.findByRole('button', { name: 'Mark down' }))
      const dialog = await screen.findByRole('dialog')
      const date = within(dialog).getByLabelText('Down from')
      expect(date).toHaveValue('2026-12-11')
      expect(date).toHaveAttribute('max', '2026-12-11')
      expect(within(dialog).getByLabelText('Time')).toHaveValue('21:12')
      expect(within(dialog).getByLabelText('Time')).toHaveAccessibleDescription('Central time (Chicago)')
    } finally {
      vi.useRealTimers()
    }
  })

  it('says nothing about a zone when none is known', async () => {
    answerEvents(upEvents())
    renderWithProviders(<EventsTab />, { ...fieldEntry, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Mark down' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Time')).not.toHaveAccessibleDescription()
  })

  it('offers Back on for a well that is down, and sends the time and comments', async () => {
    const sent = answerEvents()
    renderWithProviders(<EventsTab />, { ...fieldEntry, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Back on' }))
    expect(screen.queryByRole('button', { name: 'Mark down' })).not.toBeInTheDocument()
    const dialog = await screen.findByRole('dialog', { name: 'Back on · Arroyo State # 14H' })
    expect(within(dialog).getByText(/Down since Dec 8, 2026, 2:30 PM/)).toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('Back on'))
    await userEvent.type(within(dialog).getByLabelText('Back on'), '2026-12-09')
    await userEvent.clear(within(dialog).getByLabelText('Time'))
    await userEvent.type(within(dialog).getByLabelText('Time'), '09:15')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Back on' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toEqual({ method: 'POST', path: 'ev-1/mark-back-on', body: { backOn: '2026-12-09T09:15:00', comments: null } })
  })

  it('shows the server\'s sentence when a mark is refused', async () => {
    answerEvents(upEvents(), undefined, () => refusal('WellStrap:WellEvents:TimeInFuture', 'That time has not come yet.'))
    renderWithProviders(<EventsTab />, { ...fieldEntry, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Mark down' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Mark down' }))
    expect(await within(dialog).findByText('That time has not come yet.')).toBeInTheDocument()
  })

  it('gives someone who may edit wells Add an event as well', async () => {
    const sent = answerEvents(upEvents())
    renderWithProviders(<EventsTab />, { ...canEdit, ...at })

    expect(await screen.findByRole('button', { name: 'Mark down' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Add an event' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add an event' })
    await userEvent.type(within(dialog).getByLabelText('Summary'), 'Pump change')
    await userEvent.selectOptions(within(dialog).getByLabelText('Category'), 'Subsurface')
    await userEvent.type(within(dialog).getByLabelText('Work started'), '2026-06-02')
    await userEvent.selectOptions(within(dialog).getByLabelText('What failed'), 'Pump')
    await userEvent.type(within(dialog).getByLabelText('Depth (ft)'), '5848')
    expect(within(within(dialog).getByLabelText('Expense class')).getAllByRole('option').map((x) => x.textContent)).toEqual(['Not set', 'Lease operating expense', 'Workover', 'Capital'])
    await userEvent.selectOptions(within(dialog).getByLabelText('Expense class'), 'Workover')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toEqual({
      method: 'POST', path: 'well-1',
      body: {
        category: 1, summary: 'Pump change', reasonId: null, statusId: null, downFrom: null, backOn: null, workStarted: '2026-06-02', workEnded: null,
        contractor: null, whatFailedId: 'item-14-2', failureCauseId: null, failureDepth: 5848, comments: null, expenseClass: 2, drilling: null,
      },
    })
  })

  it('does not offer the buttons of one permission to the holder of another', async () => {
    answerEvents([eventRow()])
    renderWithProviders(<EventsTab />, { ...canAll, ...at })
    expect(await screen.findByRole('button', { name: 'Back on' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add an event' })).toBeInTheDocument()
  })
})

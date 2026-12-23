import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { refusal } from '@/features/setup/testData'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { canAll, fieldEntry, overview, viewOnly } from '../../testData'
import { answerCosts, eventCosts, seeCosts } from '../costs/testData'
import { EventDialog } from '../EventDialog'
import { EventPage } from '../EventPage'
import { answerEvents, eventDetail, wellEvents } from '../testData'
import { answerDrilling, drillingEvent, drillingJob, jobBits, jobDays } from './testData'

const at = { route: '/wells/well-1/events/ev-9' }
const granted = (...sets: { grantedPolicies: object }[] | object[]) => ({
  grantedPolicies: Object.assign({}, ...sets.map((x) => ('grantedPolicies' in x ? x.grantedPolicies : x))) as Record<string, boolean>,
})
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
const rowsOf = (table: HTMLElement) => within(table).getAllByRole('row').map((x) => within(x).queryAllByRole('cell').map((c) => c.textContent))
const headsOf = (table: HTMLElement) => within(table).getAllByRole('columnheader').map((x) => x.textContent)
const reports = async () => within(await screen.findByRole('region', { name: 'Daily reports' })).findByRole('table')

describe('A drilling job', () => {
  it('lists its daily reports with what each day made, and no cost without Job costs', async () => {
    answerEvents(wellEvents(), drillingEvent())
    const { asked } = answerCosts()
    answerDrilling(drillingJob({ days: jobDays(false), costsByClass: null }))
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })

    const table = await reports()
    expect(headsOf(table)).toEqual(['No.', 'Date', 'Depth, ft', 'Made today', 'Present operations', 'Mud wt', 'Hours'])
    const rows = rowsOf(table).slice(1)
    expect(rows).toHaveLength(10)
    expect(rows[0]).toEqual(['1', 'Mar 2, 2026', '420', '420', 'Spud. Drill 12-1/4 in surface hole', '8.6', '18.0'])
    expect(rows[2]).toEqual(['3', 'Mar 4, 2026', '1,850', '0', 'Run and cement 8-5/8 in casing. WOC', '8.8', '24.0'])
    expect(within(table).getByRole('link', { name: 'Report 5, Mar 6, 2026' })).toHaveAttribute('href', '/wells/well-1/events/ev-9/days/day-5')

    // The job's own facts, and none of a workover's.
    const facts = within(screen.getByRole('region', { name: 'Event' })).getAllByRole('term').map((x) => `${x.textContent}: ${x.nextElementSibling?.textContent}`)
    expect(facts).toEqual([
      'Category: Drilling', 'Status: Complete', 'Wellbore: Wellbore 1', 'Work: Mar 2, 2026 to Mar 11, 2026', 'Rig contractor: Llano Drilling', 'Rig: Rig 14',
      'Supervisor: R. Castellanos', 'Spud: Mar 2, 2026', 'Reached TD on: Mar 10, 2026', 'Proposed depth: 8,400 ft', 'Expense class: Capital', 'AFE: D-2603',
    ])
    expect(screen.queryByRole('region', { name: 'Daily log' })).not.toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Costs' })).not.toBeInTheDocument()
    expect(asked).toEqual([])
    expect(document.body.textContent).not.toMatch(/\$/)
    expect(screen.queryByRole('button', { name: 'Add a bit' })).not.toBeInTheDocument()
  })

  it('shows the cost of each day and to date to a holder of Job costs, and the costs by class', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerCosts(eventCosts({ eventId: 'ev-9', afeNumber: 'D-2603', afeAmount: 465000, spent: 421800, remaining: 43200, percentSpent: 90.7, sharedAfe: null }))
    answerDrilling()
    renderWithProviders(<EventPage />, { ...granted(viewOnly, seeCosts), ...at })

    const table = await reports()
    expect(headsOf(table).slice(-2)).toEqual(['Cost', 'Cost to date'])
    expect(rowsOf(table)[5].slice(-2)).toEqual(['26,970.00', '202,120.00'])
    expect(rowsOf(table)[10].slice(-2)).toEqual(['109,350.00', '421,800.00'])

    const costs = await screen.findByRole('region', { name: 'Costs' })
    await within(costs).findByRole('table', { name: 'By expense item' })
    await userEvent.click(within(costs).getByRole('button', { name: 'By class' }))
    expect(rowsOf(within(costs).getByRole('table', { name: 'By class' })).slice(1)).toEqual([
      ['Intangible drilling', '268,300.00'], ['Tangible drilling', '153,500.00'], ['Total', '$421,800.00'],
    ])
    await userEvent.click(within(costs).getByRole('button', { name: 'By expense item' }))
    expect(within(costs).getByRole('table', { name: 'By expense item' })).toBeInTheDocument()
  })

  it('draws depth against days with the proposed depth', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerDrilling()
    renderWithProviders(<EventPage />, { ...viewOnly, ...at })

    const chart = await screen.findByRole('img', { name: /Depth against days/ })
    expect(chart).toHaveAccessibleName('Depth against days from spud: 10 days, 420 ft on day 0 to 8,400 ft on day 9. Proposed depth 8,400 ft.')
    expect(chart.querySelectorAll('circle')).toHaveLength(10)
    expect(chart.querySelector('line[stroke-dasharray]')).not.toBeNull()
  })

  it('keeps a bit record, says when feet and depths disagree, and saves a bit', async () => {
    const bits = jobBits()
    bits[1] = { ...bits[1], feet: 5500, mismatch: 40 }
    answerEvents(wellEvents(), drillingEvent())
    const { sent } = answerDrilling(drillingJob({ bits }))
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    const card = await screen.findByRole('region', { name: 'Bits' })
    const table = await within(card).findByRole('table')
    expect(headsOf(table)).toEqual(['No.', 'Size, in', 'Make and type', 'In', 'Out', 'Feet', 'Hours', 'ft/h', 'Actions'])
    expect(rowsOf(table)[1].slice(0, 8)).toEqual(['1', '12.25', 'Caprock Bits · Tricone', '0', '1,850', '1,850', '21.5', '86.0'])
    expect(within(card).getByText('Bit 2: its runs add up to 5,500 ft, and depth in to depth out is 5,540 ft.')).toBeInTheDocument()

    await userEvent.click(within(card).getByRole('button', { name: 'Add a bit' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Number')).toHaveValue(4)
    await userEvent.type(within(dialog).getByLabelText('Size (in)'), '7.875')
    await userEvent.type(within(dialog).getByLabelText('Type'), ' PDC ')
    await userEvent.type(within(dialog).getByLabelText('Depth in (ft)'), '8400')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    await closed()
    expect(sent).toEqual([
      { method: 'POST', path: 'ev-9/bit', body: { number: 4, size: 7.875, make: null, type: 'PDC', serialNumber: null, depthIn: 8400, depthOut: null, comments: null } },
    ])

    await userEvent.click(within(card).getByRole('button', { name: 'Delete bit 3' }))
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Delete' }))
    await closed()
    expect(sent[1]).toEqual({ method: 'DELETE', path: 'ev-9/bit/bit-3', body: undefined })
  })

  it('says in the day dialog that hours follow the time log', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerDrilling()
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    await userEvent.click(within(await reports()).getByRole('button', { name: 'Edit Mar 6, 2026' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Hours')).toHaveAccessibleDescription('Once the day has a time log, its hours are where the log ends.')
  })

  it('says what goes with a day and with the job before deleting either', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerDrilling()
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    await userEvent.click(within(await reports()).getByRole('button', { name: 'Delete Mar 6, 2026' }))
    let dialog = await screen.findByRole('dialog')
    expect(dialog).toHaveTextContent("The day is removed from the job with its drilling figures, time log and bit runs. This cannot be undone from the screen.")
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    await closed()

    await userEvent.click(screen.getByRole('button', { name: 'Delete' }))
    dialog = await screen.findByRole('dialog')
    expect(dialog).toHaveTextContent('The job is removed with its daily reports, time logs and bits. This cannot be undone from the screen.')
  })

  it('shows a refused bit in its dialog', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerDrilling(drillingJob(), undefined, () => refusal('WellStrap:Drilling:DuplicateBitNumber', 'This job already has a bit numbered 2.'))
    renderWithProviders(<EventPage />, { ...canAll, ...at })

    await userEvent.click(await screen.findByRole('button', { name: 'Edit bit 3' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Depth out (ft)')).toHaveValue(8400)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))
    expect(await within(dialog).findByText('This job already has a bit numbered 2.')).toBeInTheDocument()
  })

  it('offers someone with field entry only nothing to change', async () => {
    answerEvents(wellEvents(), drillingEvent())
    answerDrilling()
    renderWithProviders(<EventPage />, { ...fieldEntry, ...at })

    await reports()
    expect(screen.queryByRole('button', { name: /Edit/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument()
  })

  it('leaves a workover exactly as it was', async () => {
    answerEvents()
    const { asked } = answerDrilling()
    renderWithProviders(<EventPage />, { ...canAll, route: '/wells/well-1/events/ev-2' })

    await screen.findByRole('region', { name: 'Daily log' })
    expect(screen.queryByRole('region', { name: 'Daily reports' })).not.toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Bits' })).not.toBeInTheDocument()
    expect(asked).toEqual([])
  })
})

describe('The event dialog for a drilling job', () => {
  const answerWell = (wellbores?: object[]) =>
    server.use(http.get('*/api/app/wells/well-1', () => HttpResponse.json(overview(wellbores ? { wellbores } : {}))))

  it('asks for the wellbore, rig and proposed depth in place of down time and failure', async () => {
    const sent = answerEvents()
    answerWell()
    renderWithProviders(<EventDialog wellId="well-1" onClose={() => {}} />, canAll)

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('What failed')).toBeInTheDocument()
    expect(within(dialog).queryByLabelText('Wellbore')).not.toBeInTheDocument()

    await userEvent.selectOptions(within(dialog).getByLabelText('Category'), 'Drilling')
    for (const gone of ['Reason', 'Down from', 'Back on', 'What failed', 'Cause', 'Depth (ft)']) {
      expect(within(dialog).queryByLabelText(gone)).not.toBeInTheDocument()
    }

    // The well's only wellbore is chosen already, and drilling is capital until someone says otherwise.
    await waitFor(() => expect(within(dialog).getByLabelText('Wellbore')).toHaveValue('bore-1'))
    expect(within(dialog).getByLabelText('Expense class')).toHaveValue('3')
    await userEvent.type(within(dialog).getByLabelText('Summary'), 'Drill new well')
    await userEvent.type(within(dialog).getByLabelText('Rig contractor'), 'Llano Drilling')
    await userEvent.type(within(dialog).getByLabelText('Rig'), 'Rig 14')
    await userEvent.type(within(dialog).getByLabelText('Proposed depth (ft)'), '8400')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toEqual({
      category: 4, summary: 'Drill new well', reasonId: null, statusId: null, downFrom: null, backOn: null, workStarted: null, workEnded: null,
      contractor: 'Llano Drilling', whatFailedId: null, failureCauseId: null, failureDepth: null, comments: null, expenseClass: 3,
      drilling: { wellboreId: 'bore-1', rig: 'Rig 14', supervisor: null, proposedDepth: 8400 },
    })
  })

  it('opens a drilling job with its values and sends a workover no drilling part', async () => {
    const sent = answerEvents()
    answerWell()
    const { unmount } = renderWithProviders(<EventDialog wellId="well-1" event={drillingEvent()} onClose={() => {}} />, canAll)
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Rig')).toHaveValue('Rig 14')
    expect(within(dialog).getByLabelText('Supervisor')).toHaveValue('R. Castellanos')
    expect(within(dialog).getByLabelText('Proposed depth (ft)')).toHaveValue(8400)
    unmount()

    renderWithProviders(<EventDialog wellId="well-1" event={eventDetail()} onClose={() => {}} />, canAll)
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect((sent[0].body as { drilling: unknown }).drilling).toBeNull()
  })
})

import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { addMonths, thisMonth } from '@/features/production/month'
import { todayIso } from '@/features/wells/format'
import { ReportPage } from './ReportPage'
import { server } from '@/test/server'
import { answerReports, canReport, info, reportList, result } from './testData'

const reportListed = (key: string) => reportList().find((x) => x.key === key)!

const show = (key: string, search = '') => renderWithProviders(<ReportPage />, { ...canReport, tenant: { name: 'Caprock Ridge Energy', isAvailable: true }, route: `/reports/${key}${search}` })
const searchOf = (view: ReturnType<typeof show>) => view.router.state.location.search as Record<string, unknown>
const labels = () => [...document.querySelectorAll('form label')].map((x) => x.textContent)
const monthStart = `${thisMonth()}-01`

afterEach(() => vi.restoreAllMocks())

describe('ReportPage', () => {
  it('offers the filters the report takes, with dates filled in, and runs nothing until asked', async () => {
    const { runs } = answerReports()
    const view = show('daily-production')

    expect(await screen.findByRole('heading', { name: 'Daily production' })).toBeInTheDocument()
    await screen.findByRole('option', { name: 'North Loop' })
    expect(labels()).toEqual(['From', 'To', 'Operator', 'Battery', 'Route', 'Foreman', 'Superintendent'])
    expect(screen.getByLabelText('From')).toHaveValue(monthStart)
    expect(screen.getByLabelText('To')).toHaveValue(todayIso())
    expect(runs).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Print' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Download Excel' })).toBeDisabled()
    expect(screen.getByText('Choose what you want and then Run.')).toBeInTheDocument()

    await userEvent.selectOptions(screen.getByLabelText('Route'), 'North Loop')
    await userEvent.click(screen.getByRole('button', { name: 'Run' }))

    await waitFor(() => expect(runs).toHaveLength(1))
    expect(runs[0]).toEqual({ key: 'daily-production', from: monthStart, to: todayIso(), routeId: 'route-1' })
    expect(searchOf(view)).toEqual({ from: monthStart, to: todayIso(), routeId: 'route-1', run: 1 })
  })

  it('asks for the dates each kind of report needs', async () => {
    answerReports()
    const day = show('stock-on-hand')
    await screen.findByRole('heading', { name: 'Stock on hand' })
    expect(labels().slice(0, 1)).toEqual(['Date'])
    expect(screen.getByLabelText('Date')).toHaveValue(todayIso())
    day.unmount()

    const months = show('injection-monthly')
    await screen.findByRole('heading', { name: 'Injection monthly' })
    expect(screen.getByLabelText('From month')).toHaveValue(addMonths(thisMonth(), -2))
    expect(screen.getByLabelText('To month')).toHaveValue(thisMonth())
    months.unmount()

    const asOf = show('casing')
    await screen.findByRole('heading', { name: 'Casing' })
    expect(labels()).toEqual(['As of', 'Lease'])
    asOf.unmount()

    show('well-list')
    await screen.findByRole('heading', { name: 'Well list' })
    expect(labels()).toEqual(['Operator', 'Battery', 'Route', 'Foreman', 'Superintendent'])
  })

  it('runs at once from an address that says it was run, with what the address holds', async () => {
    const { runs } = answerReports()
    show('daily-production', '?from=2026-12-01&to=2026-12-03&routeId=route-1&run=1')

    const table = await screen.findByRole('table', { name: 'Daily production' })
    expect(runs).toEqual([{ key: 'daily-production', from: '2026-12-01', to: '2026-12-03', routeId: 'route-1' }])
    expect(screen.getByLabelText('From')).toHaveValue('2026-12-01')
    expect(screen.getByLabelText('Route')).toHaveValue('route-1')

    // Groups have a heading and a subtotal; numbers keep their decimals and thousands; a note sits by its row.
    const rows = within(table).getAllByRole('row').map((row) => within(row).queryAllByRole('cell').map((x) => x.textContent))
    expect(within(table).getAllByRole('columnheader').map((x) => x.textContent)).toEqual(['Date', 'Oil (bbl)', 'Gas (MCF)', 'Comments'])
    expect(rows.slice(1)).toEqual([
      ['Mesa Verde Central'],
      ['Dec 1, 2026', '25.72', '118', ''],
      ['Dec 2, 2026', '24.90 est.', '1,121', 'Tank 2 not gauged'],
      ['Mesa Verde Central total', '50.62', '1,239', ''],
      ['Cottonwood North'],
      ['Dec 1, 2026', '41.00', '64', ''],
      ['Cottonwood North total', '41.00', '64', ''],
      ['Total', '91.62', '1,303', ''],
    ])
    expect(within(table).getAllByRole('cell', { name: '25.72' })[0]).toHaveClass('text-right')
    expect(screen.getByTestId('report-summary')).toHaveTextContent('Dec 1 to Dec 3, 2026 · Route: North Loop · 3 rows · Run Dec 9, 2026 5:44 PM CST')
    expect(screen.getByRole('button', { name: 'Print' })).toBeEnabled()
  })

  it('says plainly when nothing is found and when a long report is cut short', async () => {
    answerReports((input) =>
      input.routeId ? result({ groups: [], totals: null, rowCount: 0, shownCount: 0 }) : result({ rowCount: 6410, shownCount: 2000, cutOff: true }),
    )
    const empty = show('daily-production', '?from=2026-12-01&to=2026-12-03&routeId=route-1&run=1')
    expect(await screen.findByText('Nothing found for Dec 1 to Dec 3, 2026 · Route: North Loop.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
    empty.unmount()

    show('daily-production', '?from=2026-12-01&to=2026-12-03&run=1')
    expect(await screen.findByText('Showing the first 2,000 of 6,410 rows. Download Excel for all of them.')).toBeInTheDocument()
  })

  it('shows what a report says about its totals under the table, on paper too', async () => {
    const note = '1 well has an interest missing. Its net figures are blank and are not in the net totals.'
    answerReports(() => result({ notes: [note] }))
    show('daily-production', '?from=2026-12-01&to=2026-12-03&run=1')
    const shown = await screen.findByText(note)
    expect(shown).toHaveAttribute('role', 'note')
    // It is part of the report, so it prints.
    expect(shown.className).not.toContain('print:hidden')
  })

  it('shows a refusal instead of a table', async () => {
    answerReports(() => HttpResponse.json({ error: { code: 'WellStrap:Reports:EndBeforeStart', message: 'The last date is before the first.' } }, { status: 403 }))
    show('daily-production', '?from=2026-12-05&to=2026-12-03&run=1')
    expect(await screen.findByText('The last date is before the first.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it("offers a report's own choice, and asks for no dates when the choice needs none", async () => {
    const { runs } = answerReports(() => result({ info: info('well-test-detail', { title: 'Well test detail' }) }))
    show('well-test-detail')
    const choice = await screen.findByLabelText('Show')
    expect(within(choice).getAllByRole('option').map((x) => x.textContent)).toEqual(['Tests in the range', "Each well's most recent test"])
    expect(screen.getByLabelText('From')).toBeInTheDocument()

    await userEvent.selectOptions(choice, 'latest')
    expect(screen.queryByLabelText('From')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Run' }))
    await waitFor(() => expect(runs).toEqual([{ key: 'well-test-detail', option: 'latest' }]))
  })

  it('prints, and downloads the same report as the workbook the server names', async () => {
    const { downloads } = answerReports()
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    const saved: { name: string; blob: Blob }[] = []
    URL.createObjectURL = vi.fn((blob: Blob) => (saved.push({ name: '', blob }), 'blob:test'))
    URL.revokeObjectURL = vi.fn()
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      saved[saved.length - 1].name = this.download
    })
    show('daily-production', '?from=2026-12-01&to=2026-12-03&routeId=route-1&run=1')
    await screen.findByRole('table', { name: 'Daily production' })

    await userEvent.click(screen.getByRole('button', { name: 'Print' }))
    expect(print).toHaveBeenCalledTimes(1)
    // On paper the report carries who it is for and what it covers.
    expect(screen.getByTestId('print-header')).toHaveTextContent('Caprock Ridge Energy')
    expect(screen.getByTestId('print-header')).toHaveTextContent('Dec 1 to Dec 3, 2026 · Route: North Loop')
    // When it was run is the organization's time, with its zone, as the server wrote it.
    expect(screen.getByTestId('print-header')).toHaveTextContent('Run Dec 9, 2026 5:44 PM CST')

    await userEvent.click(screen.getByRole('button', { name: 'Download Excel' }))
    await waitFor(() => expect(saved).toHaveLength(1))
    expect(downloads).toEqual([{ key: 'daily-production', from: '2026-12-01', to: '2026-12-03', routeId: 'route-1' }])
    expect(saved[0].name).toBe('Daily production 2026-12-01 to 2026-12-03.xlsx')
  })

  it('turns the page sideways on paper for a report with many columns', async () => {
    const wide = Array.from({ length: 9 }, (_, i) => ({ key: `c${i}`, label: `Column ${i}`, type: 0 as const, decimals: 0, total: false }))
    const { server } = await import('@/test/server')
    const { http } = await import('msw')
    answerReports()
    server.use(http.get('*/api/app/reports', () => HttpResponse.json([info('daily-production'), info('casing', { title: 'Casing', columns: wide })])))

    const narrow = show('daily-production')
    await screen.findByRole('heading', { name: 'Daily production' })
    expect(document.querySelector('style[data-print]')).toBeNull()
    narrow.unmount()

    show('casing')
    await screen.findByRole('heading', { name: 'Casing' })
    expect(document.querySelector('style[data-print]')?.textContent).toContain('landscape')
  })

  it('says so when a download is refused', async () => {
    answerReports()
    const { server } = await import('@/test/server')
    const { http } = await import('msw')
    server.use(http.post('*/api/app/reports/download', () => HttpResponse.json({ error: { message: 'That is too long a period for one report.' } }, { status: 403 })))
    show('daily-production', '?from=2026-12-01&to=2026-12-03&run=1')
    await screen.findByRole('table', { name: 'Daily production' })
    await userEvent.click(screen.getByRole('button', { name: 'Download Excel' }))
    expect(await screen.findByText('That is too long a period for one report.')).toBeInTheDocument()
  })

  it('says there is no such report for a key the user cannot run', async () => {
    answerReports()
    show('no-such-report')
    expect(await screen.findByText('There is no such report, or you may not run it.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'All reports' })).toHaveAttribute('href', '/reports')
  })

  it('offers to mail a report that has been run, with what it is narrowed to and without its dates', async () => {
    answerReports()
    const added: Record<string, unknown>[] = []
    server.use(
      http.post('*/api/app/my-mail', async ({ request }) => {
        added.push((await request.json()) as Record<string, unknown>)
        return HttpResponse.json({ id: 'mail-new', what: 'Daily production' })
      }),
    )
    show('daily-production')

    await screen.findByRole('heading', { name: 'Daily production' })
    // Nothing to mail until it has been run.
    expect(screen.queryByRole('button', { name: 'Mail me this' })).not.toBeInTheDocument()
    await screen.findByRole('option', { name: 'North Loop' })
    await userEvent.selectOptions(screen.getByLabelText('Route'), 'North Loop')
    await userEvent.click(screen.getByRole('button', { name: 'Run' }))

    await userEvent.click(await screen.findByRole('button', { name: 'Mail me this' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Mail me Daily production' }))
    expect(dialog.getByText(/The dates are not kept: each message covers its own period\./)).toBeInTheDocument()
    expect(dialog.queryByLabelText('What')).not.toBeInTheDocument()
    expect(dialog.queryByLabelText('Report')).not.toBeInTheDocument()
    expect(dialog.getByText('Covers the day before it is sent.')).toBeInTheDocument()
    await userEvent.selectOptions(dialog.getByLabelText('How often'), 'Weekly')
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(added).toEqual([{ kind: 1, reportKey: 'daily-production', routeId: 'route-1', frequency: 1, hour: 6, days: 1, skipEmpty: false }]))
    const status = await screen.findByText(/Added to/)
    expect(status).toHaveTextContent('Added to My mail: Daily production.')
    expect(within(status).getByRole('link', { name: 'My mail' })).toHaveAttribute('href', '/my-mail')
  })

  it('carries the choice a report was run with, and covers what that choice takes', async () => {
    answerReports(() => result({ info: reportListed('well-test-detail'), dates: 0, from: null, to: null, filtersText: "Each well's most recent test" }))
    const added: Record<string, unknown>[] = []
    server.use(
      http.post('*/api/app/my-mail', async ({ request }) => {
        added.push((await request.json()) as Record<string, unknown>)
        return HttpResponse.json({ id: 'mail-new', what: 'Well test detail' })
      }),
    )
    show('well-test-detail', '?option=latest&run=1')

    await userEvent.click(await screen.findByRole('button', { name: 'Mail me this' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Mail me Well test detail' }))
    expect(dialog.getByText('As things stand when it is sent.')).toBeInTheDocument()
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(added).toEqual([{ kind: 1, reportKey: 'well-test-detail', option: 'latest', frequency: 0, hour: 6, days: 31, skipEmpty: false }]))
  })

  it('does not offer mail on the host side', async () => {
    answerReports()
    renderWithProviders(<ReportPage />, { ...canReport, route: '/reports/daily-production?run=1' })

    await screen.findByRole('button', { name: 'Download Excel' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Print' })).toBeEnabled())
    expect(screen.queryByRole('button', { name: 'Mail me this' })).not.toBeInTheDocument()
  })
})

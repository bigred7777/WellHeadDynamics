import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { WellDay, WellHistory, WellProduction } from '@/features/production/api'
import { historyPoint, wellDay, wellHistory, wellMonth, wellProduction } from '@/features/production/testData'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ProductionTab } from './ProductionTab'

const granted = { grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Production': true }, route: '/wells/well-1/production' }
const cells = (row: HTMLElement) => within(row).getAllByRole('cell').map((x) => x.textContent)

function answer(data: WellProduction = wellProduction(), days: WellDay[] = [], history: WellHistory = wellHistory()) {
  const asked: string[] = []
  server.use(
    http.get('*/api/app/production/well-1/for-well', () => HttpResponse.json(data)),
    http.get('*/api/app/production/well-1/well-history', () => HttpResponse.json(history)),
    http.get('*/api/app/production/well-1/well-month', ({ request }) => {
      asked.push(new URL(request.url).searchParams.get('Month')!)
      return HttpResponse.json({ items: days })
    }),
  )
  return asked
}

describe('ProductionTab', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-08T15:00:00Z'))
  })
  afterEach(() => vi.useRealTimers())

  it('lists months newest first with what was allocated and how many days that covers', async () => {
    const asked = answer()
    renderWithProviders(<ProductionTab />, granted)

    const rows = within(await screen.findByRole('region', { name: 'By month' })).getAllByRole('row')
    expect(within(rows[0]).getAllByRole('columnheader').map((x) => x.textContent)).toEqual([
      'Month', 'Battery', 'Oil (bbl)', 'Water (bbl)', 'Gas (MCF)', 'Days allocated', 'Days producing',
    ])
    // A month with days that could not be allocated says how many days its totals cover.
    expect(cells(rows[1])).toEqual(['December 2026', 'Mesa Verde Central', '31.84', '98.20', '66', '6 of 8', '8'])
    expect(within(rows[1]).getByText('6 of 8')).toHaveClass('text-amber-700')
    expect(cells(rows[2])).toEqual(['November 2026', 'Mesa Verde Central', '158.10', '481.25', '322', '30 of 30', '30'])
    expect(within(rows[2]).getByText('30 of 30')).not.toHaveClass('text-amber-700')
    expect(cells(rows[4])).toEqual(['September 2026', 'Cottonwood North, then Mesa Verde Central', '161.90', '502.77', '331', '21 of 21', '21'])
    // No month is opened until asked for.
    expect(asked).toEqual([])
  })

  it('opens a month into its days, with the test used, the share and why a day was not allocated', async () => {
    const asked = answer(wellProduction(), [
      wellDay('2026-12-08', { hoursDown: 5.5 }),
      wellDay('2026-12-04', { oil: null, water: null, gas: null, oilShare: null, oilStatus: 3, waterStatus: 3, gasStatus: 3 }),
      wellDay('2026-12-03', { oil: 0, water: 0, gas: 0, oilShare: 0, isProducing: false }),
      wellDay('2026-12-02', { batteryName: 'Cottonwood North', testDate: null, testOilRate: null, testWaterRate: null, testGasRate: null, oilShare: 1, oil: 9 }),
    ])
    renderWithProviders(<ProductionTab />, granted)

    await userEvent.click(await screen.findByRole('button', { name: 'December 2026' }))
    const table = await screen.findByRole('table', { name: 'Days of December 2026' })
    expect(asked).toEqual(['2026-12'])
    const rows = within(table).getAllByRole('row')
    expect(within(rows[0]).getAllByRole('columnheader').map((x) => x.textContent)).toEqual(['Day', 'Battery', 'Oil', 'Water', 'Gas', 'Down (h)', 'Test used', 'Share of oil'])
    expect(cells(rows[1])).toEqual(['Dec 8', 'Mesa Verde Central', '5.21', '16.10', '11', '5.5', 'Nov 21 · 5.10 / 15.30 / 10', '11.9%'])
    expect(cells(rows[2])).toEqual(['Dec 4', 'Mesa Verde Central', 'Not allocated: a well has no test', '', 'Nov 21 · 5.10 / 15.30 / 10', '—'])
    expect(cells(rows[3])).toEqual(['Dec 3', 'Mesa Verde Central', '0.00', '0.00', '0', '', 'Nov 21 · 5.10 / 15.30 / 10', 'not producing'])
    expect(cells(rows[4])).toEqual(['Dec 2', 'Cottonwood North', '9.00', '16.10', '11', '', 'none', '100.0%'])
    expect(screen.getByRole('button', { name: 'December 2026' })).toHaveAttribute('aria-expanded', 'true')

    // Opening another closes this one; clicking again closes it.
    await userEvent.click(screen.getByRole('button', { name: 'November 2026' }))
    await waitFor(() => expect(asked).toEqual(['2026-12', '2026-11']))
    expect(screen.queryByRole('table', { name: 'Days of December 2026' })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'November 2026' }))
    await waitFor(() => expect(screen.queryByRole('table', { name: /Days of/ })).not.toBeInTheDocument())
  })

  it('shows completions separately when the well has more than one', async () => {
    answer(
      wellProduction({
        completions: [
          { completionId: 'comp-1', name: 'Mesa Verde Unit # 1 · Lower zone' },
          { completionId: 'comp-2', name: 'Mesa Verde Unit # 1 · Upper zone' },
        ],
        months: [wellMonth('2026-12', { oil: 30, water: 10, gas: 5 }), wellMonth('2026-12', { completionId: 'comp-2', oil: 12.5, water: 1, gas: 2, days: 8, daysAllocated: 8, daysProducing: 8 })],
      }),
      [wellDay('2026-12-08'), wellDay('2026-12-08', { completionId: 'comp-2', oil: 2.5 })],
      wellHistory({ points: [historyPoint('2026-12-08', { oil: 4 }), historyPoint('2026-12-08', { completionId: 'comp-2', oil: 2.5 })] }),
    )
    renderWithProviders(<ProductionTab />, granted)

    const rows = within(await screen.findByRole('region', { name: 'By month' })).getAllByRole('row')
    expect(within(rows[0]).getAllByRole('columnheader').map((x) => x.textContent).slice(0, 3)).toEqual(['Month', 'Completion', 'Battery'])
    expect(cells(rows[1]).slice(0, 4)).toEqual(['December 2026', 'Lower zone', 'Mesa Verde Central', '30.00'])
    expect(cells(rows[2]).slice(0, 4)).toEqual(['', 'Upper zone', 'Mesa Verde Central', '12.50'])
    // The graph adds the completions up: the well made 6.5 that day.
    expect(await screen.findByRole('img', { name: /Oil, bbl\/d: latest 6\.5 on Dec 8, 2026/ })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'December 2026' }))
    const days = within(await screen.findByRole('table', { name: 'Days of December 2026' })).getAllByRole('row')
    expect(cells(days[1]).slice(0, 3)).toEqual(['Dec 8', 'Lower zone', 'Mesa Verde Central'])
    expect(cells(days[2]).slice(0, 3)).toEqual(['', 'Upper zone', 'Mesa Verde Central'])
  })

  it('has the production history above the months', async () => {
    answer()
    renderWithProviders(<ProductionTab />, granted)

    const history = await screen.findByRole('region', { name: 'Production history' })
    expect(await within(history).findByRole('img', { name: /^Production history, Sep 10, 2026 to Dec 8, 2026/ })).toBeInTheDocument()
    expect(history.compareDocumentPosition(screen.getByRole('region', { name: 'By month' })) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('says when the well has no production yet', async () => {
    answer(wellProduction({ months: [] }))
    renderWithProviders(<ProductionTab />, granted)
    expect(await screen.findByText(/Nothing has been allocated to this well yet\./)).toBeInTheDocument()
    expect(screen.queryByRole('img')).not.toBeInTheDocument()
  })

  it('shows a failure to open a month beside it', async () => {
    answer()
    server.use(http.get('*/api/app/production/well-1/well-month', () => HttpResponse.json({ error: { message: 'The server is busy.' } }, { status: 500 })))
    renderWithProviders(<ProductionTab />, granted)
    await userEvent.click(await screen.findByRole('button', { name: 'November 2026' }))
    expect(await screen.findByText('The server is busy.')).toBeInTheDocument()
  })

  describe('Net and targets', () => {
    const net = { netOil: 133.98, netWater: 498.6, netGas: 278.85, oilTarget: 165, netOilTarget: 136.13, oilDifference: -2.6, oilPercent: 98.4, netOilDifference: -2.15, netOilPercent: 98.4, daysWithoutTarget: 0 }
    const withNet = (overrides: Partial<WellProduction> = {}) =>
      wellProduction({
        completions: [{ completionId: 'comp-1', name: 'Mesa Verde Unit # 5', workingInterest: 1, netOilInterest: 0.825, netGasInterest: 0.825, missingInterests: null, hasTargets: true }],
        months: [
          wellMonth('2026-11', { oil: 162.4, water: 498.6, gas: 338, ...net }),
          wellMonth('2026-09', { oil: 171.6, water: 511.9, gas: 352, netOil: 141.57, netWater: 511.9, netGas: 290.4, oilTarget: 165, netOilTarget: 136.13, oilDifference: 6.6, oilPercent: 104, netOilDifference: 5.44, netOilPercent: 104, daysWithoutTarget: 3 }),
          wellMonth('2026-08', { oil: 168.5, water: 520.44, gas: 345, netOil: 139.01, netWater: 520.44, netGas: 284.63, oilTarget: null, netOilTarget: null, oilDifference: null, oilPercent: null, netOilDifference: null, netOilPercent: null }),
        ],
        ...overrides,
      })
    const targets = () => server.use(http.get('*/api/app/targets/well-1/for-well', () => HttpResponse.json({ items: [] })))
    const headers = (region: HTMLElement) => within(within(region).getAllByRole('row')[0]).getAllByRole('columnheader').map((x) => x.textContent)

    it('says when the interests changed within the months shown', async () => {
      const base = withNet()
      answer({ ...base, completions: [{ ...base.completions[0], interestChangedOn: '2026-09-01' }] })
      targets()
      renderWithProviders(<ProductionTab />, granted)
      await screen.findByRole('region', { name: 'By month' })
      await userEvent.click(screen.getByRole('button', { name: 'Net' }))
      expect(screen.getByText("These are today's interests. They changed on Sep 1, 2026; each day's net uses the interests in force that day.")).toBeInTheDocument()
    })

    it('is gross until Net is chosen, and then shows net volumes, the interests used and the net target', async () => {
      answer(withNet())
      targets()
      const { router } = renderWithProviders(<ProductionTab />, granted)

      const region = await screen.findByRole('region', { name: 'By month' })
      expect(screen.getByRole('button', { name: 'Gross' })).toHaveAttribute('aria-pressed', 'true')
      expect(headers(region)).toEqual(['Month', 'Battery', 'Oil (bbl)', 'Water (bbl)', 'Gas (MCF)', 'Days allocated', 'Days producing', 'Oil target', 'Against target'])
      let rows = within(region).getAllByRole('row')
      expect(cells(rows[1])).toEqual(['November 2026', 'Mesa Verde Central', '162.40', '498.60', '338', '30 of 30', '30', '165.00', '−2.60 · 98.4%'])
      expect(screen.queryByText(/^Net at/)).not.toBeInTheDocument()

      await userEvent.click(screen.getByRole('button', { name: 'Net' }))
      expect(router.state.location.search).toEqual({ view: 'net' })
      expect(screen.getByText('Net at 82.5% of oil, 82.5% of gas and 100% of water (the working interest).')).toBeInTheDocument()
      expect(headers(region)).toEqual(['Month', 'Battery', 'Net oil (bbl)', 'Net water (bbl)', 'Net gas (MCF)', 'Days allocated', 'Days producing', 'Net oil target', 'Against target'])
      rows = within(region).getAllByRole('row')
      expect(cells(rows[1])).toEqual(['November 2026', 'Mesa Verde Central', '133.98', '498.60', '278.85', '30 of 30', '30', '136.13', '−2.15 · 98.4%'])
      expect(within(rows[1]).getByText('−2.15 · 98.4%')).toHaveClass('text-red-700')
      // Over target is green; days in the month that had no target are said; a month with no target is blank.
      expect(cells(rows[2]).slice(7)).toEqual(['136.13', '+5.44 · 104.0%3 days had no target'])
      expect(within(rows[2]).getByText('+5.44 · 104.0%')).toHaveClass('text-emerald-700')
      expect(cells(rows[3]).slice(7)).toEqual(['', ''])
      // The graph follows the switch.
      expect(screen.getByRole('img', { name: /^Net production history.*Net oil, bbl\/d: latest 4\.4/ })).toBeInTheDocument()

      await userEvent.click(screen.getByRole('button', { name: 'Gross' }))
      expect(router.state.location.search).toEqual({})
    })

    it('opens in Net from a link, with the days of a month net too', async () => {
      answer(withNet(), [wellDay('2026-11-30', { oil: 5.4, water: 16.6, gas: 11, netOil: 4.455, netWater: 16.6, netGas: 9.075 })])
      targets()
      renderWithProviders(<ProductionTab />, { ...granted, route: '/wells/well-1/production?view=net' })

      await userEvent.click(await screen.findByRole('button', { name: 'November 2026' }))
      const days = await screen.findByRole('table', { name: 'Days of November 2026' })
      expect(within(days).getAllByRole('columnheader').map((x) => x.textContent).slice(2, 5)).toEqual(['Net oil', 'Net water', 'Net gas'])
      expect(cells(within(days).getAllByRole('row')[1]).slice(2, 5)).toEqual(['4.46', '16.60', '9.08'])
    })

    it('never shows gross under a net heading: a missing interest is blank and is said', async () => {
      answer(withNet({
        completions: [{ completionId: 'comp-1', name: 'Mesa Verde Unit # 5', workingInterest: 1, netOilInterest: null, netGasInterest: null, missingInterests: 'net oil and net gas', hasTargets: false }],
        months: [wellMonth('2026-11', { oil: 162.4, water: 498.6, gas: 338, netOil: null, netWater: 498.6, netGas: null })],
      }))
      targets()
      renderWithProviders(<ProductionTab />, { ...granted, route: '/wells/well-1/production?view=net' })

      const region = await screen.findByRole('region', { name: 'By month' })
      expect(screen.getByRole('alert')).toHaveTextContent('No net oil and net gas interest is entered for this well, so those net volumes are blank. Interests are entered on the Overview.')
      expect(cells(within(region).getAllByRole('row')[1])).toEqual(['November 2026', 'Mesa Verde Central', '—', '498.60', '—', '30 of 30', '30'])
      expect(region).not.toHaveTextContent('162.40')
      // No target columns when no month has a target.
      expect(headers(region)).toHaveLength(7)
    })
  })
})

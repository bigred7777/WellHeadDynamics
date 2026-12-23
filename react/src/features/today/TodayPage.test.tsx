import { screen, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { Home } from '@/routes/Home'
import { cards, seesAll, tenant, today } from './testData'

function answer(data = today()) {
  server.use(http.get('*/api/app/today', () => HttpResponse.json(data)))
}

const card = (title: string) => screen.getByRole('region', { name: title })
const rows = (title: string) => within(card(title)).queryAllByRole('listitem').map((x) => x.textContent)
const href = (element: HTMLElement) => element.getAttribute('href')

describe('Today', () => {
  it('is the home page of a tenant: what needs a look, in six cards', async () => {
    answer()
    renderWithProviders(<Home />, { ...tenant, ...seesAll })

    expect(await screen.findByRole('heading', { level: 1, name: 'Today' })).toBeInTheDocument()
    expect(screen.getByText('Wednesday, December 23, 2026 · worked out at 6:42 AM CST · 13 things across 212 wells')).toBeInTheDocument()
    expect(screen.getAllByRole('region').map((x) => x.getAttribute('aria-label'))).toEqual([
      'Down now', 'No gauge yesterday', 'Well tests overdue', 'Under target', 'Pumping units due', 'Failed again',
    ])

    // The count is of everything; the lines are the first five.
    expect(within(card('Down now')).getByText('6')).toBeInTheDocument()
    expect(rows('Down now')).toEqual([
      'Mesa Verde Unit # 5 · Rod partover 7 days12.4 days',
      'Juniper Flat # 3 · Tubing leakover 7 days8.0 days',
      'Cottonwood Draw # 12 · Stuck pump3.5 days',
      'Sagebrush State # 7 · Electrical1.2 days',
      'Mesa Verde Unit # 11 · Flowline leak0.4 days',
    ])
    expect(within(card('Down now')).getByText('and 1 more')).toBeInTheDocument()
    // Three tanks and meters on two batteries, both shown: the count is of things, "more" is of lines.
    expect(within(card('No gauge yesterday')).getByText('3')).toBeInTheDocument()
    expect(within(card('No gauge yesterday')).queryByText(/more$/)).not.toBeInTheDocument()
    expect(within(card('Under target')).queryByText(/more$/)).not.toBeInTheDocument()

    // Each card says what it counts, with the tenant's limits and the day in it.
    expect(within(card('Down now')).getByText('Wells that are down, longest first.')).toBeInTheDocument()
    expect(within(card('No gauge yesterday')).getByText('Tanks and meters in use with no entry for Dec 22.')).toBeInTheDocument()
    expect(within(card('Well tests overdue')).getByText('Producing wells not tested in 90 days, or never.')).toBeInTheDocument()
    expect(within(card('Under target')).getByText('Oil over the last seven days more than 20% below target.')).toBeInTheDocument()
    expect(within(card('Pumping units due')).getByText('Units due an inspection, most overdue first.')).toBeInTheDocument()
    expect(within(card('Failed again')).getByText('Wells that failed in the last 30 days within 90 days of the time before.')).toBeInTheDocument()
  })

  it('says so when a card has nothing in it, and offers no way on from it', async () => {
    answer()
    renderWithProviders(<Home />, { ...tenant, ...seesAll })

    await screen.findByRole('heading', { level: 1, name: 'Today' })
    expect(within(card('Failed again')).getByText('0')).toBeInTheDocument()
    expect(within(card('Failed again')).getByText('Nothing to show.')).toBeInTheDocument()
    expect(within(card('Failed again')).queryByRole('link')).not.toBeInTheDocument()
    expect(rows('Failed again')).toEqual([])
  })

  it('leads from a line to its well or battery, and from a card to the full list', async () => {
    answer()
    renderWithProviders(<Home />, { ...tenant, ...seesAll })

    await screen.findByRole('heading', { level: 1, name: 'Today' })
    expect(href(within(card('Down now')).getByRole('link', { name: 'Mesa Verde Unit # 5' }))).toBe('/wells/w5')
    expect(href(within(card('No gauge yesterday')).getByRole('link', { name: 'Mesa Verde Central' }))).toBe('/gauging/b1/2026-12-22')
    expect(href(within(card('Down now')).getByRole('link', { name: 'See all events' }))).toBe('/events')
    expect(href(within(card('No gauge yesterday')).getByRole('link', { name: 'Missing gauges report' }))).toBe('/reports/missing-gauges?from=2026-12-22&to=2026-12-22&run=1')
    expect(href(within(card('Well tests overdue')).getByRole('link', { name: 'Well tests' }))).toBe('/gauging/tests')
    expect(href(within(card('Under target')).getByRole('link', { name: 'Production against target report' }))).toBe(
      '/reports/production-against-target?from=2026-12-16&to=2026-12-22&option=gross&run=1',
    )
    expect(href(within(card('Pumping units due')).getByRole('link', { name: 'Pumping units due report' }))).toBe('/reports/pumping-units-due?to=2026-12-23&run=1')
  })

  it('offers no report to someone who may not run reports', async () => {
    answer(today({ mayRunReports: false }))
    renderWithProviders(<Home />, { ...tenant, grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Gauging': true } })

    await screen.findByRole('heading', { level: 1, name: 'Today' })
    expect(screen.queryByRole('link', { name: /report$/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'See all events' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Well tests' })).toBeInTheDocument()
  })

  it('draws only the cards it is sent, and counts one thing and one well as one', async () => {
    answer(today({ wells: 1, things: 1, cards: [{ ...cards['down-now'], count: 1, more: 0, lines: cards['down-now'].lines.slice(2, 3) }, cards['failed-again']] }))
    renderWithProviders(<Home />, { ...tenant, grantedPolicies: { 'WellStrap.Wells': true } })

    expect(await screen.findByText('Wednesday, December 23, 2026 · worked out at 6:42 AM CST · 1 thing across 1 well')).toBeInTheDocument()
    expect(screen.getAllByRole('region').map((x) => x.getAttribute('aria-label'))).toEqual(['Down now', 'Failed again'])
    expect(rows('Down now')).toEqual(['Cottonwood Draw # 12 · Stuck pump3.5 days'])
    expect(within(card('Down now')).queryByText(/more$/)).not.toBeInTheDocument()
  })

  it('keeps the welcome for someone with no cards, and for the host side', async () => {
    answer(today({ cards: [], things: 0, wells: 0 }))
    const first = renderWithProviders(<Home />, { ...tenant, grantedPolicies: { 'AbpIdentity.Users': true } })
    expect(await screen.findByRole('heading', { level: 1, name: 'Welcome, admin' })).toBeInTheDocument()
    expect(screen.getByText('Use the navigation above to manage your organization.')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Today' })).not.toBeInTheDocument()
    first.unmount()

    let asked = false
    server.use(http.get('*/api/app/today', () => ((asked = true), HttpResponse.json(today()))))
    renderWithProviders(<Home />, { grantedPolicies: { 'WellStrap.Tenants': true } })
    expect(await screen.findByRole('heading', { level: 1, name: 'Welcome, admin' })).toBeInTheDocument()
    expect(screen.getByText('You are on the host side. Use the navigation above to manage tenants.')).toBeInTheDocument()
    expect(asked).toBe(false)
  })

  it('says what went wrong when it cannot be worked out', async () => {
    server.use(http.get('*/api/app/today', () => HttpResponse.json({ error: { message: 'The database is busy.' } }, { status: 500 })))
    renderWithProviders(<Home />, { ...tenant, ...seesAll })

    expect(await screen.findByRole('alert')).toHaveTextContent('The database is busy.')
  })
})

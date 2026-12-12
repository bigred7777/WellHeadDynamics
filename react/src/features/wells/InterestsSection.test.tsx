import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import type { Completion } from './api'
import { todayIso } from './format'
import { InterestsSection } from './InterestsSection'
import { canEdit, completion, entry, interest, overview, viewOnly } from './testData'

const first = interest('in-1', '2024-03-02', { workingInterest: 0.875, netOilInterest: 0.7175, netGasInterest: 0.7175 })
const second = interest('in-2', '2026-09-01', { workingInterest: 0.75, netOilInterest: 0.615, netGasInterest: null, comments: 'Farmout.' })

/** A completion that went from 87.5% to 75% on Sep 1, 2026. */
const changed = (overrides: object = {}) =>
  completion(1, [entry('e1', '2024-03-02')], {
    workingInterest: 0.75, netOilInterest: 0.615, netGasInterest: null, interests: [second, first], interestsSince: '2026-09-01', ...overrides,
  }) as unknown as Completion

function answer(respond?: () => Response) {
  const sent: { method: string; url: string; body: unknown }[] = []
  const record = async ({ request }: { request: Request }) => {
    const url = new URL(request.url)
    sent.push({ method: request.method, url: url.pathname + url.search, body: request.method === 'DELETE' ? null : await request.json() })
    return respond ? respond() : HttpResponse.json(overview())
  }
  server.use(
    http.post('*/api/app/wells/well-1/record-interest/:completionId', record),
    http.post('*/api/app/wells/well-1/correct-interest', record),
    http.delete('*/api/app/wells/well-1/interest', record),
  )
  return sent
}

const show = (c: Completion, who: { grantedPolicies: Record<string, boolean> } = canEdit) => renderWithProviders(<InterestsSection wellId="well-1" completion={c} />, who)

describe('InterestsSection', () => {
  it('shows the interests in force, since when, and the history newest first', async () => {
    show(changed(), viewOnly)

    const section = await screen.findByRole('region', { name: 'Interests' })
    expect(within(section).getByText('Working interest').nextSibling).toHaveTextContent('75%')
    expect(within(section).getByText('Net oil interest').nextSibling).toHaveTextContent('61.5%')
    expect(within(section).getByText('Net gas interest').nextSibling).toHaveTextContent('')
    expect(within(section).getByText('Since').nextSibling).toHaveTextContent('Sep 1, 2026')

    const rows = within(section).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell').map((x) => x.textContent))
    expect(rows).toEqual([
      ['Sep 1, 2026', '75%', '61.5%', '', 'Farmout.'],
      ['Mar 2, 2024', '87.5%', '71.75%', '71.75%', ''],
    ])
    expect(within(section).getByText(/Each day's net volume uses the interests in force that day/)).toBeInTheDocument()

    // Nothing to change them with for someone who may only look.
    expect(within(section).queryByRole('button')).not.toBeInTheDocument()
    expect(within(section).queryByRole('columnheader', { name: 'Actions' })).not.toBeInTheDocument()
  })

  it('says so when there are none', async () => {
    show(changed({ interests: [], interestsSince: null, workingInterest: null, netOilInterest: null }))

    const section = await screen.findByRole('region', { name: 'Interests' })
    expect(within(section).getByText('No interests entered.')).toBeInTheDocument()
    expect(within(section).queryByRole('table')).not.toBeInTheDocument()
    expect(await within(section).findByRole('button', { name: 'Record a change of interest' })).toBeInTheDocument()
  })

  it('records a change, sending fractions and blanks as null', async () => {
    const sent = answer()
    show(changed())

    await userEvent.click(await screen.findByRole('button', { name: 'Record a change of interest' }))
    const dialog = await screen.findByRole('dialog', { name: 'Record a change of interest' })
    const from = within(dialog).getByLabelText('From')
    expect(from).toHaveValue(todayIso())
    expect(from).toHaveAttribute('max', todayIso())
    // It starts from the interests in force, since a change usually moves one of them.
    expect(within(dialog).getByLabelText('Working interest (0 to 1)')).toHaveValue(0.75)
    expect(within(dialog).getByLabelText('Net gas interest (0 to 1)')).toHaveValue(null)

    await userEvent.clear(within(dialog).getByLabelText('Working interest (0 to 1)'))
    await userEvent.type(within(dialog).getByLabelText('Working interest (0 to 1)'), '0.5')
    await userEvent.clear(within(dialog).getByLabelText('Net oil interest (0 to 1)'))
    await userEvent.type(within(dialog).getByLabelText('Comments'), ' Sold half. ')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent).toEqual([
      {
        method: 'POST', url: '/api/app/wells/well-1/record-interest/comp-1',
        body: { effectiveDate: todayIso(), workingInterest: 0.5, netOilInterest: null, netGasInterest: null, comments: 'Sold half.' },
      },
    ])
  })

  it('corrects an entry, date and all', async () => {
    const sent = answer()
    show(changed())

    await userEvent.click(await screen.findByRole('button', { name: 'Correct the interests from Mar 2, 2024' }))
    const dialog = await screen.findByRole('dialog', { name: 'Correct the entry from Mar 2, 2024' })
    expect(within(dialog).getByLabelText('From')).toHaveValue('2024-03-02')
    expect(within(dialog).getByLabelText('Net oil interest (0 to 1)')).toHaveValue(0.7175)
    await userEvent.clear(within(dialog).getByLabelText('From'))
    await userEvent.type(within(dialog).getByLabelText('From'), '2024-04-01')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toEqual({
      method: 'POST', url: '/api/app/wells/well-1/correct-interest?completionId=comp-1&entryId=in-1',
      body: { effectiveDate: '2024-04-01', workingInterest: 0.875, netOilInterest: 0.7175, netGasInterest: 0.7175, comments: null },
    })
  })

  it('says what a date in closed days will move, and only then', async () => {
    answer()
    show(changed({ closedThrough: '2026-10-31', closedBatteryName: 'Mesa Verde Central' }))

    await userEvent.click(await screen.findByRole('button', { name: 'Record a change of interest' }))
    const dialog = await screen.findByRole('dialog')
    // Today is after the closed days: nothing to say.
    expect(within(dialog).queryByRole('note')).not.toBeInTheDocument()

    await userEvent.clear(within(dialog).getByLabelText('From'))
    await userEvent.type(within(dialog).getByLabelText('From'), '2026-09-15')
    expect(within(dialog).getByRole('note')).toHaveTextContent(
      'Gauging at Mesa Verde Central is closed through Oct 31, 2026. Net figures for the closed days from Sep 15, 2026 will change. Gross figures will not.',
    )

    await userEvent.clear(within(dialog).getByLabelText('From'))
    await userEvent.type(within(dialog).getByLabelText('From'), '2026-11-01')
    expect(within(dialog).queryByRole('note')).not.toBeInTheDocument()
  })

  it('shows a refusal in words and keeps the dialog open', async () => {
    answer(() =>
      HttpResponse.json(
        { error: { code: 'WellStrap:Completions:InterestDuplicateDate', message: 'There is already an entry of interests with this date.' } },
        { status: 403 },
      ),
    )
    show(changed())

    await userEvent.click(await screen.findByRole('button', { name: 'Record a change of interest' }))
    const dialog = await screen.findByRole('dialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await within(dialog).findByText('There is already an entry of interests with this date.')).toBeInTheDocument()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('asks before deleting an entry', async () => {
    const sent = answer()
    show(changed())

    await userEvent.click(await screen.findByRole('button', { name: 'Delete the interests from Sep 1, 2026' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete the interests from Sep 1, 2026?' })
    expect(dialog).toHaveTextContent('Net figures from that day will use the entry before it.')
    expect(sent).toHaveLength(0)
    await userEvent.click(within(dialog).getByRole('button', { name: 'Delete entry' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent).toEqual([{ method: 'DELETE', url: '/api/app/wells/well-1/interest?completionId=comp-1&entryId=in-2', body: null }])
  })

  it('leaves a cancelled dialog without sending anything', async () => {
    const sent = answer()
    show(changed())
    await userEvent.click(await screen.findByRole('button', { name: 'Record a change of interest' }))
    await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(sent).toHaveLength(0)
  })
})

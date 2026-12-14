import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ChangeStatusDialog } from './ChangeStatusDialog'
import { todayIso } from './format'
import { completion, entry, overview, statusOnly } from './testData'

const status = (id: string, name: string, overrides: object = {}) => ({
  id, code: id.toUpperCase(), name, isActive: true, sortOrder: 0, isProducing: false, includeInAllocation: false,
  injectionReportingRequired: false, statusOnlyMaySet: true, ...overrides,
})

/** Active is where the well stands; Plugged is closed to status-only users; Retired is no longer in use. */
const statuses = [
  status('st-a', 'Active'),
  status('st-si', 'Shut-in'),
  status('st-ta', 'Temporarily abandoned'),
  status('st-pa', 'Plugged', { statusOnlyMaySet: false }),
  status('st-old', 'Retired', { isActive: false }),
]

function answer(respond?: () => Response) {
  const sent: { url: string; body: unknown }[] = []
  server.use(
    http.get('*/api/app/lists/statuses', () => HttpResponse.json({ items: statuses })),
    http.post('*/api/app/wells/well-1/change-status/:completionId', async ({ request }) => {
      sent.push({ url: new URL(request.url).pathname, body: await request.json() })
      return respond ? respond() : HttpResponse.json(overview())
    }),
  )
  return sent
}

const theCompletion = completion(1, [entry('e1', '2024-03-02')]) as never

describe('ChangeStatusDialog', () => {
  it('asks for a date, a status and a comment, and offers only the statuses open to a status-only user', async () => {
    answer()
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="Arroyo State # 14H" completion={theCompletion} onClose={() => {}} />, statusOnly)

    const dialog = await screen.findByRole('dialog', { name: 'Change status · Arroyo State # 14H' })
    expect(within(dialog).getByLabelText('From')).toHaveValue(todayIso())
    expect(within(dialog).getByLabelText('From')).toHaveAttribute('max', todayIso())
    await within(dialog).findByRole('option', { name: 'Shut-in' })
    // Not the status it is in, not one closed to status-only users, not one out of use.
    expect(within(within(dialog).getByLabelText('Status')).getAllByRole('option').map((x) => x.textContent)).toEqual([
      'Choose a status', 'Shut-in', 'Temporarily abandoned',
    ])
    expect(within(dialog).getByLabelText('Comments')).toHaveValue('')
    // Nothing about the battery, the route or the people.
    for (const label of ['Battery', 'Route', 'Foreman', 'Class', 'Lift type']) {
      expect(within(dialog).queryByLabelText(label)).not.toBeInTheDocument()
    }
  })

  it('offers every active status to someone who may edit wells', async () => {
    answer()
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="W" completion={theCompletion} onClose={() => {}} />, {
      grantedPolicies: { 'WellStrap.Wells': true, 'WellStrap.Wells.Edit': true },
    })
    expect(await screen.findByRole('option', { name: 'Plugged' })).toBeInTheDocument()
    expect(screen.queryByRole('option', { name: 'Retired' })).not.toBeInTheDocument()
  })

  it('sends the date, the status and the comment, and nothing else', async () => {
    const sent = answer()
    const onClose = vi.fn()
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="W" completion={theCompletion} onClose={onClose} />, statusOnly)

    const dialog = await screen.findByRole('dialog')
    await userEvent.selectOptions(await within(dialog).findByLabelText('Status'), 'Shut-in')
    await userEvent.type(within(dialog).getByLabelText('Comments'), 'Waiting on a pulling unit.')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Change status' }))

    await waitFor(() => expect(onClose).toHaveBeenCalled())
    expect(sent).toEqual([
      { url: '/api/app/wells/well-1/change-status/comp-1', body: { effectiveDate: todayIso(), statusId: 'st-si', comments: 'Waiting on a pulling unit.' } },
    ])
  })

  it('sends no comment as null, and needs a status', async () => {
    const sent = answer()
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="W" completion={theCompletion} onClose={() => {}} />, statusOnly)

    const dialog = await screen.findByRole('dialog')
    await within(dialog).findByRole('option', { name: 'Shut-in' })
    expect(within(dialog).getByLabelText('Status')).toBeRequired()
    await userEvent.selectOptions(within(dialog).getByLabelText('Status'), 'Temporarily abandoned')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Change status' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).toEqual({ effectiveDate: todayIso(), statusId: 'st-ta', comments: null })
  })

  it('shows a refusal in words and stays open', async () => {
    answer(() =>
      HttpResponse.json(
        { error: { code: 'WellStrap:Completions:DuplicateEffectiveDate', message: 'There is already an entry with this effective date.' } },
        { status: 403 },
      ),
    )
    const onClose = vi.fn()
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="W" completion={theCompletion} onClose={onClose} />, statusOnly)

    const dialog = await screen.findByRole('dialog')
    await userEvent.selectOptions(await within(dialog).findByLabelText('Status'), 'Shut-in')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Change status' }))

    expect(await within(dialog).findByText('There is already an entry with this effective date.')).toBeInTheDocument()
    expect(onClose).not.toHaveBeenCalled()
  })

  it('asks before a change of status that takes the well out of the user\'s own access, and sends it again saying so', async () => {
    const sent = answer()
    let refused = 0
    server.use(
      http.post('*/api/app/wells/well-1/change-status/:completionId', async ({ request }) => {
        const body = (await request.json()) as { confirmLeavesAccess?: boolean }
        sent.push({ url: new URL(request.url).pathname, body })
        if (body.confirmLeavesAccess) {
          return HttpResponse.json(overview())
        }

        refused++
        return HttpResponse.json(
          { error: { code: 'WellStrap:Access:WouldLeaveYourAccess', message: 'After this change the well will no longer be in your access.' } },
          { status: 403 },
        )
      }),
    )
    renderWithProviders(<ChangeStatusDialog wellId="well-1" wellName="Arroyo State # 14H" completion={theCompletion} onClose={() => {}} />, statusOnly)
    const dialog = await screen.findByRole('dialog', { name: 'Change status · Arroyo State # 14H' })
    await within(dialog).findByRole('option', { name: 'Shut-in' })
    await userEvent.selectOptions(within(dialog).getByLabelText('Status'), 'Shut-in')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Change status' }))

    const ask = await screen.findByRole('dialog', { name: 'The well will leave your access' })
    expect(ask).toHaveTextContent('After this change Arroyo State # 14H will no longer be in your access.')
    expect(refused).toBe(1)
    await userEvent.click(within(ask).getByRole('button', { name: 'Save and leave' }))
    await waitFor(() => expect(sent).toHaveLength(2))
    expect(sent[1].body).toMatchObject({ statusId: 'st-si', confirmLeavesAccess: true })
  })
})

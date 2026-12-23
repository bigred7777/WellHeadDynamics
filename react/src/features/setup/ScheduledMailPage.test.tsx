import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { ScheduledMailAdmin } from '@/features/my-mail/api'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { ScheduledMailPage } from './ScheduledMailPage'
import { SetupLayout } from './SetupLayout'
import { setupGranted } from './testData'

const admin = (overrides: Partial<ScheduledMailAdmin> = {}): ScheduledMailAdmin => ({
  isOn: true,
  mailIsSetUp: true,
  everyone: [
    { id: 'm1', userName: 'R. Castillo', userIsActive: true, what: 'Today', whenText: 'Weekdays at 6:00 AM', lastText: 'Dec 23 · Sent' },
    { id: 'm2', userName: 'R. Castillo', userIsActive: true, what: 'Failures', whenText: 'Weekly, Monday at 6:00 AM', lastText: null },
    { id: 'm3', userName: 'M. Tanaka', userIsActive: false, what: 'Daily production', whenText: 'Every day at 6:00 AM', lastText: 'Dec 2 · Not sent: The account it belongs to is not active.' },
  ],
  ...overrides,
})

function answer(start = admin()) {
  let now = start
  const set: boolean[] = []
  const stopped: string[] = []
  server.use(
    http.get('*/api/app/scheduled-mail-admin', () => HttpResponse.json(now)),
    http.post('*/api/app/scheduled-mail-admin/set', async ({ request }) => {
      const body = (await request.json()) as { on: boolean }
      set.push(body.on)
      now = { ...now, isOn: body.on }
      return HttpResponse.json(now)
    }),
    http.post('*/api/app/scheduled-mail-admin/:id/stop', ({ params }) => {
      stopped.push(String(params.id))
      now = { ...now, everyone: now.everyone.filter((x) => x.id !== params.id) }
      return new HttpResponse(null, { status: 204 })
    }),
  )
  return { set, stopped }
}

describe('ScheduledMailPage', () => {
  it('is one of the setup pages', async () => {
    renderWithProviders(<SetupLayout />, setupGranted)

    expect(await screen.findByRole('link', { name: 'Scheduled mail' })).toHaveAttribute('href', '/setup/scheduled-mail')
  })

  it('lists what everyone has scheduled, whose it is, and what became of it last', async () => {
    answer()
    renderWithProviders(<ScheduledMailPage />, setupGranted)

    expect(await screen.findByRole('heading', { level: 1, name: 'Scheduled mail' })).toBeInTheDocument()
    expect(await screen.findByText('3 scheduled by 2 people.')).toBeInTheDocument()
    const table = within(screen.getByRole('table', { name: "Everyone's" }))
    const today = within(table.getByText('Weekdays at 6:00 AM').closest('tr') as HTMLElement)
    expect(today.getByText('R. Castillo')).toBeInTheDocument()
    expect(today.getByText('Dec 23 · Sent')).toBeInTheDocument()
    const idle = within(table.getByText('Daily production').closest('tr') as HTMLElement)
    expect(idle.getByText('M. Tanaka')).toBeInTheDocument()
    expect(idle.getByText('(no longer active)')).toBeInTheDocument()
    expect(idle.getByText('Dec 2 · Not sent: The account it belongs to is not active.')).toBeInTheDocument()
    expect(screen.getByText(/What a message says is not shown here/)).toBeInTheDocument()
  })

  it('turns sending off and on for the organization', async () => {
    const { set } = answer()
    renderWithProviders(<ScheduledMailPage />, setupGranted)

    const box = await screen.findByLabelText('Send scheduled mail')
    await waitFor(() => expect(box).toBeChecked())
    await userEvent.click(box)

    await waitFor(() => expect(set).toEqual([false]))
    await waitFor(() => expect(screen.getByLabelText('Send scheduled mail')).not.toBeChecked())
    expect(await screen.findByText(/Turned off: nothing is sent, and what people scheduled is kept\./)).toBeInTheDocument()

    await userEvent.click(screen.getByLabelText('Send scheduled mail'))
    await waitFor(() => expect(set).toEqual([false, true]))
  })

  it('asks before stopping someone else\'s mail', async () => {
    const { stopped } = answer()
    renderWithProviders(<ScheduledMailPage />, setupGranted)

    const row = within((await screen.findByText('Daily production')).closest('tr') as HTMLElement)
    await userEvent.click(row.getByRole('button', { name: 'Stop' }))
    const confirm = within(await screen.findByRole('dialog', { name: "Stop M. Tanaka's Daily production?" }))
    expect(stopped).toEqual([])
    await userEvent.click(confirm.getByRole('button', { name: 'Stop' }))

    await waitFor(() => expect(stopped).toEqual(['m3']))
    await waitFor(() => expect(screen.queryByText('Daily production')).not.toBeInTheDocument())
    expect(screen.getByText('2 scheduled by 1 person.')).toBeInTheDocument()
  })

  it('says so when the site cannot send mail, and when nobody has scheduled anything', async () => {
    answer(admin({ mailIsSetUp: false, everyone: [] }))
    renderWithProviders(<ScheduledMailPage />, setupGranted)

    expect(await screen.findByText(/This site is not set up to send mail, so nothing is sent whatever is chosen here\./)).toBeInTheDocument()
    expect(screen.getByText('Nobody has scheduled anything.')).toBeInTheDocument()
  })
})

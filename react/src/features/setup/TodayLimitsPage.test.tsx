import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { SetupLayout } from './SetupLayout'
import { refusal, setupGranted } from './testData'
import { TodayLimitsPage } from './TodayLimitsPage'

function answer(current = { daysDown: 7, daysBetweenTests: 90, percentUnderTarget: 20 }) {
  const sent: { daysDown: number; daysBetweenTests: number; percentUnderTarget: number }[] = []
  let now = current
  server.use(
    http.get('*/api/app/today/limits', () => HttpResponse.json(now)),
    http.put('*/api/app/today/limits', async ({ request }) => {
      const body = (await request.json()) as (typeof sent)[number]
      sent.push(body)
      if (body.daysDown > 365) {
        return refusal('WellStrap:Today:LimitOutOfRange', 'Days down before a well is marked must be from 1 to 365.')
      }

      now = body
      return HttpResponse.json(body)
    }),
  )
  return sent
}

describe('TodayLimitsPage', () => {
  it('is one of the setup pages', async () => {
    renderWithProviders(<SetupLayout />, setupGranted)

    expect(await screen.findByRole('link', { name: "Today's limits" })).toHaveAttribute('href', '/setup/today-limits')
  })

  it('shows the three limits and saves what is typed', async () => {
    const sent = answer({ daysDown: 5, daysBetweenTests: 60, percentUnderTarget: 15 })
    renderWithProviders(<TodayLimitsPage />, setupGranted)

    expect(await screen.findByRole('heading', { level: 1, name: "Today's limits" })).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Days down before a well is marked')).toHaveValue('5'))
    expect(screen.getByLabelText('Days between well tests')).toHaveValue('60')
    expect(screen.getByLabelText('Percent under target')).toHaveValue('15')

    await userEvent.clear(screen.getByLabelText('Days between well tests'))
    await userEvent.type(screen.getByLabelText('Days between well tests'), '120')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent).toEqual([{ daysDown: 5, daysBetweenTests: 120, percentUnderTarget: 15 }]))
    expect(await screen.findByRole('status')).toHaveTextContent('Saved.')
  })

  it('shows the sentence when a limit is refused', async () => {
    answer()
    renderWithProviders(<TodayLimitsPage />, setupGranted)

    await waitFor(() => expect(screen.getByLabelText('Days down before a well is marked')).toHaveValue('7'))
    await userEvent.clear(screen.getByLabelText('Days down before a well is marked'))
    await userEvent.type(screen.getByLabelText('Days down before a well is marked'), '400')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Days down before a well is marked must be from 1 to 365.')
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('puts the defaults back', async () => {
    const sent = answer({ daysDown: 5, daysBetweenTests: 60, percentUnderTarget: 15 })
    renderWithProviders(<TodayLimitsPage />, setupGranted)

    await waitFor(() => expect(screen.getByLabelText('Percent under target')).toHaveValue('15'))
    await userEvent.click(screen.getByRole('button', { name: 'Back to 7, 90 and 20' }))

    await waitFor(() => expect(sent).toEqual([{ daysDown: 7, daysBetweenTests: 90, percentUnderTarget: 20 }]))
    await waitFor(() => expect(screen.getByLabelText('Percent under target')).toHaveValue('20'))
    expect(screen.getByLabelText('Days down before a well is marked')).toHaveValue('7')
  })
})

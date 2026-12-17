import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { RequireAuth } from './RequireAuth'

describe('RequireAuth', () => {
  it('starts sign-in for a signed-out user and renders nothing protected', async () => {
    const signIn = vi.fn()
    renderWithProviders(
      <RequireAuth>
        <p>secret</p>
      </RequireAuth>,
      { auth: { isAuthenticated: false, signIn } },
    )

    await waitFor(() => expect(signIn).toHaveBeenCalledOnce())
    expect(screen.queryByText('secret')).not.toBeInTheDocument()
  })

  it('waits, without starting sign-in, while the session is still being restored', async () => {
    const signIn = vi.fn()
    renderWithProviders(
      <RequireAuth>
        <p>secret</p>
      </RequireAuth>,
      { auth: { isAuthenticated: false, isLoading: true, signIn } },
    )

    expect(await screen.findByRole('status')).toBeInTheDocument()
    expect(signIn).not.toHaveBeenCalled()
    expect(screen.queryByText('secret')).not.toBeInTheDocument()
  })

  it('renders its content for a signed-in user', async () => {
    renderWithProviders(
      <RequireAuth>
        <p>secret</p>
      </RequireAuth>,
    )

    expect(await screen.findByText('secret')).toBeInTheDocument()
  })

  it('says so and stops, rather than trying again and again, when sign-in could not be started', async () => {
    const signIn = vi.fn()
    renderWithProviders(
      <RequireAuth>
        <p>secret</p>
      </RequireAuth>,
      { auth: { isAuthenticated: false, signInFailed: true, signIn } },
    )

    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-in could not be started.')
    expect(signIn).not.toHaveBeenCalled()
    expect(screen.queryByText('secret')).not.toBeInTheDocument()
  })

  it('tries again only when asked', async () => {
    const signIn = vi.fn()
    renderWithProviders(
      <RequireAuth>
        <p>secret</p>
      </RequireAuth>,
      { auth: { isAuthenticated: false, signInFailed: true, signIn } },
    )

    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(signIn).toHaveBeenCalledOnce()
  })
})

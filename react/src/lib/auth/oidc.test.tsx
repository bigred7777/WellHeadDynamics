import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { RequireAuth } from './RequireAuth'

const signinRedirect = vi.fn(() => Promise.reject(new Error('the sign-in server did not answer')))

vi.mock('react-oidc-context', () => ({
  AuthProvider: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  // A new object each time, as the real one is whenever its state changes.
  useAuth: () => ({ isLoading: false, isAuthenticated: false, activeNavigator: undefined, user: null, signinRedirect, signoutRedirect: vi.fn() }),
}))

describe('the OpenID Connect session', () => {
  it('asks the sign-in server once and then says it could not start, when the server cannot be reached', async () => {
    const { OidcSessionProvider } = await import('./oidc')
    render(
      <OidcSessionProvider>
        <RequireAuth>
          <p>secret</p>
        </RequireAuth>
      </OidcSessionProvider>,
    )

    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-in could not be started.')
    await new Promise((resolve) => setTimeout(resolve, 200))
    expect(signinRedirect).toHaveBeenCalledOnce()
  })
})

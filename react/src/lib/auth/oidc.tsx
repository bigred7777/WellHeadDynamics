import { WebStorageStateStore } from 'oidc-client-ts'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { AuthProvider, useAuth, type AuthProviderProps } from 'react-oidc-context'
import { setAccessTokenSource } from '@/lib/api/client'
import { SessionContext, type Session } from './session'

const appUrl = `${window.location.origin}/app/`

/**
 * Sign-in settings. The sign-in server is this same site, whichever tenant
 * subdomain the app was opened on, so everything is derived from the address.
 */
export const oidcConfig: AuthProviderProps = {
  authority: window.location.origin,
  client_id: 'WellStrap_React',
  redirect_uri: `${appUrl}auth/callback`,
  post_logout_redirect_uri: appUrl,
  response_type: 'code',
  scope: 'openid profile email roles offline_access WellStrap',
  automaticSilentRenew: true,
  // Session storage keeps the sign-in to this browser tab's session, and
  // separate for each tenant subdomain.
  userStore: new WebStorageStateStore({ store: window.sessionStorage }),
  onSigninCallback: () => {
    // Remove the one-time sign-in code from the address bar and go to the app's home.
    window.history.replaceState({}, document.title, appUrl)
    window.dispatchEvent(new PopStateEvent('popstate'))
  },
}

function SessionBridge({ children }: { children: ReactNode }) {
  const auth = useAuth()
  const accessToken = auth.user?.access_token
  const [signInFailed, setSignInFailed] = useState(false)

  useEffect(() => {
    setAccessTokenSource(() => accessToken)
  }, [accessToken])

  // The token source is also set during render, so the first API calls made
  // by child components already carry the token.
  setAccessTokenSource(() => accessToken)

  const session = useMemo<Session>(
    () => ({
      isLoading: auth.isLoading || auth.activeNavigator !== undefined,
      isAuthenticated: auth.isAuthenticated,
      signInFailed,
      signIn: () =>
        void auth.signinRedirect().then(
          () => setSignInFailed(false),
          () => setSignInFailed(true),
        ),
      signOut: () => void auth.signoutRedirect(),
    }),
    [auth, signInFailed],
  )

  return <SessionContext.Provider value={session}>{children}</SessionContext.Provider>
}

/** Provides the real, OpenID Connect backed session to the app. */
export function OidcSessionProvider({ children }: { children: ReactNode }) {
  return (
    <AuthProvider {...oidcConfig}>
      <SessionBridge>{children}</SessionBridge>
    </AuthProvider>
  )
}

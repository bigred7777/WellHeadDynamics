import { createContext, useContext } from 'react'

/** The app's view of sign-in. The real one is backed by OpenID Connect; tests supply their own. */
export interface Session {
  /** True while a previous sign-in is being restored or a sign-in is completing. */
  isLoading: boolean
  isAuthenticated: boolean
  /** True when the last try to reach the sign-in page failed, so nothing keeps trying on its own. */
  signInFailed: boolean
  /** Sends the browser to the sign-in page. */
  signIn: () => void
  signOut: () => void
}

export const SessionContext = createContext<Session | null>(null)

export function useSession(): Session {
  const session = useContext(SessionContext)
  if (!session) {
    throw new Error('useSession must be used inside a session provider.')
  }

  return session
}

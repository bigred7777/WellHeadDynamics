import { useEffect, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { useSession } from './session'

/** Shows its content to a signed-in user. Anyone else is sent to the sign-in page. */
export function RequireAuth({ children }: { children: ReactNode }) {
  const { isLoading, isAuthenticated, signInFailed, signIn } = useSession()
  // A failed try is not repeated on its own: a sign-in server that cannot be reached would be asked without end.
  const mustSignIn = !isLoading && !isAuthenticated && !signInFailed

  useEffect(() => {
    if (mustSignIn) {
      signIn()
    }
  }, [mustSignIn, signIn])

  if (!isAuthenticated && signInFailed && !isLoading) {
    return (
      <div role="alert" className="p-8 text-center text-sm text-slate-700">
        <p className="font-medium">Sign-in could not be started.</p>
        <p className="mt-1 text-slate-500">
          Check that the address begins with https:// and that you are online, then try again.
        </p>
        <Button className="mt-4" onClick={signIn}>
          Try again
        </Button>
      </div>
    )
  }

  if (!isAuthenticated) {
    return (
      <p role="status" className="p-8 text-center text-sm text-slate-500">
        {isLoading ? 'Loading…' : 'Taking you to sign in…'}
      </p>
    )
  }

  return <>{children}</>
}

import { useMutation, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'

/*
 * How the site sends mail (host side only), as listed by the site's Swagger page:
 *   GET   /api/app/email
 *   POST  /api/app/email/send-test
 */
const base = '/api/app/email'

/** What the site was given. A key or password is never sent here: only whether there is one. */
export interface EmailStatus {
  isSetUp: boolean
  /** 'SendGrid' (the mail service's web API), 'Smtp' (a mail server) or 'Log' (a developer's machine); null when the site sends no mail. */
  provider: string | null
  hasKey: boolean
  server: string | null
  port: number | null
  /** The security in effect with a mail server: 'StartTls', 'SslOnConnect' or 'None'. */
  security: string | null
  userName: string | null
  hasPassword: boolean
  from: string | null
  sendsPasswordInTheClear: boolean
  /** The signed-in administrator's own address, where a test goes. Null when their account has none. */
  yourAddress: string | null
}

export interface EmailTestResult {
  sent: boolean
  to: string | null
  /** Why not: one of the server's kinds of fault. */
  kind: string | null
  /** What the service or server answered, word for word. */
  said: string | null
}

export function useEmailStatus() {
  return useQuery({ queryKey: ['email'], queryFn: () => apiFetch<EmailStatus>(base) })
}

export function useSendTestMessage() {
  return useMutation({ mutationFn: () => apiFetch<EmailTestResult>(`${base}/send-test`, { method: 'POST' }) })
}

/** What mail is sent through, in words. The one place in the app a provider is named. */
export function providerInWords(provider: string | null): string {
  if (provider === 'SendGrid') return 'Twilio SendGrid, over its web API'
  if (provider === 'Smtp') return 'A mail server (SMTP)'
  if (provider === 'Log') return "The site's log: nothing is sent (development only)"
  return provider ?? ''
}

export function securityInWords(security: string | null): string {
  if (security === 'StartTls') return 'secured (STARTTLS)'
  if (security === 'SslOnConnect') return 'secured (SSL)'
  if (security === 'None') return 'not secured'
  return security ?? ''
}

/** What a kind of fault usually means, and what to look at. */
export function faultSentence(kind: string | null, provider: string | null): string {
  switch (kind) {
    case 'KeyOrSignInRefused':
      return provider === 'Smtp'
        ? 'Check the user name and password in the settings file.'
        : 'Check the API key in the settings file.'
    case 'FromRefused':
      return 'It will not send mail from this from address. Use an address it has verified for you, or verify this one with it.'
    case 'RecipientRefused':
      return 'It will not send to your address. Check the address on your own account under Users.'
    case 'CouldNotReach':
      return 'The site could not reach it at all. Check its name and port in the settings file, and that the host lets the site make this connection.'
    case 'TookTooLong':
      return 'It was reached and did not finish in time. Try again; if it keeps happening, check the port and security in the settings file.'
    default:
      return 'This is not one of the usual faults. What it answered is the best guide.'
  }
}

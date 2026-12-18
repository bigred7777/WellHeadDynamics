import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { faultSentence, providerInWords, securityInWords, useEmailStatus, useSendTestMessage } from './api'

/**
 * The host side's look at how the site sends mail. It shows what the site was given, never a key
 * or a password, and changes nothing: the settings are in the site's settings file. A test
 * message goes to the signed-in administrator's own address and says what was answered.
 */
export function EmailPage() {
  const status = useEmailStatus()
  const test = useSendTestMessage()
  const mail = status.data

  return (
    <div>
      <div className="mb-6 flex items-center justify-between">
        <h1 className="text-2xl font-semibold">Email</h1>
      </div>

      <div className="mb-4 space-y-2">
        <ErrorMessage error={status.error} />
        <ErrorMessage error={test.error} />
      </div>

      {status.isPending && <p role="status" className="text-sm text-slate-500">Loading…</p>}

      {mail && !mail.isSetUp && (
        <section className="max-w-2xl rounded-lg border border-slate-200 bg-white p-5">
          <p className="rounded-md border border-slate-200 bg-slate-100 px-3 py-2 text-sm text-slate-700">
            No way of sending mail is set up, so the site sends none. The "Forgot password?" link is hidden and
            administrators set new passwords by hand.
          </p>
          <p className="mt-3 text-sm text-slate-500">
            To turn mail on, add the Email settings to the site's settings file and restart it. The settings are listed
            in the production settings guide.
          </p>
        </section>
      )}

      {mail?.isSetUp && (
        <section className="max-w-2xl rounded-lg border border-slate-200 bg-white p-5">
          <p className="mb-4 text-sm text-slate-500">
            The site sends one kind of message: the link for a forgotten password.
          </p>

          <dl className="grid grid-cols-[170px_1fr] gap-x-4 gap-y-2 text-sm">
            <Row label="Sent through">{providerInWords(mail.provider)}</Row>
            {mail.provider === 'SendGrid' && <Row label="API key">{mail.hasKey ? 'Set (not shown)' : 'None'}</Row>}
            {mail.provider === 'Smtp' && (
              <>
                <Row label="Mail server">
                  {mail.server}, port {mail.port}, {securityInWords(mail.security)}
                </Row>
                <Row label="Signs in as">{mail.userName ?? 'Nobody: the server asks for no sign-in'}</Row>
                <Row label="Password">{mail.hasPassword ? 'Set (not shown)' : 'None'}</Row>
              </>
            )}
            {mail.from && <Row label="Messages come from">{mail.from}</Row>}
          </dl>

          <p className="my-4 text-sm text-slate-500">These come from the site's settings file and are changed there.</p>

          {mail.sendsPasswordInTheClear && (
            <p role="alert" className="mb-4 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
              The password is sent to the mail server unprotected. That is safe only when the server is on the same
              machine as the site.
            </p>
          )}

          {test.data?.sent && (
            <p role="status" className="mb-4 rounded-md border border-emerald-200 bg-emerald-50 px-3 py-2 text-sm text-emerald-800">
              Sent. The message for {test.data.to} was taken. Look for it in a minute or two.
            </p>
          )}

          {test.data && !test.data.sent && (
            <p role="alert" className="mb-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-800">
              <strong>Not sent.</strong> It answered: {test.data.said}
              <br />
              {faultSentence(test.data.kind, mail.provider)}
            </p>
          )}

          {mail.yourAddress ? (
            <Button disabled={test.isPending} onClick={() => test.mutate()}>
              Send a test message to {mail.yourAddress}
            </Button>
          ) : (
            <>
              <p className="mb-4 rounded-md border border-slate-200 bg-slate-100 px-3 py-2 text-sm text-slate-700">
                Your own account has no email address, so there is nowhere to send a test. Add one under Users.
              </p>
              <Button disabled>Send a test message</Button>
            </>
          )}
        </section>
      )}
    </div>
  )
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-slate-500">{label}</dt>
      <dd>{children}</dd>
    </>
  )
}

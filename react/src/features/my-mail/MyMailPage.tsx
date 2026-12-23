import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { useReports } from '@/features/reports/api'
import { mailKinds, outcomes, useMyMail, useSendNow, useStopMail, type MailSend, type Outcome, type ScheduledMail } from './api'
import { ScheduleDialog } from './ScheduleDialog'

const outcomeStyle: Record<Outcome, string> = {
  [outcomes.sent]: 'bg-emerald-100 text-emerald-800',
  [outcomes.sentLate]: 'bg-amber-100 text-amber-800',
  [outcomes.notSent]: 'bg-red-100 text-red-800',
  [outcomes.missed]: 'bg-red-100 text-red-800',
  [outcomes.skipped]: 'bg-slate-100 text-slate-700',
}

const cell = 'px-3 py-2 align-top'
const head = 'px-3 py-2 text-left text-xs font-semibold uppercase tracking-wide text-slate-500'
const went = (outcome: Outcome) => outcome === outcomes.sent || outcome === outcomes.sentLate

/** What the person signed in has asked to be mailed, and what became of each message. */
export function MyMailPage() {
  const mine = useMyMail()
  const reports = useReports()
  const stop = useStopMail()
  const sendNow = useSendNow()
  const [adding, setAdding] = useState(false)
  const [changing, setChanging] = useState<ScheduledMail | null>(null)
  const [stopping, setStopping] = useState<ScheduledMail | null>(null)
  const [justSent, setJustSent] = useState<MailSend | null>(null)

  const data = mine.data
  const canSend = data?.mailIsSetUp === true && data.switchIsOn
  const full = data !== undefined && data.scheduled.length >= data.max

  function send(mail: ScheduledMail) {
    setJustSent(null)
    sendNow.mutate(mail.id, { onSuccess: setJustSent })
  }

  return (
    <div>
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold">My mail</h1>
        {canSend && !full && <Button onClick={() => setAdding(true)}>Add</Button>}
      </div>
      <ErrorMessage error={mine.error} />
      {mine.isPending && (
        <p role="status" className="mt-2 text-sm text-slate-500">
          Loading…
        </p>
      )}
      {data && (
        <>
          <p className="mt-1 text-sm text-slate-600">
            What WellStrap mails to {data.address}, by {data.organization}'s clock ({data.zoneText}). Each message holds only the wells you may see.
          </p>
          {!data.mailIsSetUp ? (
            <p className="mt-4 rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              This site is not set up to send mail, so nothing can be scheduled. Whoever looks after the site sets it up.
            </p>
          ) : !data.switchIsOn ? (
            <p className="mt-4 rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              {data.organization} has scheduled mail turned off. What you had scheduled is kept and is not being sent.
            </p>
          ) : full ? (
            <p className="mt-4 text-sm text-slate-600">
              You have the most a person may have, {data.max}. Stop one to add another.
            </p>
          ) : null}

          <h2 className="mt-6 text-base font-semibold">Scheduled</h2>
          {data.scheduled.length === 0 ? (
            <p className="mt-2 text-sm text-slate-600">
              {canSend ? 'Nothing is scheduled. Press Add to have Today or a report mailed to you.' : 'Nothing is scheduled.'}
            </p>
          ) : (
            <div className="mt-2 overflow-x-auto rounded-xl border border-slate-200 bg-white">
              <table aria-label="Scheduled" className="w-full text-sm">
                <thead className="border-b border-slate-200">
                  <tr>
                    <th className={head}>What</th>
                    <th className={head}>When</th>
                    <th className={head}>Next</th>
                    <th className={head}>
                      <span className="sr-only">Actions</span>
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {data.scheduled.map((mail) => (
                    <tr key={mail.id}>
                      <td className={cell}>
                        <div className="font-medium">{mail.what}</div>
                        {mail.kind === mailKinds.report && (
                          <div className="text-xs text-slate-500">{['Report', mail.choicesText].filter(Boolean).join(' · ')}</div>
                        )}
                      </td>
                      <td className={cell}>
                        <div>{mail.whenText}</div>
                        {mail.coversText && <div className="text-xs text-slate-500">{mail.coversText}</div>}
                        {mail.skipEmpty && <div className="text-xs text-slate-500">Skipped on a morning with nothing to show.</div>}
                      </td>
                      <td className={cell}>{canSend ? mail.nextText : ''}</td>
                      <td className={`${cell} whitespace-nowrap text-right`}>
                        <Button variant="ghost" size="sm" onClick={() => setChanging(mail)}>
                          Change
                        </Button>
                        {canSend && (
                          <Button variant="ghost" size="sm" disabled={sendNow.isPending} onClick={() => send(mail)}>
                            Send now
                          </Button>
                        )}
                        <Button variant="ghost" size="sm" onClick={() => setStopping(mail)}>
                          Stop
                        </Button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          <ErrorMessage error={sendNow.error} />
          {sendNow.isPending && (
            <p role="status" className="mt-2 text-sm text-slate-500">
              Sending…
            </p>
          )}
          {justSent && !sendNow.isPending && (
            <p role={went(justSent.outcome) ? 'status' : 'alert'} className={`mt-2 text-sm ${went(justSent.outcome) ? 'text-emerald-800' : 'text-red-700'}`}>
              {justSent.what}: {justSent.outcomeText}. {justSent.note}
            </p>
          )}

          <h2 className="mt-8 text-base font-semibold">Sent in the last 30 days</h2>
          {data.sent.length === 0 ? (
            <p className="mt-2 text-sm text-slate-600">Nothing has been sent yet.</p>
          ) : (
            <div className="mt-2 overflow-x-auto rounded-xl border border-slate-200 bg-white">
              <table aria-label="Sent in the last 30 days" className="w-full text-sm">
                <thead className="border-b border-slate-200">
                  <tr>
                    <th className={head}>When</th>
                    <th className={head}>What</th>
                    <th className={head}>
                      <span className="sr-only">What became of it</span>
                    </th>
                    <th className={head}>
                      <span className="sr-only">Note</span>
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {data.sent.map((line) => (
                    <tr key={line.id}>
                      <td className={`${cell} whitespace-nowrap`}>{line.atText}</td>
                      <td className={cell}>{line.what}</td>
                      <td className={cell}>
                        <span className={`inline-block whitespace-nowrap rounded-full px-2 text-xs font-semibold ${outcomeStyle[line.outcome]}`}>{line.outcomeText}</span>
                      </td>
                      <td className={`${cell} text-slate-600`}>{line.note}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          <p className="mt-3 text-xs text-slate-500">
            A message the mail service did not take is tried once more an hour later. Mail is sent while the site is running; one that was due while it was not is sent
            late, or shown as missed after twelve hours.
          </p>
        </>
      )}

      {adding && <ScheduleDialog reports={reports.data ?? []} onClose={() => setAdding(false)} />}
      {changing && <ScheduleDialog mail={changing} onClose={() => setChanging(null)} />}
      {stopping && (
        <ConfirmDialog
          title={`Stop mailing ${stopping.what}?`}
          description={`${stopping.whenText}${stopping.choicesText ? ` · ${stopping.choicesText}` : ''}. It will not be sent again. What was sent stays listed below.`}
          confirmLabel="Stop"
          error={stop.error}
          busy={stop.isPending}
          onConfirm={() => stop.mutate(stopping.id, { onSuccess: () => setStopping(null) })}
          onClose={() => {
            stop.reset()
            setStopping(null)
          }}
        />
      )}
    </div>
  )
}

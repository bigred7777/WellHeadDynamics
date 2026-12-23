import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { useScheduledMailAdmin, useSetScheduledMail, useStopAnyMail, type EveryonesMail } from '@/features/my-mail/api'

const cell = 'px-3 py-2 align-top'
const head = 'px-3 py-2 text-left text-xs font-semibold uppercase tracking-wide text-slate-500'
const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

/** Whether the organization's scheduled mail is sent, and what everyone has scheduled. Never what a message says. */
export function ScheduledMailPage() {
  const admin = useScheduledMailAdmin()
  const set = useSetScheduledMail()
  const stop = useStopAnyMail()
  const [stopping, setStopping] = useState<EveryonesMail | null>(null)
  const data = admin.data
  const people = new Set(data?.everyone.map((x) => x.userName)).size

  return (
    <div>
      <h1 className="text-2xl font-semibold">Scheduled mail</h1>
      <p className="mt-1 text-sm text-slate-600">Whether WellStrap sends the mail people here have scheduled for themselves under My mail.</p>
      <ErrorMessage error={admin.error} />
      {data && (
        <>
          {!data.mailIsSetUp && (
            <p className="mt-4 rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              This site is not set up to send mail, so nothing is sent whatever is chosen here. Whoever looks after the site sets it up.
            </p>
          )}
          <div className="mt-6 max-w-xl rounded-xl border border-slate-200 bg-white p-5">
            <label className="flex items-center gap-2 text-sm font-medium text-slate-900">
              <input
                type="checkbox"
                className="size-4 rounded border-slate-300"
                checked={data.isOn}
                disabled={set.isPending}
                onChange={(e) => set.mutate(e.target.checked)}
              />
              Send scheduled mail
            </label>
            <p className="mt-2 text-sm text-slate-600">
              {data.isOn
                ? 'Turned off, nothing is sent and what people scheduled is kept. What comes due while it is off is not sent later.'
                : 'Turned off: nothing is sent, and what people scheduled is kept. What comes due while it is off is not sent later.'}{' '}
              Forgotten-password messages are not affected.
            </p>
            <ErrorMessage error={set.error} />
          </div>

          <h2 className="mt-8 text-base font-semibold">Everyone's</h2>
          {data.everyone.length === 0 ? (
            <p className="mt-2 text-sm text-slate-600">Nobody has scheduled anything.</p>
          ) : (
            <>
              <p className="mt-1 text-sm text-slate-600">
                {data.everyone.length} scheduled by {plural(people, 'person', 'people')}.
              </p>
              <div className="mt-2 overflow-x-auto rounded-xl border border-slate-200 bg-white">
                <table aria-label="Everyone's" className="w-full text-sm">
                  <thead className="border-b border-slate-200">
                    <tr>
                      <th className={head}>Who</th>
                      <th className={head}>What</th>
                      <th className={head}>When</th>
                      <th className={head}>Last</th>
                      <th className={head}>
                        <span className="sr-only">Actions</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {data.everyone.map((mail) => (
                      <tr key={mail.id}>
                        <td className={cell}>
                          <div>{mail.userName}</div>
                          {!mail.userIsActive && <div className="text-xs text-slate-500">(no longer active)</div>}
                        </td>
                        <td className={cell}>{mail.what}</td>
                        <td className={cell}>{mail.whenText}</td>
                        <td className={`${cell} text-slate-600`}>{mail.lastText}</td>
                        <td className={`${cell} text-right`}>
                          <Button variant="ghost" size="sm" onClick={() => setStopping(mail)}>
                            Stop
                          </Button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
          <p className="mt-3 text-xs text-slate-500">
            What a message says is not shown here: it is each person's own view of the wells they may see. Mail for someone who is no longer active is not sent, and
            says why.
          </p>
        </>
      )}
      {stopping && (
        <ConfirmDialog
          title={`Stop ${stopping.userName}'s ${stopping.what}?`}
          description={`${stopping.whenText}. It will not be sent again, and they are not told. They can schedule it again under My mail.`}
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

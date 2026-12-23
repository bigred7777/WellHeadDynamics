import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import type { ReportDatesValue, ReportInfo } from '@/features/reports/api'
import {
  coversText,
  frequencies,
  hourText,
  mailDays,
  mailKinds,
  useAddMail,
  useChangeMail,
  weekdays,
  type Frequency,
  type SaveScheduledMail,
  type ScheduledMail,
} from './api'

/** A report as it has just been run: what "Mail me this" schedules. Its dates are not part of it. */
export interface ReportToMail {
  title: string
  /** The dates the report takes under the choice it was run with. */
  dates: ReportDatesValue
  choices: Pick<SaveScheduledMail, 'reportKey' | 'operatorId' | 'leaseId' | 'batteryId' | 'routeId' | 'foremanId' | 'superintendentId' | 'wellId' | 'recordId' | 'option'>
}

interface Props {
  /** One already scheduled, to change when it goes. */
  mail?: ScheduledMail
  /** A report just run, to schedule as it was narrowed. */
  report?: ReportToMail
  /** The reports the person may run, for adding one from My mail. */
  reports?: ReportInfo[]
  onClose: () => void
  onSaved?: (mail: ScheduledMail) => void
}

const datesOfDefault = (info: ReportInfo): ReportDatesValue => info.options[0]?.dates ?? info.dates

/** What to mail and when. A new one from My mail, a report from its own page, or a change to when one goes. */
export function ScheduleDialog({ mail, report, reports = [], onClose, onSaved }: Props) {
  // A report about one well is scheduled from the report, where the well is chosen.
  const offered = reports.filter((x) => !x.needsWell).sort((a, b) => a.title.localeCompare(b.title))
  const [what, setWhat] = useState<'today' | 'report'>(mail ? (mail.kind === mailKinds.today ? 'today' : 'report') : report ? 'report' : 'today')
  const [reportKey, setReportKey] = useState(offered[0]?.key ?? '')
  const [frequency, setFrequency] = useState<Frequency>(mail?.frequency ?? frequencies.daily)
  const [hour, setHour] = useState(mail?.hour ?? 6)
  // Kept apart, so that going to weekly and back does not lose which days were ticked.
  const [days, setDays] = useState(mail && mail.frequency === frequencies.daily ? mail.days : weekdays)
  const [day, setDay] = useState(mail && mail.frequency === frequencies.weekly ? mail.days : 1)
  const [skipEmpty, setSkipEmpty] = useState(mail?.skipEmpty ?? false)
  const add = useAddMail()
  const change = useChangeMail()
  const save = mail ? change : add

  const isToday = what === 'today'
  const picked = offered.find((x) => x.key === reportKey)
  const dates = report?.dates ?? (picked ? datesOfDefault(picked) : undefined)
  // Today goes on chosen days; only a report has a week or a month to cover.
  const often = isToday ? frequencies.daily : frequency
  const noDay = often === frequencies.daily && days === 0
  const covers = isToday ? null : mail ? (often === mail.frequency ? mail.coversText : null) : dates === undefined ? null : coversText(dates, often)

  function submit(event: FormEvent) {
    event.preventDefault()
    const when = { frequency: often, hour, days: often === frequencies.daily ? days : often === frequencies.weekly ? day : 0, skipEmpty: isToday && skipEmpty }
    const options = {
      onSuccess: (saved: ScheduledMail) => {
        onSaved?.(saved)
        onClose()
      },
    }
    if (mail) {
      change.mutate({ id: mail.id, ...when }, options)
    } else if (isToday) {
      add.mutate({ kind: mailKinds.today, ...when }, options)
    } else {
      add.mutate({ kind: mailKinds.report, ...(report ? report.choices : { reportKey }), ...when }, options)
    }
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{mail ? `Change ${mail.what}` : report ? `Mail me ${report.title}` : 'Add to my mail'}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          {mail ? (
            <p className="text-sm text-slate-700">{[mail.what, mail.choicesText].filter(Boolean).join(' · ')}</p>
          ) : report ? (
            <p className="text-sm text-slate-600">
              With what it is narrowed to now. The dates are not kept: each message covers its own period.
            </p>
          ) : (
            <div>
              <Label htmlFor="mail-what">What</Label>
              <Select id="mail-what" value={what} onChange={(e) => setWhat(e.target.value as 'today' | 'report')}>
                <option value="today">Today</option>
                {offered.length > 0 && <option value="report">A report</option>}
              </Select>
            </div>
          )}
          {!mail && !report && !isToday && (
            <div>
              <Label htmlFor="mail-report">Report</Label>
              <Select id="mail-report" value={reportKey} onChange={(e) => setReportKey(e.target.value)}>
                {offered.map((x) => (
                  <option key={x.key} value={x.key}>
                    {x.title}
                  </option>
                ))}
              </Select>
              <p className="mt-1 text-xs text-slate-500">
                Added here, it covers everything you may see. To mail it narrowed to an operator, lease or route, run it that way and press "Mail me this" on the report.
              </p>
            </div>
          )}
          <div className="flex gap-4">
            {!isToday && (
              <div>
                <Label htmlFor="mail-often">How often</Label>
                <Select id="mail-often" value={String(frequency)} onChange={(e) => setFrequency(Number(e.target.value) as Frequency)}>
                  <option value={frequencies.daily}>Daily</option>
                  <option value={frequencies.weekly}>Weekly</option>
                  <option value={frequencies.monthly}>Monthly</option>
                </Select>
              </div>
            )}
            <div>
              <Label htmlFor="mail-hour">At</Label>
              <Select id="mail-hour" value={String(hour)} onChange={(e) => setHour(Number(e.target.value))}>
                {Array.from({ length: 24 }, (_, x) => (
                  <option key={x} value={x}>
                    {hourText(x)}
                  </option>
                ))}
              </Select>
            </div>
            {often === frequencies.weekly && (
              <div>
                <Label htmlFor="mail-day">On</Label>
                <Select id="mail-day" value={String(day)} onChange={(e) => setDay(Number(e.target.value))}>
                  {mailDays.map((x) => (
                    <option key={x.bit} value={x.bit}>
                      {x.long}
                    </option>
                  ))}
                </Select>
              </div>
            )}
          </div>
          {often === frequencies.daily && (
            <fieldset>
              <legend className="mb-1 text-sm font-medium text-slate-700">On</legend>
              <div className="flex flex-wrap gap-3">
                {mailDays.map((x) => (
                  <label key={x.bit} className="flex items-center gap-1.5 text-sm text-slate-700">
                    <input
                      type="checkbox"
                      className="size-4 rounded border-slate-300"
                      checked={(days & x.bit) !== 0}
                      onChange={(e) => setDays(e.target.checked ? days | x.bit : days & ~x.bit)}
                    />
                    {x.short}
                  </label>
                ))}
              </div>
              {noDay && <p className="mt-1 text-sm text-red-700">Choose at least one day.</p>}
            </fieldset>
          )}
          {often === frequencies.monthly && <p className="text-sm text-slate-700">On the 1st of each month.</p>}
          {isToday && (
            <label className="flex items-center gap-2 text-sm text-slate-700">
              <input type="checkbox" className="size-4 rounded border-slate-300" checked={skipEmpty} onChange={(e) => setSkipEmpty(e.target.checked)} />
              Skip a morning with nothing to show
            </label>
          )}
          {covers && <p className="text-sm text-slate-600">{covers}</p>}
          <p className="text-xs text-slate-500">Times are on the hour, by the organization's clock.</p>
          <ErrorMessage error={save.error} />
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={save.isPending || noDay || (!mail && !report && !isToday && !picked)}>
              Save
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

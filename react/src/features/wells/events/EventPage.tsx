import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { ApiError } from '@/lib/api/client'
import { usePermission } from '@/lib/permissions'
import { RowActions } from '../detail/RecordDialog'
import { Section, TabState } from '../detail/Section'
import { formatDate } from '../format'
import { categoryLabels, eventCategories, useDeleteDay, useDeleteEvent, useWellEvent, type EventDay } from './api'
import { DayDialog } from './DayDialog'
import { EventDialog } from './EventDialog'
import { expenseClassLabels, useEventCosts } from './costs/api'
import { CostsCard } from './costs/CostsCard'
import { money } from './costs/format'
import { drillingClassLabels, useDrillingJob } from './drilling/api'
import { DrillingJobCards } from './drilling/DrillingJobCards'
import { formatHours, formatTime } from './format'

type Open = { kind: 'edit' } | { kind: 'delete' } | { kind: 'day'; day?: EventDay } | { kind: 'delete-day'; day: EventDay }

const feet = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 })

/** "May 30, 2026 and May 31, 2026", or the first and last of a longer run. */
function daysInWords(days: string[]): string {
  const shown = days.map(formatDate)
  return shown.length <= 2 ? shown.join(' and ') : `${shown[0]} to ${shown[shown.length - 1]} (${shown.length} days)`
}

/** One event: what happened, when the well was down, what failed, and the work day by day. */
export function EventPage() {
  const { wellId, eventId } = useParams({ strict: false }) as { wellId: string; eventId: string }
  const navigate = useNavigate()
  const canEdit = usePermission('WellStrap.Wells.Edit')
  const canDeleteWells = usePermission('WellStrap.Wells.Delete')
  const fieldEntry = usePermission('WellStrap.Wells.FieldEntry')
  const canSeeCosts = usePermission('WellStrap.JobCosts')
  const [open, setOpen] = useState<Open | null>(null)
  const close = () => setOpen(null)
  const query = useWellEvent(eventId)
  const remove = useDeleteEvent()
  const removeDay = useDeleteDay(eventId)
  // Read only to say what a delete takes with it; the card reads the same answer.
  const costs = useEventCosts(eventId, canSeeCosts).data
  // A drilling job's costs by class come with its daily reports; the card that lists them reads the same answer.
  const drillingJob = useDrillingJob(eventId, query.data?.category === eventCategories.drilling).data

  if (query.error instanceof ApiError && query.error.status === 404) {
    return (
      <div className="space-y-3">
        <p className="text-sm text-slate-600">This event was not found. It may have been deleted.</p>
        <Link to="/wells/$wellId/events" params={{ wellId }} className="text-sm text-brand-700 hover:underline">
          ← Events
        </Link>
      </div>
    )
  }

  if (!query.data) {
    return <TabState isPending={query.isPending} error={query.error} />
  }

  const event = query.data
  // A bare mark may be taken away by whoever could have made it; anything more is a record of the well.
  const canDelete = canDeleteWells || (fieldEntry && event.isFieldOnly)
  // A drilling job has nothing that is entered from the field.
  const fieldOnly = !canEdit && fieldEntry && event.category !== eventCategories.drilling
  const days = [...event.days].sort((a, b) => a.workDate.localeCompare(b.workDate))
  const work = event.workStarted
    ? event.workEnded
      ? `${formatDate(event.workStarted)} to ${formatDate(event.workEnded)}`
      : `Started ${formatDate(event.workStarted)}`
    : event.workEnded
      ? `Ended ${formatDate(event.workEnded)}`
      : null
  const job = event.category === eventCategories.drilling ? (event.drilling ?? null) : null
  const isDrilling = event.category === eventCategories.drilling
  const facts: [string, string | null][] = [
    ['Category', categoryLabels[event.category]],
    ['Reason', event.reasonName],
    ['Status', event.statusName],
    ['Wellbore', job?.wellboreName ?? null],
    ['Down from', event.downFrom ? formatTime(event.downFrom) : null],
    [
      'Back on',
      event.downFrom
        ? event.isDown
          ? `Still down · ${formatHours(event.hoursDown)} hours so far`
          : `${formatTime(event.backOn)} · ${formatHours(event.hoursDown)} hours down`
        : null,
    ],
    ['Work', work],
    [isDrilling ? 'Rig contractor' : 'Rig or contractor', event.contractor],
    ['Rig', job?.rig ?? null],
    ['Supervisor', job?.supervisor ?? null],
    ['Spud', job?.spudDate ? formatDate(job.spudDate) : null],
    ['Reached TD on', job?.totalDepthDate ? formatDate(job.totalDepthDate) : null],
    ['Proposed depth', job?.proposedDepth == null ? null : `${feet.format(job.proposedDepth)} ft`],
    ['What failed', event.whatFailedName],
    ['Cause', event.failureCauseName],
    ['Depth', event.failureDepth == null ? null : `${feet.format(event.failureDepth)} ft`],
    ['Expense class', event.expenseClass == null ? null : expenseClassLabels[event.expenseClass]],
    ['AFE', event.afeNumber],
    ['Comments', event.comments],
  ]
  /** " Its 5 cost lines ($12,395.00) are removed with it.", for a delete that takes costs along. */
  const costsGoing = (lines: number, total: number) =>
    lines === 0 ? '' : ` Its ${lines} cost ${lines === 1 ? 'line' : 'lines'} (${money(total)}) ${lines === 1 ? 'is' : 'are'} removed with it.`
  const eventLines = costs?.days.reduce((n, day) => n + day.lines.length, 0) ?? 0

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center gap-3">
        <div>
          <Link to="/wells/$wellId/events" params={{ wellId }} className="text-sm text-brand-700 hover:underline">
            ← Events
          </Link>
          <h2 className="text-xl font-semibold">{event.summary}</h2>
        </div>
        {event.isDown && <span className="rounded-full bg-red-100 px-2 py-0.5 text-xs font-semibold text-red-800">Down</span>}
        <div className="ml-auto flex gap-2">
          {(canEdit || fieldOnly) && (
            <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'edit' })}>
              {fieldOnly ? 'Edit times and reason' : 'Edit'}
            </Button>
          )}
          {canDelete && (
            <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'delete' })}>
              Delete
            </Button>
          )}
        </div>
      </div>

      {event.closedDaysLeft.length > 0 && (
        <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
          {daysInWords(event.closedDaysLeft)} {event.closedDaysLeft.length === 1 ? 'is' : 'are'} in a closed period, so the shares for{' '}
          {event.closedDaysLeft.length === 1 ? 'that day' : 'those days'} were left as they were. Someone who may close periods can have them worked out
          again on the battery's Production page.
        </p>
      )}

      <div className={isDrilling ? 'space-y-6' : 'grid gap-6 lg:grid-cols-[5fr_4fr]'}>
        <section className="rounded-xl border border-slate-200 bg-white p-6" aria-label="Event">
          <dl className={isDrilling ? 'grid grid-cols-[10rem_1fr] gap-x-4 gap-y-1.5 text-sm lg:grid-cols-[10rem_1fr_10rem_1fr]' : 'grid grid-cols-[10rem_1fr] gap-x-4 gap-y-1.5 text-sm'}>
            {facts
              .filter(([, value]) => value != null && value !== '')
              .map(([label, value]) => (
                <div key={label} className="contents">
                  <dt className="text-slate-500">{label}</dt>
                  <dd className="whitespace-pre-line text-slate-900">{value}</dd>
                </div>
              ))}
          </dl>
        </section>

        {isDrilling && (
          <DrillingJobCards
            wellId={wellId}
            eventId={event.id}
            summary={event.summary}
            days={days}
            canEdit={canEdit}
            canDelete={canDeleteWells}
            onAddDay={() => setOpen({ kind: 'day' })}
            onEditDay={(day) => setOpen({ kind: 'day', day })}
            onDeleteDay={(day) => setOpen({ kind: 'delete-day', day })}
          />
        )}
        {!isDrilling && <Section
          title="Daily log"
          actions={
            canEdit && (
              <Button size="sm" variant="outline" onClick={() => setOpen({ kind: 'day' })}>
                Add a day
              </Button>
            )
          }
        >
          {days.length === 0 ? (
            <p className="text-sm text-slate-600">No work has been logged.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Date</TableHead>
                  <TableHead className="text-right">Hours</TableHead>
                  <TableHead>What was done</TableHead>
                  {(canEdit || canDeleteWells) && <TableHead className="text-right">Actions</TableHead>}
                </TableRow>
              </TableHeader>
              <TableBody>
                {days.map((day) => (
                  <TableRow key={day.id}>
                    <TableCell className="whitespace-nowrap align-top">{formatDate(day.workDate)}</TableCell>
                    <TableCell className="text-right align-top tabular-nums">{formatHours(day.hours)}</TableCell>
                    <TableCell className="whitespace-pre-line">{day.narrative ?? ''}</TableCell>
                    {(canEdit || canDeleteWells) && (
                      <TableCell className="text-right align-top">
                        <RowActions
                          what={formatDate(day.workDate)}
                          canEdit={canEdit}
                          // A line of the log is part of the event: whoever keeps the event may take a line out.
                          canDelete={canEdit && canDeleteWells}
                          onEdit={() => setOpen({ kind: 'day', day })}
                          onDelete={() => setOpen({ kind: 'delete-day', day })}
                        />
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </Section>}
      </div>

      {canSeeCosts && (
        <CostsCard
          eventId={event.id}
          summary={event.summary}
          wellName={event.wellName}
          byClass={
            isDrilling ? (drillingJob?.costsByClass ?? []).map((x) => ({ label: x.class == null ? 'No class' : drillingClassLabels[x.class], amount: x.amount })) : undefined
          }
        />
      )}

      {open?.kind === 'edit' && <EventDialog wellId={wellId} event={event} fieldOnly={fieldOnly} onClose={close} />}
      {open?.kind === 'day' && <DayDialog eventId={event.id} summary={event.summary} day={open.day} hoursFromLog={isDrilling} onClose={close} />}
      {open?.kind === 'delete' && (
        <ConfirmDialog
          title={`Delete ${event.summary}?`}
          description={
            isDrilling
              ? `The job is removed with its daily reports, time logs and bits.${costsGoing(eventLines, costs?.spent ?? 0)} This cannot be undone from the screen.`
              : event.downFrom
              ? `The event and its log are removed, and the open days its downtime covered are allocated again as if the well had been up.${costsGoing(eventLines, costs?.spent ?? 0)} This cannot be undone from the screen.`
              : `The event and its log are removed.${costsGoing(eventLines, costs?.spent ?? 0)} This cannot be undone from the screen.`
          }
          confirmLabel="Delete"
          error={remove.error}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(event.id, { onSuccess: () => navigate({ to: '/wells/$wellId/events', params: { wellId } }) })}
          onClose={close}
        />
      )}
      {open?.kind === 'delete-day' && (
        <ConfirmDialog
          title={`Delete the log for ${formatDate(open.day.workDate)}?`}
          description={`${isDrilling ? 'The day is removed from the job with its drilling figures, time log and bit runs.' : "The line is removed from the event's log."}${(() => {
            const day = costs?.days.find((x) => x.dayId === open.day.id)
            return costsGoing(day?.lines.length ?? 0, day?.total ?? 0)
          })()} This cannot be undone from the screen.`}
          confirmLabel="Delete"
          error={removeDay.error}
          busy={removeDay.isPending}
          onConfirm={() => removeDay.mutate(open.day.id, { onSuccess: close })}
          onClose={close}
        />
      )}
    </div>
  )
}

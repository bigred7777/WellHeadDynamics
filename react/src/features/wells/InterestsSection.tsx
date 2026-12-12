import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { TextField } from '@/components/ui/form-fields'
import { Label } from '@/components/ui/label'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { usePermission } from '@/lib/permissions'
import { useCorrectInterest, useDeleteInterest, useRecordInterest, type Completion, type InterestEntry } from './api'
import { formatDate, todayIso } from './format'

/** A fraction as the percentage people say: 0.7175 is "71.75%". Nothing for nothing. */
const percent = (value: number | null) => (value === null ? '' : `${(value * 100).toLocaleString('en-US', { maximumFractionDigits: 6 })}%`)

type Open = { kind: 'record' } | { kind: 'correct'; entry: InterestEntry } | { kind: 'delete'; entry: InterestEntry }

/**
 * A completion's share of what it makes, by date: the interests in force today, since when, and the
 * entries behind them. Each day's net volume uses the interests in force that day, so a change is
 * recorded as a new entry from its date, and an entry is corrected only when it was wrong.
 */
export function InterestsSection({ wellId, completion }: { wellId: string; completion: Completion }) {
  const canEdit = usePermission('WellStrap.Wells.Edit')
  const [open, setOpen] = useState<Open | null>(null)
  const remove = useDeleteInterest(wellId, completion.id)
  const heading = `interests-${completion.id}`
  const close = () => setOpen(null)

  return (
    <section aria-labelledby={heading} className="mt-6">
      <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
        <h3 id={heading} className="text-sm font-semibold text-slate-700">
          Interests
        </h3>
        {canEdit && (
          <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'record' })}>
            Record a change of interest
          </Button>
        )}
      </div>

      {completion.interests.length === 0 ? (
        <p className="text-sm text-slate-500">No interests entered.</p>
      ) : (
        <>
          <dl className="mb-4 grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-4">
            {(
              [
                ['Working interest', percent(completion.workingInterest)],
                ['Net oil interest', percent(completion.netOilInterest)],
                ['Net gas interest', percent(completion.netGasInterest)],
                ['Since', completion.interestsSince ? formatDate(completion.interestsSince) : ''],
              ] as const
            ).map(([label, value]) => (
              <div key={label}>
                <dt className="text-xs font-medium tracking-wide text-slate-500 uppercase">{label}</dt>
                <dd className="min-h-5 text-sm text-slate-900">{value}</dd>
              </div>
            ))}
          </dl>
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>From</TableHead>
                <TableHead>Working</TableHead>
                <TableHead>Net oil</TableHead>
                <TableHead>Net gas</TableHead>
                <TableHead>Comments</TableHead>
                {canEdit && <TableHead className="text-right">Actions</TableHead>}
              </TableRow>
            </TableHeader>
            <TableBody>
              {completion.interests.map((entry) => (
                <TableRow key={entry.id}>
                  <TableCell className="whitespace-nowrap">{formatDate(entry.effectiveDate)}</TableCell>
                  <TableCell>{percent(entry.workingInterest)}</TableCell>
                  <TableCell>{percent(entry.netOilInterest)}</TableCell>
                  <TableCell>{percent(entry.netGasInterest)}</TableCell>
                  <TableCell className="max-w-xs text-slate-600">{entry.comments}</TableCell>
                  {canEdit && (
                    <TableCell className="space-x-2 text-right whitespace-nowrap">
                      <Button
                        variant="outline"
                        size="sm"
                        aria-label={`Correct the interests from ${formatDate(entry.effectiveDate)}`}
                        onClick={() => setOpen({ kind: 'correct', entry })}
                      >
                        Correct
                      </Button>
                      <Button
                        variant="outline"
                        size="sm"
                        aria-label={`Delete the interests from ${formatDate(entry.effectiveDate)}`}
                        onClick={() => setOpen({ kind: 'delete', entry })}
                      >
                        Delete
                      </Button>
                    </TableCell>
                  )}
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <p className="mt-2 text-xs text-slate-500">
            Each day's net volume uses the interests in force that day. Correcting an entry changes the net figures for every day it covers.
          </p>
        </>
      )}

      {open?.kind === 'record' && <InterestDialog wellId={wellId} completion={completion} onClose={close} />}
      {open?.kind === 'correct' && <InterestDialog wellId={wellId} completion={completion} entry={open.entry} onClose={close} />}
      {open?.kind === 'delete' && (
        <ConfirmDialog
          title={`Delete the interests from ${formatDate(open.entry.effectiveDate)}?`}
          description="Net figures from that day will use the entry before it. Delete an entry only if it should never have been recorded."
          confirmLabel="Delete entry"
          error={remove.error}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(open.entry.id, { onSuccess: close })}
          onClose={close}
        />
      )}
    </section>
  )
}

const text = (value: number | null) => (value === null ? '' : String(value))
const fractionOrNull = (value: string) => (value.trim() === '' ? null : Number(value))

/**
 * Records a change of interest from a date, or corrects an entry. A new change starts from the
 * interests in force, since a change usually moves one of them and keeps the rest.
 */
function InterestDialog({
  wellId,
  completion,
  entry,
  onClose,
}: {
  wellId: string
  completion: Completion
  /** The entry to correct. Leave out to record a change. */
  entry?: InterestEntry
  onClose: () => void
}) {
  const record = useRecordInterest(wellId, completion.id)
  const correct = useCorrectInterest(wellId, completion.id)
  const save = entry ? correct : record
  const [effectiveDate, setEffectiveDate] = useState(entry?.effectiveDate ?? todayIso())
  const [working, setWorking] = useState(text(entry ? entry.workingInterest : completion.workingInterest))
  const [netOil, setNetOil] = useState(text(entry ? entry.netOilInterest : completion.netOilInterest))
  const [netGas, setNetGas] = useState(text(entry ? entry.netGasInterest : completion.netGasInterest))
  const [comments, setComments] = useState(entry?.comments ?? '')
  const fraction = { type: 'number', step: 'any', min: 0, max: 1, inputMode: 'decimal', placeholder: '0.875' } as const

  // Net is worked out when asked, so an entry dated into closed days changes what those days show.
  const intoClosed = completion.closedThrough !== null && effectiveDate !== '' && effectiveDate <= completion.closedThrough

  function submit(event: FormEvent) {
    event.preventDefault()
    const input = {
      effectiveDate,
      workingInterest: fractionOrNull(working),
      netOilInterest: fractionOrNull(netOil),
      netGasInterest: fractionOrNull(netGas),
      comments: comments.trim() || null,
    }
    if (entry) {
      correct.mutate({ ...input, entryId: entry.id }, { onSuccess: onClose })
    } else {
      record.mutate(input, { onSuccess: onClose })
    }
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-w-2xl">
        <DialogHeader>
          <DialogTitle>{entry ? `Correct the entry from ${formatDate(entry.effectiveDate)}` : 'Record a change of interest'}</DialogTitle>
          <DialogDescription>
            {entry
              ? 'Use this when the entry itself was wrong. For a change of ownership, record a change instead.'
              : 'The interests from a date. The entry before it applies up to the day before.'}
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          {intoClosed && (
            <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
              Gauging at {completion.closedBatteryName} is closed through {formatDate(completion.closedThrough!)}. Net figures for the closed days from{' '}
              {formatDate(effectiveDate)} will change. Gross figures will not.
            </p>
          )}
          <TextField id="interest-from" label="From" type="date" required max={todayIso()} value={effectiveDate} onChange={setEffectiveDate} />
          <div className="grid gap-4 sm:grid-cols-3">
            <TextField id="interest-working" label="Working interest (0 to 1)" {...fraction} value={working} onChange={setWorking} />
            <TextField id="interest-net-oil" label="Net oil interest (0 to 1)" {...fraction} value={netOil} onChange={setNetOil} />
            <TextField id="interest-net-gas" label="Net gas interest (0 to 1)" {...fraction} value={netGas} onChange={setNetGas} />
          </div>
          <div>
            <Label htmlFor="interest-comments">Comments</Label>
            <textarea
              id="interest-comments"
              rows={2}
              maxLength={2000}
              className="w-full rounded-md border border-slate-300 px-3 py-2 text-sm shadow-sm focus:outline-2 focus:outline-offset-1 focus:outline-brand-600"
              value={comments}
              onChange={(e) => setComments(e.target.value)}
            />
          </div>
          <ErrorMessage error={save.error} />
          <DialogFooter>
            <Button variant="outline" onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={save.isPending}>
              Save
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

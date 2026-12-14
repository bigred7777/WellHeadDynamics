import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { SelectField, TextField } from '@/components/ui/form-fields'
import { Label } from '@/components/ui/label'
import { useStatuses } from '@/features/setup/api'
import { usePermission } from '@/lib/permissions'
import { useChangeStatus, type Completion } from './api'
import { todayIso } from './format'
import { LeaveAccessDialog } from './LeaveAccessDialog'

/**
 * A new status for a completion, for someone who may change a well's status and not edit the well.
 * It asks for a date, a status and a comment; the well keeps its battery, route and people.
 */
export function ChangeStatusDialog({
  wellId,
  wellName,
  completion,
  onClose,
}: {
  wellId: string
  wellName: string
  completion: Completion
  onClose: () => void
}) {
  const canEdit = usePermission('WellStrap.Wells.Edit')
  const statuses = useStatuses()
  const change = useChangeStatus(wellId, completion.id)
  const [effectiveDate, setEffectiveDate] = useState(todayIso)
  const [statusId, setStatusId] = useState('')
  const [comments, setComments] = useState('')

  // The server lists only statuses in use. Of those: not the one the well is in, and, for someone
  // who may only change status, only the ones left open to them in Setup.
  const offered = (statuses.data ?? []).filter(
    (x) => x.isActive && x.id !== completion.current.status.id && (canEdit || x.statusOnlyMaySet),
  )

  function submit(event: FormEvent) {
    event.preventDefault()
    change.mutate({ effectiveDate, statusId, comments: comments.trim() || null }, { onSuccess: onClose })
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Change status · {wellName}</DialogTitle>
          <DialogDescription>The well keeps its battery, route and people. Only its status changes, from the date you give.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4">
          <ErrorMessage error={statuses.error} />
          <TextField id="status-from" label="From" type="date" required max={todayIso()} value={effectiveDate} onChange={setEffectiveDate} />
          <SelectField id="status-to" label="Status" required empty="Choose a status" value={statusId} onChange={setStatusId}>
            {offered.map((x) => (
              <option key={x.id} value={x.id}>
                {x.name}
              </option>
            ))}
          </SelectField>
          <div>
            <Label htmlFor="status-comments">Comments</Label>
            <textarea
              id="status-comments"
              rows={2}
              maxLength={2000}
              className="w-full rounded-md border border-slate-300 px-3 py-2 text-sm shadow-sm focus:outline-2 focus:outline-offset-1 focus:outline-brand-600"
              value={comments}
              onChange={(e) => setComments(e.target.value)}
            />
          </div>
          {!change.leavesAccess && <ErrorMessage error={change.error} />}
          <DialogFooter>
            <Button variant="outline" onClick={onClose}>
              Cancel
            </Button>
            <Button type="submit" disabled={change.isPending}>
              Change status
            </Button>
          </DialogFooter>
        </form>
        <LeaveAccessDialog mutation={change} wellName={wellName} />
      </DialogContent>
    </Dialog>
  )
}

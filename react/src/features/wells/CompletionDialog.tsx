import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { FormError } from '@/components/ui/field-error'
import { terms } from '@/lib/terms'
import { useSaveCompletion, type Completion } from './api'
import { AssignmentFields, emptyAssignment, formToAssignment } from './AssignmentFields'
import { CompletionFormFields, completionToForm, formToCompletion } from './WellFormFields'

interface Props {
  wellId: string
  /** The wellbore a new completion goes into. */
  wellboreId: string
  /** The completion to edit. Leave out to add one. */
  completion?: Completion
  onClose: () => void
}

/** A completion's own fields. A new one also needs its first status and assignment. */
export function CompletionDialog({ wellId, wellboreId, completion, onClose }: Props) {
  const [form, setForm] = useState(completionToForm(completion))
  const [assignment, setAssignment] = useState(emptyAssignment)
  const save = useSaveCompletion(wellId)
  const noun = terms.completion.toLowerCase()

  function submit(event: FormEvent) {
    event.preventDefault()
    const fields = formToCompletion(form)
    save.mutate(
      completion
        ? { ...fields, completionId: completion.id }
        : { ...fields, wellboreId, firstAssignment: formToAssignment(assignment) },
      { onSuccess: onClose },
    )
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-w-2xl">
        <DialogHeader>
          <DialogTitle>{completion ? `Edit ${noun} ${completion.number}` : `Add a ${noun}`}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-6">
          <CompletionFormFields
            idPrefix="completion"
            value={form}
            onChange={setForm}
            error={save.error}
            keepFieldId={completion?.fieldId}
            withInterests={!completion}
          />
          {!completion && (
            <p className="text-xs text-slate-500">
              The interests entered here become its first entry of interests, dated with its first status. Later changes are recorded on the well.
            </p>
          )}
          {!completion && (
            <fieldset>
              <legend className="mb-3 text-sm font-semibold text-slate-900">Status and assignment</legend>
              <AssignmentFields idPrefix="first" value={assignment} onChange={setAssignment} error={save.error} />
            </fieldset>
          )}
          <FormError error={save.error} fields={completion ? [] : ['workingInterest', 'effectiveDate']} />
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

import { useState } from 'react'
import { SelectField, TextField } from '@/components/ui/form-fields'
import { listKinds, useListItems } from '@/features/setup/api'
import { numeric, RecordDialog } from '../detail/RecordDialog'
import { numberOrNull, textOrNull } from '../format'
import { categoryLabels, eventCategories, useSaveEvent, useSaveFieldEvent, type EventCategory, type WellEventDetail } from './api'
import { useWell } from '../api'
import { ownerTitle } from '../detail/format'
import { expenseClassLabels } from './costs/api'
import { joinTime, splitTime } from './format'
import { TimeFields, useReasonOptions } from './MarkDialogs'

interface Props {
  wellId: string
  /** The event being changed; left out to add one. */
  event?: WellEventDetail
  /** Only what is entered from the field: the two times, the reason and the comments. */
  fieldOnly?: boolean
  onClose: () => void
}

/**
 * The whole of an event, for someone who may edit wells; or, for someone with field entry only, the
 * four things that are entered from the field, sent to their own address so nothing else can change.
 */
export function EventDialog({ wellId, event, fieldOnly = false, onClose }: Props) {
  const down = splitTime(event?.downFrom)
  const back = splitTime(event?.backOn)
  const [summary, setSummary] = useState(event?.summary ?? '')
  const [category, setCategory] = useState(String(event?.category ?? eventCategories.subsurface))
  const [reasonId, setReasonId] = useState(event?.reasonId ?? '')
  const [statusId, setStatusId] = useState(event?.statusId ?? '')
  const [downDate, setDownDate] = useState(down.date)
  const [downTime, setDownTime] = useState(down.time)
  const [backDate, setBackDate] = useState(back.date)
  const [backTime, setBackTime] = useState(back.time)
  const [workStarted, setWorkStarted] = useState(event?.workStarted ?? '')
  const [workEnded, setWorkEnded] = useState(event?.workEnded ?? '')
  const [contractor, setContractor] = useState(event?.contractor ?? '')
  const [whatFailedId, setWhatFailedId] = useState(event?.whatFailedId ?? '')
  const [failureCauseId, setFailureCauseId] = useState(event?.failureCauseId ?? '')
  const [failureDepth, setFailureDepth] = useState(event?.failureDepth == null ? '' : String(event.failureDepth))
  const [comments, setComments] = useState(event?.comments ?? '')
  const [expenseClass, setExpenseClass] = useState(event?.expenseClass == null ? '' : String(event.expenseClass))
  const [wellboreId, setWellboreId] = useState(event?.drilling?.wellboreId ?? '')
  const [rig, setRig] = useState(event?.drilling?.rig ?? '')
  const [supervisor, setSupervisor] = useState(event?.drilling?.supervisor ?? '')
  const [proposedDepth, setProposedDepth] = useState(event?.drilling?.proposedDepth == null ? '' : String(event.drilling.proposedDepth))
  const drilling = Number(category) === eventCategories.drilling
  // The well is read only for a drilling job's wellbore picker.
  const wellbores = useWell(wellId, drilling && !fieldOnly).data?.wellbores ?? []
  // A well with one wellbore needs no choosing.
  const chosenWellbore = wellboreId || (wellbores.length === 1 ? wellbores[0].id : '')

  /** Drilling a well is capital until someone says otherwise; a job has no down time to carry over. */
  function changeCategory(next: string) {
    if (Number(next) === eventCategories.drilling && !drilling && expenseClass === '') {
      setExpenseClass('3')
    }

    setCategory(next)
  }
  const statuses = useListItems(listKinds.eventStatus, !fieldOnly).data ?? []
  const failedItems = useListItems(listKinds.failedItem, !fieldOnly).data ?? []
  const failureCauses = useListItems(listKinds.failureCause, !fieldOnly).data ?? []

  /**
   * The entries of a failure list that may be picked, in the tenant's order: the active ones, and the
   * one this event already has if it has since been made inactive, which says so.
   */
  const picks = (entries: typeof failedItems, own: string | null | undefined) =>
    entries
      .filter((x) => x.isActive || x.id === own)
      .map((x) => (
        <option key={x.id} value={x.id}>
          {x.isActive ? x.name : `${x.name} (no longer offered)`}
        </option>
      ))
  const reasons = useReasonOptions(event?.reasonId)
  const save = useSaveEvent(wellId)
  const saveField = useSaveFieldEvent(event?.id ?? '')
  const used = fieldOnly ? saveField : save

  const field = { downFrom: joinTime(downDate, downTime), backOn: joinTime(backDate, backTime), reasonId: textOrNull(reasonId), comments: textOrNull(comments) }

  function submit() {
    if (fieldOnly) {
      saveField.mutate(field, { onSuccess: onClose })
      return
    }

    save.mutate(
      {
        id: event?.id,
        category: Number(category) as EventCategory,
        summary: summary.trim(),
        // A drilling job has no down time, reason or failure: what was typed for another category is not sent.
        reasonId: drilling ? null : field.reasonId,
        statusId: textOrNull(statusId),
        downFrom: drilling ? null : field.downFrom,
        backOn: drilling ? null : field.backOn,
        workStarted: textOrNull(workStarted),
        workEnded: textOrNull(workEnded),
        contractor: textOrNull(contractor),
        whatFailedId: drilling ? null : textOrNull(whatFailedId),
        failureCauseId: drilling ? null : textOrNull(failureCauseId),
        failureDepth: drilling ? null : numberOrNull(failureDepth),
        comments: field.comments,
        expenseClass: expenseClass === '' ? null : (Number(expenseClass) as 1 | 2 | 3),
        drilling: drilling
          ? { wellboreId: chosenWellbore, rig: textOrNull(rig), supervisor: textOrNull(supervisor), proposedDepth: numberOrNull(proposedDepth) }
          : null,
      },
      { onSuccess: onClose },
    )
  }

  const times = (
    <>
      <TimeFields id="event-down" label="Down from" date={downDate} time={downTime} onDate={setDownDate} onTime={setDownTime} />
      <TimeFields id="event-back" label="Back on" date={backDate} time={backTime} onDate={setBackDate} onTime={setBackTime} />
    </>
  )
  const reason = (
    <SelectField id="event-reason" label="Reason" value={reasonId} onChange={setReasonId} empty="">
      {reasons}
    </SelectField>
  )
  const notes = <TextField id="event-comments" label="Comments" maxLength={2000} value={comments} onChange={setComments} />

  return (
    <RecordDialog
      title={event ? (fieldOnly ? 'Edit times and reason' : 'Edit event') : 'Add an event'}
      description={
        fieldOnly
          ? 'When the well went down and came back on, and why. The rest of the event is kept by someone who may edit wells.'
          : drilling
            ? 'A drilling job. Each day added to it is a daily drilling report.'
            : 'What happened to the well. Leave the down time empty if it kept producing.'
      }
      error={used.error}
      fields={[]}
      busy={used.isPending}
      wide={!fieldOnly}
      onClose={onClose}
      onSubmit={submit}
    >
      {fieldOnly ? (
        <>
          {times}
          {reason}
          {notes}
        </>
      ) : (
        <>
          <TextField id="event-summary" label="Summary" required maxLength={120} value={summary} onChange={setSummary} />
          <div className="grid grid-cols-3 gap-4">
            <SelectField id="event-category" label="Category" value={category} onChange={changeCategory}>
              {Object.entries(categoryLabels).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </SelectField>
            {!drilling && reason}
            <SelectField id="event-status" label="Status" value={statusId} onChange={setStatusId} empty="">
              {statuses
                .filter((x) => x.isActive || x.id === event?.statusId)
                .map((x) => (
                  <option key={x.id} value={x.id}>
                    {x.name}
                  </option>
                ))}
            </SelectField>
          </div>
          {!drilling && <div className="grid grid-cols-2 gap-4">{times}</div>}
          {drilling && (
            <div className="grid grid-cols-2 gap-4">
              <SelectField id="event-wellbore" label="Wellbore" required value={chosenWellbore} onChange={setWellboreId} empty="">
                {wellbores.map((x) => (
                  <option key={x.id} value={x.id}>
                    {ownerTitle('Wellbore', x.number, x.name)}
                  </option>
                ))}
              </SelectField>
              <TextField id="event-proposed-depth" label="Proposed depth (ft)" {...numeric} value={proposedDepth} onChange={setProposedDepth} />
            </div>
          )}
          <div className="grid grid-cols-3 gap-4">
            <TextField id="event-work-started" label="Work started" type="date" value={workStarted} onChange={setWorkStarted} />
            <TextField id="event-work-ended" label="Work ended" type="date" value={workEnded} onChange={setWorkEnded} />
            <TextField id="event-contractor" label={drilling ? 'Rig contractor' : 'Rig or contractor'} maxLength={80} value={contractor} onChange={setContractor} />
          </div>
          {drilling ? (
            <div className="grid grid-cols-2 gap-4">
              <TextField id="event-rig" label="Rig" maxLength={40} value={rig} onChange={setRig} />
              <TextField id="event-supervisor" label="Supervisor" maxLength={80} value={supervisor} onChange={setSupervisor} />
            </div>
          ) : (
            <div className="grid grid-cols-3 gap-4">
              <SelectField id="event-failed" label="What failed" value={whatFailedId} onChange={setWhatFailedId} empty="">
                {picks(failedItems, event?.whatFailedId)}
              </SelectField>
              <SelectField id="event-cause" label="Cause" value={failureCauseId} onChange={setFailureCauseId} empty="">
                {picks(failureCauses, event?.failureCauseId)}
              </SelectField>
              <TextField id="event-depth" label="Depth (ft)" {...numeric} value={failureDepth} onChange={setFailureDepth} />
            </div>
          )}
          <SelectField id="event-class" label="Expense class" value={expenseClass} onChange={setExpenseClass} empty="Not set" help="How the job's cost is budgeted.">
            {Object.entries(expenseClassLabels).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </SelectField>
          {notes}
        </>
      )}
    </RecordDialog>
  )
}

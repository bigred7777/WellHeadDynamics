import { useNavigate, useParams } from '@tanstack/react-router'
import { useState, type ReactNode } from 'react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { usePermission } from '@/lib/permissions'
import { terms } from '@/lib/terms'
import {
  depthReferences,
  useDeleteAssignment,
  useDeleteCompletion,
  useDeleteWellbore,
  useWell,
  type Assignment,
  type Completion,
  type Wellbore,
  type WellOverview,
} from './api'
import { AssignmentDialog } from './AssignmentDialog'
import { ChangeStatusDialog } from './ChangeStatusDialog'
import { CompletionDialog } from './CompletionDialog'
import { DeleteWellDialog } from './DeleteWellDialog'
import { formatApiNumber, formatDate, wellName } from './format'
import { PartnersCard } from './PartnersCard'
import { HistoryTable, RefName } from './HistoryTable'
import { InterestsSection } from './InterestsSection'
import { IdentificationDialog } from './IdentificationDialog'
import { LeaveAccessDialog } from './LeaveAccessDialog'
import { LocationDialog } from './LocationDialog'
import { StatusBadge } from './StatusBadge'
import { WellboreDialog } from './WellboreDialog'
import { useWellDetail } from './detail/api'
import { footed } from './surveys/labels'
import { Projected } from './surveys/Tvd'

function Card({ title, actions, children }: { title: string; actions?: ReactNode; children: ReactNode }) {
  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6" aria-label={title}>
      <div className="mb-4 flex items-center justify-between gap-4">
        <h2 className="text-base font-semibold text-slate-900">{title}</h2>
        <div className="flex gap-2">{actions}</div>
      </div>
      {children}
    </section>
  )
}

/** A label and its value. Left out entirely when there is no value, so cards stay short. */
function Fact({ label, children }: { label: string; children: ReactNode }) {
  if (children === null || children === undefined || children === '' || children === false) {
    return null
  }

  return (
    <div>
      <dt className="text-xs font-medium tracking-wide text-slate-500 uppercase">{label}</dt>
      <dd className="text-sm text-slate-900">{children}</dd>
    </div>
  )
}

const feet = (value: number | null) => (value === null ? null : `${value.toLocaleString('en-US')} ft`)

type Open =
  | { kind: 'identification' }
  | { kind: 'wellbore'; wellbore?: Wellbore }
  | { kind: 'location'; wellbore: Wellbore }
  | { kind: 'completion'; wellboreId: string; completion?: Completion }
  | { kind: 'record'; completion: Completion }
  | { kind: 'status'; completion: Completion }
  | { kind: 'correct'; completion: Completion; entry: Assignment }
  | { kind: 'delete-well' }
  | { kind: 'delete-wellbore'; wellbore: Wellbore }
  | { kind: 'delete-completion'; completion: Completion }
  | { kind: 'delete-entry'; completion: Completion; entry: Assignment }

function CompletionCard({
  well,
  wellbore,
  completion,
  canEdit,
  canChangeStatus,
  canDelete,
  onOpen,
}: {
  well: WellOverview
  wellbore: Wellbore
  completion: Completion
  canEdit: boolean
  /** May change the status and nothing else. Someone who may edit has the full dialog instead. */
  canChangeStatus: boolean
  canDelete: boolean
  onOpen: (open: Open) => void
}) {
  const current = completion.current
  const several = well.wellbores.length > 1
  const title = [
    `${terms.completion} ${completion.number}`,
    completion.name,
    several ? `wellbore ${wellbore.number}` : null,
  ]
    .filter(Boolean)
    .join(' · ')

  return (
    <Card
      title={title}
      actions={
        <>
          {canEdit && (
            <>
              <Button size="sm" onClick={() => onOpen({ kind: 'record', completion })}>
                Record a change
              </Button>
              <Button variant="outline" size="sm" onClick={() => onOpen({ kind: 'completion', wellboreId: wellbore.id, completion })}>
                Edit
              </Button>
            </>
          )}
          {canChangeStatus && !canEdit && (
            <Button size="sm" onClick={() => onOpen({ kind: 'status', completion })}>
              Change status
            </Button>
          )}
          {canDelete && wellbore.completions.length > 1 && (
            <Button variant="outline" size="sm" onClick={() => onOpen({ kind: 'delete-completion', completion })}>
              Delete
            </Button>
          )}
        </>
      }
    >
      <dl className="mb-6 grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-4">
        <Fact label="Status">
          <StatusBadge code={current.status.code} name={current.status.name} />
        </Fact>
        <Fact label="Since">{formatDate(current.effectiveDate)}</Fact>
        <Fact label="Class">{current.class && <RefName value={current.class} />}</Fact>
        <Fact label="Lift type">{current.liftType && <RefName value={current.liftType} />}</Fact>
        <Fact label="Battery">{current.battery && <RefName value={current.battery} />}</Fact>
        <Fact label="Route">{current.route && <RefName value={current.route} />}</Fact>
        <Fact label="Foreman">{current.foreman && <RefName value={current.foreman} />}</Fact>
        <Fact label="Superintendent">{current.superintendent && <RefName value={current.superintendent} />}</Fact>
        <Fact label="Engineer">{current.engineer && <RefName value={current.engineer} />}</Fact>
        <Fact label="Area office">{current.areaOffice && <RefName value={current.areaOffice} />}</Fact>
        <Fact label="Field">{completion.field && <RefName value={completion.field} />}</Fact>
        <Fact label="Oil gravity">{completion.oilGravity !== null && `${completion.oilGravity} °API`}</Fact>
        <Fact label="Regulatory ID">{completion.regulatoryId}</Fact>
        <Fact label="Comments">{completion.comments}</Fact>
      </dl>

      <h3 className="mb-2 text-sm font-semibold text-slate-700">History</h3>
      <HistoryTable
        history={completion.history}
        onCorrect={canEdit ? (entry) => onOpen({ kind: 'correct', completion, entry }) : undefined}
        onDelete={canDelete ? (entry) => onOpen({ kind: 'delete-entry', completion, entry }) : undefined}
      />

      <InterestsSection wellId={well.id} completion={completion} />
    </Card>
  )
}

/** Runs one of the three small deletions and shows the server's refusal if there is one. */
function DeleteParts({ well, open, onClose }: { well: WellOverview; open: Open; onClose: () => void }) {
  const completionId = 'completion' in open && open.completion ? open.completion.id : ''
  const removeWellbore = useDeleteWellbore(well.id)
  const removeCompletion = useDeleteCompletion(well.id)
  const removeEntry = useDeleteAssignment(well.id, completionId)

  if (open.kind === 'delete-wellbore') {
    return (
      <>
        <ConfirmDialog
          title={`Delete wellbore ${open.wellbore.number}?`}
          description={`This deletes the wellbore with its ${terms.completions.toLowerCase()} and their history.`}
          confirmLabel="Delete wellbore"
          error={removeWellbore.error}
          busy={removeWellbore.isPending}
          onConfirm={() => removeWellbore.mutate(open.wellbore.id, { onSuccess: onClose })}
          onClose={onClose}
        />
        <LeaveAccessDialog mutation={removeWellbore} wellName={wellName(well.lease.name, well.wellNumber)} />
      </>
    )
  }

  if (open.kind === 'delete-completion') {
    return (
      <>
        <ConfirmDialog
          title={`Delete ${terms.completion.toLowerCase()} ${open.completion.number}?`}
          description="This deletes it with its history."
          confirmLabel={`Delete ${terms.completion.toLowerCase()}`}
          error={removeCompletion.error}
          busy={removeCompletion.isPending}
          onConfirm={() => removeCompletion.mutate(open.completion.id, { onSuccess: onClose })}
          onClose={onClose}
        />
        <LeaveAccessDialog mutation={removeCompletion} wellName={wellName(well.lease.name, well.wellNumber)} />
      </>
    )
  }

  if (open.kind === 'delete-entry') {
    return (
      <>
        <ConfirmDialog
          title={`Delete the entry of ${formatDate(open.entry.effectiveDate)}?`}
          description="Delete an entry only if it should never have been recorded. To record that something changed, add a new entry instead."
          confirmLabel="Delete entry"
          error={removeEntry.error}
          busy={removeEntry.isPending}
          onConfirm={() => removeEntry.mutate(open.entry.id, { onSuccess: onClose })}
          onClose={onClose}
        />
        <LeaveAccessDialog mutation={removeEntry} wellName={wellName(well.lease.name, well.wellNumber)} />
      </>
    )
  }

  return null
}

export function WellOverviewPage() {
  const { wellId } = useParams({ strict: false }) as { wellId: string }
  const navigate = useNavigate()
  const canEdit = usePermission('WellStrap.Wells.Edit')
  const canDelete = usePermission('WellStrap.Wells.Delete')
  const canChangeStatus = usePermission('WellStrap.Wells.Status')
  // Someone who enters field readings may correct how a wellbore is found, and nothing else about it.
  const canLocate = usePermission('WellStrap.Wells.FieldEntry') && !canEdit
  const [open, setOpen] = useState<Open | null>(null)
  const close = () => setOpen(null)

  const query = useWell(wellId)
  // What the surveys say of each wellbore, set beside the depths that were entered by hand. Never written back.
  const downhole = useWellDetail(wellId).data
  const surveyed = (wellboreId: string) => downhole?.wellbores.find((x) => x.id === wellboreId)
  const kicksOff = (wellboreId: string) => surveyed(wellboreId)?.path?.summary.kicksOffAbout
  const lands = (wellboreId: string) => surveyed(wellboreId)?.path?.summary.landsAbout

  if (query.isPending) {
    return <p role="status" className="text-sm text-slate-500">Loading well…</p>
  }

  // In the app the frame around this page has already shown a missing well; this covers a later failure.
  if (query.error || !query.data) {
    return <ErrorMessage error={query.error} />
  }

  const well = query.data
  const name = wellName(well.lease.name, well.wellNumber)

  return (
    <div className="space-y-6">
      <Card
        title="Identification"
        actions={
          canEdit && (
            <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'identification' })}>
              Edit identification
            </Button>
          )
        }
      >
        <dl className="grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-4">
          <Fact label="Lease">{well.lease.name}</Fact>
          <Fact label="Well number">{well.wellNumber}</Fact>
          <Fact label="Official well number">{well.officialWellNumber}</Fact>
          <Fact label="API number">{formatApiNumber(well.apiNumber)}</Fact>
          <Fact label="County">{well.county}</Fact>
          <Fact label="State">{well.state}</Fact>
          <Fact label="Company well ID">{well.companyWellId}</Fact>
          <Fact label="Regulatory ID">{well.regulatoryId}</Fact>
          <Fact label="Well group">{well.wellGroup && <RefName value={well.wellGroup} />}</Fact>
          <Fact label="Comments">{well.comments}</Fact>
        </dl>
      </Card>

      {well.wellbores.map((wellbore) => (
        <Card
          key={wellbore.id}
          title={['Wellbore ' + wellbore.number, wellbore.name].filter(Boolean).join(' · ')}
          actions={
            <>
              {canEdit && (
                <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'wellbore', wellbore })}>
                  Edit
                </Button>
              )}
              {canLocate && (
                <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'location', wellbore })}>
                  Location
                </Button>
              )}
              {canDelete && well.wellbores.length > 1 && (
                <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'delete-wellbore', wellbore })}>
                  Delete
                </Button>
              )}
            </>
          }
        >
          <dl className="grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-4">
            <Fact label="Type">{wellbore.isHorizontal ? <Badge variant="info">Horizontal</Badge> : 'Vertical'}</Fact>
            <Fact label="Total depth">
              {wellbore.totalDepth !== null && (
                <>
                  {feet(wellbore.totalDepth)}
                  {surveyed(wellbore.id)?.totalDepthTvd != null && (
                    <span className="block text-xs text-slate-500">
                      {footed(surveyed(wellbore.id)?.totalDepthTvd)} ft TVD
                      {surveyed(wellbore.id)?.totalDepthTvdIsProjected && <Projected />}
                    </span>
                  )}
                </>
              )}
            </Fact>
            <Fact label="Plug-back depth">{feet(wellbore.plugBackDepth)}</Fact>
            <Fact label="Depths measured from">{depthReferences.find((x) => x.value === wellbore.depthReference)?.label}</Fact>
            <Fact label="Ground elevation">{feet(wellbore.groundElevation)}</Fact>
            <Fact label="Kelly bushing above ground">{feet(wellbore.kellyBushingHeight)}</Fact>
            <Fact label="Kick-off point">
              {(wellbore.kickOffPoint !== null || kicksOff(wellbore.id) != null) && (
                <>
                  {wellbore.kickOffPoint !== null ? feet(wellbore.kickOffPoint) : 'not entered'}
                  {kicksOff(wellbore.id) != null && <span className="block text-xs text-slate-500">survey: kicks off about {footed(kicksOff(wellbore.id))} ft</span>}
                </>
              )}
            </Fact>
            <Fact label="End of curve">
              {(wellbore.endOfCurve !== null || lands(wellbore.id) != null) && (
                <>
                  {wellbore.endOfCurve !== null ? feet(wellbore.endOfCurve) : 'not entered'}
                  {lands(wellbore.id) != null && <span className="block text-xs text-slate-500">survey: lands about {footed(lands(wellbore.id))} ft</span>}
                </>
              )}
            </Fact>
            <Fact label="Spud date">{wellbore.spudDate ? formatDate(wellbore.spudDate) : null}</Fact>
            <Fact label="Reached TD on">{wellbore.totalDepthDate ? formatDate(wellbore.totalDepthDate) : null}</Fact>
            <Fact label="Proposed depth">{feet(wellbore.proposedDepth ?? null)}</Fact>
            <Fact label="Latitude, longitude">
              {wellbore.latitude !== null && wellbore.longitude !== null && `${wellbore.latitude}, ${wellbore.longitude}`}
            </Fact>
            <Fact label="Legal description">
              {[wellbore.section && `Sec. ${wellbore.section}`, wellbore.block && `Blk. ${wellbore.block}`, wellbore.survey, wellbore.footageCalls]
                .filter(Boolean)
                .join(', ')}
            </Fact>
            <Fact label="General location">{wellbore.generalLocation}</Fact>
            <Fact label="Driving directions">{wellbore.drivingDirections}</Fact>
            <Fact label="Comments">{wellbore.comments}</Fact>
          </dl>
          {canEdit && (
            <div className="mt-4">
              <Button variant="outline" size="sm" onClick={() => setOpen({ kind: 'completion', wellboreId: wellbore.id })}>
                Add a {terms.completion.toLowerCase()}
              </Button>
            </div>
          )}
        </Card>
      ))}

      {canEdit && (
        <div>
          <Button variant="outline" onClick={() => setOpen({ kind: 'wellbore' })}>
            Add a wellbore
          </Button>
        </div>
      )}

      <h2 className="text-lg font-semibold">{terms.completions}</h2>
      {well.wellbores.flatMap((wellbore) =>
        wellbore.completions.map((completion) => (
          <CompletionCard
            key={completion.id}
            well={well}
            wellbore={wellbore}
            completion={completion}
            canEdit={canEdit}
            canChangeStatus={canChangeStatus}
            canDelete={canDelete}
            onOpen={setOpen}
          />
        )),
      )}

      <PartnersCard wellId={well.id} wellName={wellName(well.lease.name, well.wellNumber)} />

      {canDelete && (
        <div className="border-t border-slate-200 pt-6">
          <Button variant="outline" onClick={() => setOpen({ kind: 'delete-well' })}>
            Delete well
          </Button>
        </div>
      )}

      {open?.kind === 'identification' && <IdentificationDialog well={well} onClose={close} />}
      {open?.kind === 'wellbore' && <WellboreDialog
          wellId={well.id}
          wellbore={open.wellbore}
          others={well.wellbores.filter((x) => x.id !== open.wellbore?.id)}
          onClose={close}
        />}
      {open?.kind === 'location' && <LocationDialog wellId={well.id} wellbore={open.wellbore} onClose={close} />}
      {open?.kind === 'completion' && (
        <CompletionDialog wellId={well.id} wellboreId={open.wellboreId} completion={open.completion} onClose={close} />
      )}
      {open?.kind === 'record' && <AssignmentDialog wellId={well.id} wellName={name} completion={open.completion} mode="record" onClose={close} />}
      {open?.kind === 'status' && <ChangeStatusDialog wellId={well.id} wellName={name} completion={open.completion} onClose={close} />}
      {open?.kind === 'correct' && (
        <AssignmentDialog wellId={well.id} wellName={name} completion={open.completion} mode="correct" entry={open.entry} onClose={close} />
      )}
      {open?.kind === 'delete-well' && (
        <DeleteWellDialog wellId={well.id} name={name} onClose={close} onDeleted={() => void navigate({ to: '/wells' })} />
      )}
      {open && open.kind.startsWith('delete-') && open.kind !== 'delete-well' && <DeleteParts well={well} open={open} onClose={close} />}
    </div>
  )
}

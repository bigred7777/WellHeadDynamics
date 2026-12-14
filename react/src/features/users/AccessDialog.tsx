import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { listKinds, useBatteries, useLeases, useListItems, useOperators, useStatuses } from '@/features/setup/api'
import { useAccessPreview, useSaveUserAccess, useUserAccess, type UserAccess } from './accessApi'
import { previewText } from './accessText'
import { MultiPicker, type PickerOption } from './MultiPicker'
import { WellPicker } from './WellPicker'

interface Props {
  user: { id: string; userName: string }
  onClose: () => void
}

/** Chooses whether a user sees everything in the tenant or only what is assigned to them, and what that is. */
export function AccessDialog({ user, onClose }: Props) {
  const saved = useUserAccess(user.id)

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Access for {user.userName}</DialogTitle>
          <DialogDescription>What this user can see and change. Permissions still decide what they may do there.</DialogDescription>
        </DialogHeader>
        <ErrorMessage error={saved.error} />
        {saved.isPending && <p role="status" className="text-sm text-slate-500">Loading…</p>}
        {saved.data && <AccessForm user={user} saved={saved.data} onClose={onClose} />}
      </DialogContent>
    </Dialog>
  )
}

type Field =
  | 'routeIds'
  | 'foremanIds'
  | 'superintendentIds'
  | 'batteryIds'
  | 'leaseIds'
  | 'operatorIds'
  | 'areaOfficeIds'
  | 'engineerIds'
  | 'wellGroupIds'
  | 'statusIds'

function AccessForm({ user, saved, onClose }: Props & { saved: UserAccess }) {
  const [access, setAccess] = useState(saved)
  const [asking, setAsking] = useState(false)
  const save = useSaveUserAccess(user.id)
  const preview = useAccessPreview(access.isLimited ? access : null)

  const limited = access.isLimited
  const routes = useListItems(listKinds.route, limited)
  const foremen = useListItems(listKinds.foreman, limited)
  const superintendents = useListItems(listKinds.superintendent, limited)
  const batteries = useBatteries()
  const leases = useLeases()
  const operators = useOperators()
  const areaOffices = useListItems(listKinds.areaOffice, limited)
  const engineers = useListItems(listKinds.engineer, limited)
  const wellGroups = useListItems(listKinds.wellGroup, limited)
  const statuses = useStatuses(limited)

  const nothing = [
    access.routeIds, access.foremanIds, access.superintendentIds, access.batteryIds, access.leaseIds, access.operatorIds,
    access.areaOfficeIds, access.engineerIds, access.wellGroupIds, access.statusIds, access.wellIds,
  ].every((x) => x.length === 0)

  function send() {
    save.mutate(access, { onSuccess: onClose, onSettled: () => setAsking(false) })
  }

  const picker = (label: string, addLabel: string, field: Field, options: PickerOption[] | undefined) => (
    <MultiPicker
      label={label}
      addLabel={addLabel}
      options={(options ?? []).map((x) => ({ id: x.id, name: x.name }))}
      value={access[field]}
      onChange={(value) => setAccess({ ...access, [field]: value })}
    />
  )

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        if (limited && nothing) {
          setAsking(true)
        } else {
          send()
        }
      }}
      className="space-y-4"
    >
      <fieldset className="space-y-2">
        <legend className="sr-only">What this user can see</legend>
        <label className="flex items-start gap-2 text-sm">
          <input type="radio" name="access" className="mt-1" checked={!limited} onChange={() => setAccess({ ...access, isLimited: false })} />
          <span className="font-medium">Everything in this tenant</span>
        </label>
        <label className="flex items-start gap-2 text-sm">
          <input type="radio" name="access" className="mt-1" checked={limited} onChange={() => setAccess({ ...access, isLimited: true })} />
          <span>
            <span className="font-medium">Only what is assigned</span>
            <span className="block text-slate-500">Wells and batteries reached by any of the assignments below.</span>
          </span>
        </label>
      </fieldset>

      {limited && (
        <>
          {picker('Routes', 'Add a route', 'routeIds', routes.data)}
          <div className="grid gap-4 sm:grid-cols-2">
            {picker('Foremen', 'Add a foreman', 'foremanIds', foremen.data)}
            {picker('Superintendents', 'Add a superintendent', 'superintendentIds', superintendents.data)}
            {picker('Batteries', 'Add a battery', 'batteryIds', batteries.data)}
            {picker('Leases', 'Add a lease', 'leaseIds', leases.data)}
          </div>
          <div>
            {picker('Operators', 'Add an operator', 'operatorIds', operators.data)}
            <p className="mt-1 text-xs text-slate-500">An operator gives every well on its leases and every battery it operates.</p>
          </div>
          <h3 className="border-t border-slate-200 pt-3 text-xs font-semibold tracking-wide text-slate-500 uppercase">More ways</h3>
          <div className="grid gap-4 sm:grid-cols-2">
            {picker('Area offices', 'Add an area office', 'areaOfficeIds', areaOffices.data)}
            {picker('Engineers', 'Add an engineer', 'engineerIds', engineers.data)}
            {picker('Well groups', 'Add a well group', 'wellGroupIds', wellGroups.data)}
            <div>
              {picker('Statuses', 'Add a status', 'statusIds', statuses.data)}
              <p className="mt-1 text-xs text-slate-500">Wells come and go as their status changes.</p>
            </div>
          </div>
          <WellPicker value={access.wells} onChange={(wells) => setAccess({ ...access, wells, wellIds: wells.map((x) => x.id) })} />
          <p role="status" className="rounded-md border border-indigo-200 bg-indigo-50 px-3 py-2 text-sm text-indigo-900">
            {preview.data ? previewText(preview.data) : 'Working out what this reaches…'}
          </p>
          <ErrorMessage error={preview.error} />
        </>
      )}

      <ErrorMessage error={save.error} />
      <DialogFooter>
        <Button type="button" variant="outline" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={save.isPending}>
          {save.isPending ? 'Saving…' : 'Save'}
        </Button>
      </DialogFooter>

      {asking && (
        <Dialog open onOpenChange={(open) => !open && setAsking(false)}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>This user will see no wells</DialogTitle>
              <DialogDescription>
                {user.userName} is limited and nothing is assigned. They will see empty lists until something is.
              </DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setAsking(false)}>
                Go back
              </Button>
              <Button type="button" disabled={save.isPending} onClick={send}>
                Save anyway
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}
    </form>
  )
}

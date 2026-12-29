import { useEffect, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { useAssignableRoles, useSaveUser, useUserRoleNames, type User } from './api'

interface Props {
  /** The user to edit. Leave out to create a new user. */
  user?: User
  open: boolean
  onOpenChange: (open: boolean) => void
}

export function UserDialog({ user, open, onOpenChange }: Props) {
  const isEdit = user !== undefined

  const [userName, setUserName] = useState(user?.userName ?? '')
  const [email, setEmail] = useState(user?.email ?? '')
  const [password, setPassword] = useState('')
  const [isActive, setIsActive] = useState(user?.isActive ?? true)
  const [locks, setLocks] = useState(user?.lockoutEnabled ?? true)
  const [roleNames, setRoleNames] = useState<string[]>([])

  const assignableRoles = useAssignableRoles()
  const heldRoles = useUserRoleNames(user?.id)
  const save = useSaveUser()

  // The roles the user already holds arrive after the dialog opens.
  useEffect(() => {
    if (heldRoles.data) {
      setRoleNames(heldRoles.data)
    }
  }, [heldRoles.data])

  // Saving an edit before the held roles have loaded would send an empty list and remove them all.
  const rolesReady = !isEdit || heldRoles.data !== undefined

  function toggleRole(name: string, checked: boolean) {
    setRoleNames((current) => (checked ? [...current, name] : current.filter((n) => n !== name)))
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    save.mutate(
      {
        id: user?.id,
        userName: userName.trim(),
        email: email.trim(),
        // Fields this dialog does not show are sent back unchanged, or the update would clear them.
        name: user?.name ?? null,
        surname: user?.surname ?? null,
        phoneNumber: user?.phoneNumber ?? null,
        lockoutEnabled: locks,
        isActive,
        roleNames,
        password: password ? password : undefined,
        concurrencyStamp: user?.concurrencyStamp,
      },
      { onSuccess: () => onOpenChange(false) },
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{isEdit ? `Edit ${user.userName}` : 'New user'}</DialogTitle>
        </DialogHeader>

        <form onSubmit={submit} className="space-y-4">
          <div>
            <Label htmlFor="user-name">User name</Label>
            <Input
              id="user-name"
              required
              maxLength={256}
              autoComplete="off"
              value={userName}
              onChange={(e) => setUserName(e.target.value)}
            />
          </div>

          <div>
            <Label htmlFor="user-email">Email</Label>
            <Input
              id="user-email"
              type="email"
              required
              maxLength={256}
              autoComplete="off"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
            />
          </div>

          <div>
            <Label htmlFor="user-password">{isEdit ? 'New password' : 'Password'}</Label>
            <Input
              id="user-password"
              type="password"
              required={!isEdit}
              maxLength={128}
              autoComplete="new-password"
              aria-describedby={isEdit ? 'user-password-help' : undefined}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
            />
            {isEdit && (
              <p id="user-password-help" className="mt-1 text-xs text-slate-500">
                Leave blank to keep the current password.
              </p>
            )}
          </div>

          <label className="flex items-center gap-2 text-sm text-slate-700">
            <input
              type="checkbox"
              className="size-4 rounded border-slate-300"
              checked={isActive}
              onChange={(e) => setIsActive(e.target.checked)}
            />
            Active
          </label>

          <div>
            <label className="flex items-center gap-2 text-sm text-slate-700">
              <input
                type="checkbox"
                className="size-4 rounded border-slate-300"
                checked={locks}
                onChange={(e) => setLocks(e.target.checked)}
                aria-describedby="user-locks-help"
              />
              Locks after wrong passwords
            </label>
            <p id="user-locks-help" className="mt-1 text-xs text-slate-500">
              After 5 wrong passwords in a row the account is locked for 5 minutes. Untick only for an account that must never lock.
            </p>
          </div>

          <fieldset>
            <legend className="mb-1 text-sm font-medium text-slate-700">Roles</legend>
            {assignableRoles.isPending && <p className="text-sm text-slate-500">Loading roles…</p>}
            {assignableRoles.data?.length === 0 && <p className="text-sm text-slate-500">No roles exist yet.</p>}
            <div className="space-y-1">
              {assignableRoles.data?.map((role) => (
                <label key={role.id} className="flex items-center gap-2 text-sm text-slate-700">
                  <input
                    type="checkbox"
                    className="size-4 rounded border-slate-300"
                    disabled={!rolesReady}
                    checked={roleNames.includes(role.name)}
                    onChange={(e) => toggleRole(role.name, e.target.checked)}
                  />
                  {role.name}
                </label>
              ))}
            </div>
          </fieldset>

          <ErrorMessage error={assignableRoles.error} />
          <ErrorMessage error={heldRoles.error} />
          <ErrorMessage error={save.error} />

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)}>
              Cancel
            </Button>
            <Button type="submit" disabled={save.isPending || !rolesReady}>
              {save.isPending ? 'Saving…' : 'Save'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

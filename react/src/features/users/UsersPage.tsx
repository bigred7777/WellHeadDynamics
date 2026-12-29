import { useState, type FormEvent } from 'react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { Input } from '@/components/ui/input'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useAppConfig } from '@/lib/api/appConfig'
import { usePermission } from '@/lib/permissions'
import { useAccessSummaries } from './accessApi'
import { AccessDialog } from './AccessDialog'
import { accessSummaryText, nothingAssigned } from './accessText'
import { usersPageSize, useUnlockUser, useUserLocks, useUsers, type User } from './api'
import { UserDialog } from './UserDialog'

/** A tenant's users (or the host's own, on the host side). */
export function UsersPage() {
  const canCreate = usePermission('AbpIdentity.Users.Create')
  const canUpdate = usePermission('AbpIdentity.Users.Update')

  const [searchText, setSearchText] = useState('')
  const [filter, setFilter] = useState('')
  const [page, setPage] = useState(0)
  /** `'new'` while creating, a user while editing, `null` when the dialog is closed. */
  const [editing, setEditing] = useState<User | 'new' | null>(null)

  /** The user whose access is being set, or null. */
  const [accessOf, setAccessOf] = useState<User | null>(null)
  const me = useAppConfig().data?.currentUser.userName

  const users = useUsers(filter, page)

  // Which accounts wrong passwords have locked just now. The list of users does not wait on it or fail with it.

  const locks = useUserLocks()

  const lockOf = new Map((locks.data ?? []).map((x) => [x.userId, x.untilText]))

  const unlock = useUnlockUser()
  // What each user can see, for whoever may change it.
  const access = useAccessSummaries(canUpdate)
  const total = users.data?.totalCount ?? 0
  const first = total === 0 ? 0 : page * usersPageSize + 1
  const last = Math.min((page + 1) * usersPageSize, total)

  function search(event: FormEvent) {
    event.preventDefault()
    setFilter(searchText.trim())
    setPage(0)
  }

  return (
    <div>
      <div className="mb-6 flex items-center justify-between">
        <h1 className="text-2xl font-semibold">Users</h1>
        {canCreate && <Button onClick={() => setEditing('new')}>New user</Button>}
      </div>

      <form onSubmit={search} role="search" className="mb-4 flex max-w-md gap-2">
        <Input
          aria-label="Search users"
          placeholder="Search by user name or email"
          value={searchText}
          onChange={(e) => setSearchText(e.target.value)}
        />
        <Button type="submit" variant="outline">
          Search
        </Button>
      </form>

      <div className="mb-4">
        <ErrorMessage error={unlock.error ?? users.error ?? access.error} />
      </div>

      {users.isPending && <p role="status" className="text-sm text-slate-500">Loading users…</p>}

      {users.data?.items.length === 0 && <p className="text-sm text-slate-600">No users found.</p>}

      {users.data && users.data.items.length > 0 && (
        <>
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>User name</TableHead>
                <TableHead>Email</TableHead>
                <TableHead>State</TableHead>
                {canUpdate && <TableHead>Access</TableHead>}
                {canUpdate && <TableHead className="text-right">Actions</TableHead>}
              </TableRow>
            </TableHeader>
            <TableBody>
              {users.data.items.map((user) => (
                <TableRow key={user.id}>
                  <TableCell className="font-medium">{user.userName}</TableCell>
                  <TableCell>{user.email}</TableCell>
                  <TableCell>
                    <Badge variant={user.isActive ? 'success' : 'muted'}>{user.isActive ? 'Active' : 'Inactive'}</Badge>
                    {/* Locked by wrong passwords, which is not the same as switched off, and ends by itself. */}
                    {lockOf.get(user.id) && (
                      <span className="ml-2 inline-flex rounded-full bg-red-100 px-2 py-0.5 text-xs font-medium text-red-800">{lockOf.get(user.id)}</span>
                    )}
                  </TableCell>
                  {canUpdate && (
                    <TableCell>
                      {access.data && (
                        <span className={accessSummaryText(access.data.get(user.id)) === nothingAssigned ? 'font-semibold text-amber-700' : undefined}>
                          {accessSummaryText(access.data.get(user.id))}
                        </span>
                      )}
                    </TableCell>
                  )}
                  {canUpdate && (
                    <TableCell className="space-x-2 text-right">
                      {lockOf.get(user.id) && (
                        <Button size="sm" disabled={unlock.isPending} onClick={() => unlock.mutate(user.id)}>
                          Unlock
                        </Button>
                      )}
                      {/* Nobody changes their own access. */}
                      {user.userName !== me && (
                        <Button variant="outline" size="sm" onClick={() => setAccessOf(user)}>
                          Access
                        </Button>
                      )}
                      <Button variant="outline" size="sm" onClick={() => setEditing(user)}>
                        Edit
                      </Button>
                    </TableCell>
                  )}
                </TableRow>
              ))}
            </TableBody>
          </Table>

          <div className="mt-4 flex items-center justify-between text-sm text-slate-600">
            <span>
              Showing {first} to {last} of {total}
            </span>
            <div className="flex gap-2">
              <Button variant="outline" size="sm" disabled={page === 0} onClick={() => setPage(page - 1)}>
                Previous
              </Button>
              <Button variant="outline" size="sm" disabled={last >= total} onClick={() => setPage(page + 1)}>
                Next
              </Button>
            </div>
          </div>
        </>
      )}

      {accessOf !== null && <AccessDialog key={accessOf.id} user={accessOf} onClose={() => setAccessOf(null)} />}

      {editing !== null && (
        <UserDialog
          // A fresh dialog for each user, so one user's values never appear for another.
          key={editing === 'new' ? 'new' : editing.id}
          user={editing === 'new' ? undefined : editing}
          open
          onOpenChange={(open) => !open && setEditing(null)}
        />
      )}
    </div>
  )
}

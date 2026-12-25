import { useState } from 'react'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { ErrorMessage } from '@/components/ui/error-message'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { usePeople, type Person } from './api'

interface Props {
  organization: string
  onChoose: (person: Person) => void
  onClose: () => void
}

/** Who to write to: the people of the organization who may use Messages, narrowed as letters are typed. */
export function NewConversationDialog({ organization, onChoose, onClose }: Props) {
  const [filter, setFilter] = useState('')
  const people = usePeople(filter)

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>New conversation</DialogTitle>
          <DialogDescription>Anyone at {organization} who may use Messages.</DialogDescription>
        </DialogHeader>

        <div className="space-y-3">
          <div className="space-y-1">
            <Label htmlFor="find-someone">Find someone</Label>
            <Input id="find-someone" value={filter} onChange={(event) => setFilter(event.target.value)} autoComplete="off" />
          </div>
          <ErrorMessage error={people.error} />
          {people.data && people.data.length === 0 && (
            <p className="text-sm text-slate-600">{filter.trim() ? 'Nobody by that name can be written to.' : 'There is nobody to write to yet.'}</p>
          )}
          <ul className="max-h-72 divide-y divide-slate-100 overflow-y-auto">
            {(people.data ?? []).map((person) => (
              <li key={person.id}>
                <button
                  type="button"
                  onClick={() => onChoose(person)}
                  className="flex w-full items-center justify-between gap-3 rounded-md px-2 py-2 text-left text-sm hover:bg-slate-50 focus-visible:ring-2 focus-visible:ring-brand-600/40 focus-visible:outline-none"
                >
                  <span className="font-medium text-slate-900">{person.name}</span>
                  <span className="text-slate-500">{person.rolesText}</span>
                </button>
              </li>
            ))}
          </ul>
          <p className="text-xs text-slate-500">
            One conversation for each pair of people: choosing someone you have already written to opens that conversation.
          </p>
        </div>
      </DialogContent>
    </Dialog>
  )
}

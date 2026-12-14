import { useId, useState, type KeyboardEvent } from 'react'
import { ErrorMessage } from '@/components/ui/error-message'
import { Label } from '@/components/ui/label'
import { useWellSearch, type AccessWell } from './accessApi'

interface Props {
  /** The wells named so far, in the order they were added. */
  value: AccessWell[]
  onChange: (value: AccessWell[]) => void
}

/** A well by its lease and number; one the reader cannot see themselves has no name to show. */
export const wellLabel = (well: AccessWell) => (well.name == null ? 'A well outside your own access' : `${well.leaseName} # ${well.name}`)

/**
 * Names wells one by one. A tenant may have thousands of wells, so they are searched for on the
 * server from two letters on and never listed whole. What is chosen is listed underneath with a
 * Remove beside each. Arrow keys move through the matches, Enter adds, Escape closes them.
 */
export function WellPicker({ value, onChange }: Props) {
  const id = useId()
  const [text, setText] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)
  const wanted = text.trim()
  const search = useWellSearch(wanted)
  const found = wanted.length < 2 ? [] : (search.data ?? [])
  const has = (well: AccessWell) => value.some((x) => x.id === well.id)
  const highlighted = Math.min(active, Math.max(found.length - 1, 0))

  function add(well: AccessWell) {
    if (has(well)) {
      return
    }

    onChange([...value, well])
    setText('')
    setActive(0)
    setOpen(false)
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setOpen(true)
      setActive(Math.min(highlighted + 1, found.length - 1))
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActive(Math.max(highlighted - 1, 0))
    } else if (event.key === 'Enter') {
      // Never submits the form around it: Enter here chooses.
      event.preventDefault()
      if (open && found[highlighted]) {
        add(found[highlighted])
      }
    } else if (event.key === 'Escape' && open) {
      event.stopPropagation()
      setOpen(false)
    }
  }

  const showList = open && wanted.length >= 2
  return (
    <div>
      <Label htmlFor={id}>Single wells</Label>
      <div className="relative">
        <input
          id={id}
          role="combobox"
          aria-label="Single wells"
          aria-expanded={showList}
          aria-controls={`${id}-list`}
          aria-autocomplete="list"
          aria-activedescendant={showList && found[highlighted] ? `${id}-${found[highlighted].id}` : undefined}
          autoComplete="off"
          placeholder="Search by well name or number…"
          value={text}
          onChange={(e) => {
            setText(e.target.value)
            setOpen(true)
            setActive(0)
          }}
          onFocus={() => setOpen(true)}
          onBlur={() => setOpen(false)}
          onKeyDown={onKeyDown}
          className="h-9 w-full rounded-md border border-slate-300 bg-white px-3 text-sm shadow-sm placeholder:text-slate-400 focus:border-brand-600 focus:ring-2 focus:ring-brand-600/30 focus:outline-none"
        />
        {showList && (
          <ul
            id={`${id}-list`}
            role="listbox"
            aria-label="Single wells"
            className="absolute top-full right-0 left-0 z-10 mt-1 max-h-56 overflow-auto rounded-md border border-slate-200 bg-white py-1 text-sm shadow-lg"
          >
            {search.isPending && <li className="px-3 py-1.5 text-slate-500">Searching…</li>}
            {!search.isPending && found.length === 0 && <li className="px-3 py-1.5 text-slate-500">No well matches.</li>}
            {found.map((well, index) => {
              const already = has(well)
              return (
                <li
                  key={well.id}
                  id={`${id}-${well.id}`}
                  role="option"
                  aria-selected={index === highlighted}
                  aria-disabled={already}
                  // Chosen on mouse down, before the box loses focus and the list closes.
                  onMouseDown={(e) => {
                    e.preventDefault()
                    add(well)
                  }}
                  onMouseEnter={() => setActive(index)}
                  className={`px-3 py-1.5 ${already ? 'text-slate-400' : 'cursor-pointer'} ${index === highlighted ? 'bg-slate-100' : ''}`}
                >
                  {wellLabel(well)}
                  {already && ' · already added'}
                </li>
              )
            })}
          </ul>
        )}
      </div>
      <ErrorMessage error={search.error} />
      {value.length > 0 && (
        <ul aria-label="Single wells chosen" className="mt-2 divide-y divide-dotted divide-slate-200 text-sm">
          {value.map((well) => (
            <li key={well.id} className="flex items-center justify-between py-1">
              <span className={well.name == null ? 'text-slate-500' : undefined}>{wellLabel(well)}</span>
              <button type="button" onClick={() => onChange(value.filter((x) => x.id !== well.id))} className="text-xs text-red-700 hover:underline">
                Remove
              </button>
            </li>
          ))}
        </ul>
      )}
      <p className="mt-1 text-xs text-slate-500">For the odd well that no other assignment reaches. Type at least two letters.</p>
    </div>
  )
}

import { useEffect, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { defaultLimits, useSaveTodayLimits, useTodayLimits, type TodayLimits } from '@/features/today/api'

const fields = [
  { key: 'daysDown', label: 'Days down before a well is marked', help: 'A well down longer than this is marked on Down now. 1 to 365.' },
  { key: 'daysBetweenTests', label: 'Days between well tests', help: 'A producing well not tested for longer than this is overdue. 1 to 730.' },
  { key: 'percentUnderTarget', label: 'Percent under target', help: 'A well whose oil over seven days is below its target by more than this. 1 to 100.' },
] as const

/** The three numbers that decide what the Today page marks. They apply to every well in the organization. */
export function TodayLimitsPage() {
  const limits = useTodayLimits()
  const save = useSaveTodayLimits()
  const [typed, setTyped] = useState({ daysDown: '', daysBetweenTests: '', percentUnderTarget: '' })
  const show = (x: TodayLimits) =>
    setTyped({ daysDown: String(x.daysDown), daysBetweenTests: String(x.daysBetweenTests), percentUnderTarget: String(x.percentUnderTarget) })
  useEffect(() => {
    if (limits.data) {
      show(limits.data)
    }
  }, [limits.data])

  function submit(event: FormEvent) {
    event.preventDefault()
    save.mutate(
      { daysDown: Number(typed.daysDown), daysBetweenTests: Number(typed.daysBetweenTests), percentUnderTarget: Number(typed.percentUnderTarget) },
      { onSuccess: show },
    )
  }

  return (
    <div>
      <h1 className="text-2xl font-semibold">Today's limits</h1>
      <p className="mt-1 text-sm text-slate-600">When the Today page marks a well. They apply to every well in the organization.</p>
      <ErrorMessage error={limits.error} />
      <form onSubmit={submit} className="mt-6 max-w-xl space-y-4 rounded-xl border border-slate-200 bg-white p-5">
        {fields.map((field) => (
          <div key={field.key}>
            <Label htmlFor={`limit-${field.key}`}>{field.label}</Label>
            <Input
              id={`limit-${field.key}`}
              inputMode="numeric"
              required
              className="w-28"
              value={typed[field.key]}
              onChange={(e) => setTyped({ ...typed, [field.key]: e.target.value })}
            />
            <p className="mt-1 text-xs text-slate-500">{field.help}</p>
          </div>
        ))}
        <ErrorMessage error={save.error} />
        {save.isSuccess && (
          <p role="status" className="text-sm text-emerald-800">
            Saved. Today uses these from now on.
          </p>
        )}
        <div className="flex gap-2">
          <Button type="submit" disabled={save.isPending || !limits.data}>
            Save
          </Button>
          <Button type="button" variant="outline" disabled={save.isPending || !limits.data} onClick={() => save.mutate(defaultLimits, { onSuccess: show })}>
            Back to 7, 90 and 20
          </Button>
        </div>
      </form>
    </div>
  )
}

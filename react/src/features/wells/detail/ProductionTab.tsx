import { useNavigate, useParams, useSearch } from '@tanstack/react-router'
import { Fragment, useState } from 'react'
import { ErrorMessage } from '@/components/ui/error-message'
import { barrels, dayText, plain } from '@/features/gauging/format'
import { formatDate } from '@/features/wells/format'
import { allocationStatus, useWellMonth, useWellProduction, type WellDay, type WellMonth, type WellProductionCompletion } from '@/features/production/api'
import { monthLabel } from '@/features/production/month'
import { dayReason } from '@/features/production/status'
import { completionPart } from '@/features/gauging/testsApi'
import { percent } from '@/features/setup/partners'
import { TargetsCard } from './TargetsCard'
import { ProductionHistory } from './ProductionHistory'
import { Section, TabState } from './Section'

const th = 'px-3 py-2 text-left text-xs font-semibold tracking-wide text-slate-500 uppercase'
const td = 'px-3 py-2'
const right = 'text-right tabular-nums'
const dash = <span className="text-slate-400">—</span>

/** What the well was allocated of its batteries' production: its history as a graph, and month by month. */
export function ProductionTab() {
  const { wellId } = useParams({ strict: false }) as { wellId: string }
  const [open, setOpen] = useState<string | null>(null)
  const query = useWellProduction(wellId)
  const days = useWellMonth(wellId, open)
  // Gross or net is kept in the address, so a link opens the same view.
  const net = (useSearch({ strict: false }) as { view?: string }).view === 'net'
  const navigate = useNavigate()
  const show = (view: 'gross' | 'net') =>
    void navigate({ to: '.', search: ((prev: Record<string, unknown>) => ({ ...prev, view: view === 'net' ? 'net' : undefined })) as never, replace: true })

  if (!query.data) {
    return <TabState isPending={query.isPending} error={query.error} />
  }

  const { completions, months } = query.data
  const several = completions.length > 1
  const names = new Map(completions.map((x) => [x.completionId, completionPart(x.name)]))
  const withTargets = months.some((x) => x.oilTarget != null)
  const columns = (several ? 8 : 7) + (withTargets ? 2 : 0)
  // A completion's name starts with its well's.
  const title = (completions[0]?.name ?? '').split(' · ')[0]
  const targetsCard = <TargetsCard wellId={wellId} wellName={title} completions={completions} />

  if (months.length === 0) {
    return (
      <Section title="Production">
        <p className="text-sm text-slate-600">
          Nothing has been allocated to this well yet. A well is allocated a share of its battery&apos;s production on every day the battery is
          gauged.
        </p>
        <div className="mt-6">{targetsCard}</div>
      </Section>
    )
  }

  // In Net every volume on the tab is the net one. A figure whose interest is missing is blank, never the gross figure.
  const shown = <T extends { oil: number | null; water: number | null; gas: number | null; netOil?: number | null; netWater?: number | null; netGas?: number | null }>(row: T): T =>
    net ? { ...row, oil: row.netOil ?? null, water: row.netWater ?? null, gas: row.netGas ?? null } : row
  const word = net ? 'Net ' : ''
  const head = (label: string) => (net ? `Net ${label.charAt(0).toLowerCase()}${label.slice(1)}` : label)

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center gap-3">
        <div className="inline-flex overflow-hidden rounded-md border border-slate-300" role="group" aria-label="Volumes">
          {(['gross', 'net'] as const).map((x) => (
            <button
              key={x}
              type="button"
              aria-pressed={(x === 'net') === net}
              onClick={() => show(x)}
              className={`px-3 py-1 text-sm ${(x === 'net') === net ? 'bg-slate-900 text-white' : 'bg-white text-slate-600 hover:bg-slate-50'}`}
            >
              {x === 'net' ? 'Net' : 'Gross'}
            </button>
          ))}
        </div>
        {net && (
          <div className="text-sm text-slate-600">
            {completions.map((x) => (
              <InterestsLine key={x.completionId} completion={x} name={several ? completionPart(x.name) : undefined} />
            ))}
          </div>
        )}
      </div>

      <ProductionHistory wellId={wellId} net={net} />

      <section aria-label="By month" className="rounded-xl border border-slate-200 bg-white p-4">
        <h2 className="mb-2 text-base font-semibold">By month</h2>
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead>
              <tr className="border-b border-slate-200">
                <th className={th}>Month</th>
                {several && <th className={th}>Completion</th>}
                <th className={th}>Battery</th>
                <th className={`${th} text-right`}>{head('Oil (bbl)')}</th>
                <th className={`${th} text-right`}>{head('Water (bbl)')}</th>
                <th className={`${th} text-right`}>{head('Gas (MCF)')}</th>
                <th className={`${th} text-right`}>Days allocated</th>
                <th className={`${th} text-right`}>Days producing</th>
                {withTargets && <th className={`${th} text-right`}>{head('Oil target')}</th>}
                {withTargets && <th className={`${th} text-right`}>Against target</th>}
              </tr>
            </thead>
            <tbody>
              {months.map((month, index) => {
                const first = index === 0 || months[index - 1].month !== month.month
                const lastOfMonth = index === months.length - 1 || months[index + 1].month !== month.month
                return (
                  <Fragment key={`${month.month}-${month.completionId}`}>
                    <MonthRow net={net} withTargets={withTargets} month={month} first={first} completion={several ? names.get(month.completionId) : undefined} open={open === month.month} onToggle={() => setOpen(open === month.month ? null : month.month)} />
                    {open === month.month && lastOfMonth && (
                      <tr className="bg-slate-50">
                        <td colSpan={columns} className="px-3 pt-1 pb-3 pl-8">
                          <ErrorMessage error={days.error} />
                          {days.isPending && <p role="status" className="py-2 text-sm text-slate-500">Loading the days…</p>}
                          {days.data && <DaysOfMonth word={word} month={month.month} days={days.data.map(shown)} names={several ? names : null} />}
                        </td>
                      </tr>
                    )}
                  </Fragment>
                )
              })}
            </tbody>
          </table>
        </div>
        <p className="mt-2 text-xs text-slate-500">
          A month with days that could not be allocated shows what was allocated and says how many days that covers. Choose a month to see its
          days.{withTargets && ' The target is counted over the days that were allocated, and production is set against it over the days that had one.'}
        </p>
      </section>

      {targetsCard}
    </div>
  )
}

/** "Net at 82.5% of oil, 82.5% of gas and 100% of water (the working interest)." and, when one is missing, that it is. */
function InterestsLine({ completion, name }: { completion: WellProductionCompletion; name?: string }) {
  const parts = [
    completion.netOilInterest != null && `${percent(completion.netOilInterest)} of oil`,
    completion.netGasInterest != null && `${percent(completion.netGasInterest)} of gas`,
    completion.workingInterest != null && `${percent(completion.workingInterest)} of water (the working interest)`,
  ].filter((x): x is string => !!x)
  const list = parts.length < 2 ? parts.join('') : `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`
  return (
    <>
      {parts.length > 0 && (
        <p>
          {name && `${name}: `}
          {name ? 'net' : 'Net'} at {list}.
        </p>
      )}
      {completion.interestChangedOn && (
        <p>
          {name && `${name}: `}
          These are today's interests. They changed on {formatDate(completion.interestChangedOn)}; each day's net uses the interests in force that day.
        </p>
      )}
      {completion.missingInterests && (
        <p role="alert" className="font-medium text-amber-800">
          {name && `${name}: `}
          No {completion.missingInterests} interest is entered for this well, so those net volumes are blank. Interests are entered on the Overview.
        </p>
      )}
    </>
  )
}

/** "−2.15 · 98.4%": production less target with its sign, and as a percentage of it. */
function against(difference: number, percentOf: number | null | undefined): string {
  const amount = barrels(Math.abs(difference))
  const signed = difference < 0 ? `−${amount}` : difference > 0 ? `+${amount}` : amount
  return percentOf == null ? signed : `${signed} · ${percentOf.toFixed(1)}%`
}

interface MonthRowProps {
  /** Show the month's net figures in place of the gross ones. */
  net: boolean
  /** Whether the table has the two target columns. */
  withTargets: boolean
  month: WellMonth
  /** The first row of its month carries the month's name. */
  first: boolean
  completion?: string
  open: boolean
  onToggle: () => void
}

function MonthRow({ net, withTargets, month, first, completion, open, onToggle }: MonthRowProps) {
  const partial = month.daysAllocated < month.days
  const volume = (gross: number, netValue: number | null | undefined, gas = false) => {
    const value = net ? (netValue ?? null) : gross
    return value === null ? dash : gas ? plain(value) : barrels(value)
  }
  const target = net ? month.netOilTarget : month.oilTarget
  const difference = net ? month.netOilDifference : month.oilDifference
  const percentOf = net ? month.netOilPercent : month.oilPercent
  const without = month.daysWithoutTarget ?? 0
  return (
    <tr className={`border-b border-slate-100 ${open ? 'bg-slate-50' : ''}`}>
      <td className={`${td} whitespace-nowrap font-medium`}>
        {first && (
          <button
            type="button"
            aria-expanded={open}
            onClick={onToggle}
            className={`text-brand-700 underline-offset-2 before:mr-1 before:inline-block hover:underline ${open ? "before:content-['▾']" : "before:content-['▸']"}`}
          >
            {monthLabel(month.month)}
          </button>
        )}
      </td>
      {completion !== undefined && <td className={td}>{completion}</td>}
      <td className={td}>{month.batteryNames.join(', then ')}</td>
      <td className={`${td} ${right}`}>{volume(month.oil, month.netOil)}</td>
      <td className={`${td} ${right}`}>{volume(month.water, month.netWater)}</td>
      <td className={`${td} ${right}`}>{volume(month.gas, month.netGas, true)}</td>
      <td className={`${td} ${right}`}>
        <span className={partial ? 'font-semibold text-amber-700' : undefined}>
          {month.daysAllocated} of {month.days}
        </span>
      </td>
      <td className={`${td} ${right}`}>{month.daysProducing}</td>
      {withTargets && <td className={`${td} ${right}`}>{target == null ? '' : barrels(target)}</td>}
      {withTargets && (
        <td className={`${td} ${right} whitespace-nowrap`}>
          {difference != null && (
            <span className={difference < 0 ? 'font-medium text-red-700' : difference > 0 ? 'font-medium text-emerald-700' : undefined}>
              {against(difference, percentOf)}
            </span>
          )}
          {target != null && without > 0 && (
            <span className="block text-xs text-slate-500">
              {without} {without === 1 ? 'day' : 'days'} had no target
            </span>
          )}
        </td>
      )}
    </tr>
  )
}

function DaysOfMonth({ word, month, days, names }: { word: string; month: string; days: WellDay[]; names: Map<string, string> | null }) {
  const label = (text: string) => (word ? `${word}${text.toLowerCase()}` : text)
  return (
    <table aria-label={`Days of ${monthLabel(month)}`} className="w-full text-sm">
      <thead>
        <tr className="border-b border-slate-200">
          <th className={th}>Day</th>
          {names && <th className={th}>Completion</th>}
          <th className={th}>Battery</th>
          <th className={`${th} text-right`}>{label('Oil')}</th>
          <th className={`${th} text-right`}>{label('Water')}</th>
          <th className={`${th} text-right`}>{label('Gas')}</th>
          <th className={`${th} text-right`}>Down (h)</th>
          <th className={th}>Test used</th>
          <th className={`${th} text-right`}>Share of oil</th>
        </tr>
      </thead>
      <tbody>
        {days.map((day, index) => {
          const why = dayReason(day)
          const none = day.oil === null && day.water === null && day.gas === null
          const figure = (value: number | null, gas = false) => (value === null ? <span className="font-semibold text-amber-700">—</span> : gas ? plain(value) : barrels(value))
          return (
            <tr key={`${day.date}-${day.completionId}`} className="border-b border-slate-100">
              <td className={`${td} whitespace-nowrap`}>{index === 0 || days[index - 1].date !== day.date ? dayText(day.date) : ''}</td>
              {names && <td className={td}>{names.get(day.completionId)}</td>}
              <td className={td}>{day.batteryName}</td>
              {none && why ? (
                <td colSpan={3} className={`${td} font-semibold text-amber-700`}>
                  Not allocated: {why.text.charAt(0).toLowerCase() + why.text.slice(1)}
                </td>
              ) : (
                <>
                  <td className={`${td} ${right}`}>{figure(day.oil)}</td>
                  <td className={`${td} ${right}`}>{figure(day.water)}</td>
                  <td className={`${td} ${right}`}>{figure(day.gas, true)}</td>
                </>
              )}
              <td className={`${td} ${right} ${day.hoursDown > 0 ? 'font-semibold text-red-700' : ''}`}>{day.hoursDown > 0 ? day.hoursDown.toFixed(1) : ''}</td>
              <td className={`${td} whitespace-nowrap text-slate-600`}>
                {day.testDate === null ? (
                  <span className="text-slate-400">none</span>
                ) : (
                  `${dayText(day.testDate)} · ${barrels(day.testOilRate ?? 0)} / ${barrels(day.testWaterRate ?? 0)} / ${plain(day.testGasRate ?? 0)}`
                )}
              </td>
              <td className={`${td} ${right}`}>
                {!day.isProducing ? (
                  <span className="text-slate-500">not producing</span>
                ) : day.oilShare === null || day.oilStatus !== allocationStatus.allocated ? (
                  dash
                ) : (
                  `${(day.oilShare * 100).toFixed(1)}%`
                )}
              </td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

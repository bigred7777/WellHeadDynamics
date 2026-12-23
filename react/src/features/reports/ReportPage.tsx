import { Link, useNavigate, useParams, useSearch } from '@tanstack/react-router'
import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import { addMonths, thisMonth } from '@/features/production/month'
import { formatDate, todayIso } from '@/features/wells/format'
import { useAppConfig } from '@/lib/api/appConfig'
import { downloadReport, reportDates, useReportChoices, useReportRun, useReports, type FilterName, type ReportChoices, type ReportDatesValue, type ReportInfo, type ReportInput } from './api'
import { count } from './format'
import { StringPicker, WellPicker } from './ReportPickers'
import { PrePullSheet } from './PrePullSheet'
import { ReportTable } from './ReportTable'
import { ScheduleDialog, type ReportToMail } from '@/features/my-mail/ScheduleDialog'
import { parseReportSearch, type ReportSearch } from './search'

const filterFields: { name: FilterName; label: string; key: keyof ReportSearch & `${FilterName}Id`; from: keyof ReportChoices }[] = [
  { name: 'operator', label: 'Operator', key: 'operatorId', from: 'operators' },
  { name: 'lease', label: 'Lease', key: 'leaseId', from: 'leases' },
  { name: 'battery', label: 'Battery', key: 'batteryId', from: 'batteries' },
  { name: 'route', label: 'Route', key: 'routeId', from: 'routes' },
  { name: 'foreman', label: 'Foreman', key: 'foremanId', from: 'foremen' },
  { name: 'superintendent', label: 'Superintendent', key: 'superintendentId', from: 'superintendents' },
]

/** The dates a report asks for under the choice made. */
function datesOf(info: ReportInfo, option: string | undefined): ReportDatesValue {
  return info.options.find((x) => x.value === option)?.dates ?? info.options[0]?.dates ?? info.dates
}

/** The dates a report opens with: this month so far, today, or this month and the two before. */
function defaultDates(dates: ReportDatesValue): Pick<ReportSearch, 'from' | 'to'> {
  switch (dates) {
    case reportDates.range:
      return { from: `${thisMonth()}-01`, to: todayIso() }
    case reportDates.day:
    case reportDates.asOf:
      return { to: todayIso() }
    case reportDates.monthRange:
      return { from: `${addMonths(thisMonth(), -2)}-01`, to: `${thisMonth()}-01` }
    default:
      return {}
  }
}

/** What is sent for a report: only what it takes, under the choice made. */
function inputOf(info: ReportInfo, values: ReportSearch): ReportInput {
  const option = info.options.length > 0 ? (values.option ?? info.options[0].value) : undefined
  const dates = datesOf(info, option)
  const input: ReportInput = { key: info.key }
  if (dates === reportDates.range || dates === reportDates.monthRange) {
    input.from = values.from
  }

  if (dates !== reportDates.none) {
    input.to = values.to
  }

  for (const field of filterFields) {
    if (info.filters.includes(field.name) && values[field.key]) {
      input[field.key] = values[field.key]
    }
  }

  if (info.needsWell) {
    input.wellId = values.wellId
    if (info.needsRecord) {
      input.recordId = values.recordId
    }
  }

  if (option !== undefined) {
    input.option = option
  }

  // Nothing is sent for what was left empty.
  return Object.fromEntries(Object.entries(input).filter(([, value]) => value !== undefined && value !== '')) as unknown as ReportInput
}

/** What "Mail me this" schedules: the report as it was last run, less its dates, which each message works out for itself. */
function toMail(info: ReportInfo, input: ReportInput): ReportToMail {
  const { key, from: _from, to: _to, ...narrowedTo } = input
  return { title: info.title, dates: datesOf(info, input.option), choices: { reportKey: key, ...narrowedTo } }
}

/** One report: its choices, and, once it is run, its rows. What it was last run with lives in the address. */
export function ReportPage() {
  const { key } = useParams({ strict: false }) as { key: string }
  const reports = useReports()
  const info = reports.data?.find((x) => x.key === key)

  if (reports.isPending) {
    return <p role="status" className="text-sm text-slate-500">Loading the report…</p>
  }

  if (reports.error) {
    return <ErrorMessage error={reports.error} />
  }

  if (!info) {
    return (
      <div className="space-y-2">
        <p className="text-sm text-slate-700">There is no such report, or you may not run it.</p>
        <Link to="/reports" className="text-sm font-medium text-brand-700 underline">
          All reports
        </Link>
      </div>
    )
  }

  // Keyed by the report, so one report's choices are never carried into another.
  return <OpenReport key={info.key} info={info} />
}

function OpenReport({ info }: { info: ReportInfo }) {
  const navigate = useNavigate()
  const search = parseReportSearch(useSearch({ strict: false }) as Record<string, unknown>)
  const currentTenant = useAppConfig().data?.currentTenant
  const tenant = currentTenant?.name
  const onTenant = currentTenant?.isAvailable === true
  const choices = useReportChoices().data

  const firstOption = info.options[0]?.value
  const [draft, setDraft] = useState<ReportSearch>(() => ({ ...defaultDates(datesOf(info, search.option ?? firstOption)), ...search }))
  const set = (change: Partial<ReportSearch>) => setDraft((current) => ({ ...current, ...change }))
  const option = info.options.length > 0 ? (draft.option ?? firstOption) : undefined
  const dates = datesOf(info, option)

  const ran = search.run === 1
  const input = ran ? inputOf(info, search) : null
  const run = useReportRun(input)
  const result = run.data

  // A report about one well, or one of its records, has nothing to run until that is chosen.
  const ready = (!info.needsWell || Boolean(draft.wellId)) && (!info.needsRecord || Boolean(draft.recordId))

  const [mailing, setMailing] = useState(false)
  const [mailed, setMailed] = useState<string | null>(null)
  const [downloading, setDownloading] = useState(false)
  const [downloadError, setDownloadError] = useState<unknown>(null)

  function submit(event: FormEvent) {
    event.preventDefault()
    const { key: _key, ...asked } = inputOf(info, draft)
    const next = { ...asked, run: 1 as const }
    // Run again with the same choices: the address does not change, so the report is asked for afresh.
    if (ran && JSON.stringify(inputOf(info, search)) === JSON.stringify(inputOf(info, draft))) {
      void run.refetch()
    }

    void navigate({ to: '/reports/$key', params: { key: info.key }, search: next as never })
  }

  async function download() {
    if (!input) {
      return
    }

    setDownloading(true)
    setDownloadError(null)
    try {
      await downloadReport(input)
    } catch (error) {
      setDownloadError(error)
    } finally {
      setDownloading(false)
    }
  }

  /** Choosing another kind of report changes which dates it asks for; the ones left behind are refilled. */
  function choose(value: string) {
    const next = datesOf(info, value)
    setDraft((current) => ({ ...current, option: value, ...(next === dates ? {} : { from: undefined, to: undefined, ...defaultDates(next) }) }))
  }

  const month = (value: string | undefined) => value?.slice(0, 7) ?? ''

  return (
    <div className="space-y-4">
      {/* A table with many columns needs the long side of the paper. */}
      {info.columns.length > 8 && <style data-print="landscape">{'@media print { @page { size: landscape; } }'}</style>}
      {/* Only on paper: who the report is for and what it covers. */}
      <div className={result?.sheet ? 'hidden' : 'hidden print:block'} data-testid="print-header">
        <p className="text-xs">{tenant}</p>
        <p className="text-lg font-semibold">{info.title}</p>
        <p className="text-sm">{result?.filtersText}</p>
        <p className="text-xs">
          {result && `Run ${result.ranAtText} · `}Printed {formatDate(todayIso())}
        </p>
      </div>

      <div className="flex flex-wrap items-end gap-4 print:hidden">
        <div>
          <p className="text-sm text-slate-600">
            <Link to="/reports" className="underline">
              Reports
            </Link>
          </p>
          <h1 className="text-2xl font-semibold">{info.title}</h1>
          <p className="mt-1 text-sm text-slate-600">{info.description}</p>
        </div>
        <div className="ml-auto flex gap-2">
          <Button variant="outline" disabled={!result} onClick={() => window.print()}>
            Print
          </Button>
          <Button variant="outline" disabled={!result || downloading} onClick={() => void download()}>
            {downloading ? 'Preparing the workbook…' : 'Download Excel'}
          </Button>
          {/* A tenant's people can have it sent to them on a schedule, as it is narrowed now. */}
          {onTenant && result && input && (
            <Button variant="outline" onClick={() => setMailing(true)}>
              Mail me this
            </Button>
          )}
        </div>
      </div>

      <form onSubmit={submit} className="flex flex-wrap items-end gap-3 rounded-xl border border-slate-200 bg-white p-4 print:hidden">
        {info.options.length > 0 && (
          <div className="w-56">
            <Label htmlFor="report-option">{info.optionLabel ?? 'Show'}</Label>
            <Select id="report-option" value={option} onChange={(event) => choose(event.target.value)}>
              {info.options.map((x) => (
                <option key={x.value} value={x.value}>
                  {x.label}
                </option>
              ))}
            </Select>
          </div>
        )}
        {info.needsWell && <WellPicker wellId={draft.wellId} onChange={(wellId) => set({ wellId, recordId: undefined })} />}
        {info.needsRecord === 'string' && draft.wellId && <StringPicker wellId={draft.wellId} stringId={draft.recordId} onChange={(recordId) => set({ recordId })} />}
        {dates === reportDates.range && (
          <>
            <div className="w-40">
              <Label htmlFor="report-from">From</Label>
              <Input id="report-from" type="date" value={draft.from ?? ''} onChange={(event) => set({ from: event.target.value })} />
            </div>
            <div className="w-40">
              <Label htmlFor="report-to">To</Label>
              <Input id="report-to" type="date" value={draft.to ?? ''} onChange={(event) => set({ to: event.target.value })} />
            </div>
          </>
        )}
        {(dates === reportDates.day || dates === reportDates.asOf) && (
          <div className="w-40">
            <Label htmlFor="report-to">{dates === reportDates.day ? 'Date' : 'As of'}</Label>
            <Input id="report-to" type="date" value={draft.to ?? ''} onChange={(event) => set({ to: event.target.value })} />
          </div>
        )}
        {dates === reportDates.monthRange && (
          <>
            <div className="w-40">
              <Label htmlFor="report-from">From month</Label>
              <Input id="report-from" type="month" value={month(draft.from)} onChange={(event) => set({ from: event.target.value ? `${event.target.value}-01` : undefined })} />
            </div>
            <div className="w-40">
              <Label htmlFor="report-to">To month</Label>
              <Input id="report-to" type="month" value={month(draft.to)} onChange={(event) => set({ to: event.target.value ? `${event.target.value}-01` : undefined })} />
            </div>
          </>
        )}
        {filterFields
          .filter((field) => info.filters.includes(field.name))
          .map((field) => (
            <div key={field.name} className="w-48">
              <Label htmlFor={`report-${field.name}`}>{field.label}</Label>
              <Select id={`report-${field.name}`} value={draft[field.key] ?? ''} onChange={(event) => set({ [field.key]: event.target.value || undefined })}>
                <option value="">All</option>
                {(choices?.[field.from] ?? []).map((choice) => (
                  <option key={choice.id} value={choice.id}>
                    {choice.name}
                  </option>
                ))}
              </Select>
            </div>
          ))}
        <Button type="submit" disabled={run.isFetching || !ready}>
          {run.isFetching ? 'Running…' : 'Run'}
        </Button>
      </form>

      {downloadError !== null && <ErrorMessage error={downloadError} />}
      {mailed && (
        <p role="status" className="text-sm text-emerald-800 print:hidden">
          Added to{' '}
          <Link to="/my-mail" className="underline">
            My mail
          </Link>
          : {mailed}.
        </p>
      )}
      {mailing && input && <ScheduleDialog report={toMail(info, input)} onClose={() => setMailing(false)} onSaved={(saved) => setMailed(saved.what)} />}
      {!ran && <p className="text-sm text-slate-600 print:hidden">Choose what you want and then Run.</p>}
      {ran && run.isPending && <p role="status" className="text-sm text-slate-500">Running the report…</p>}
      {ran && run.error && <ErrorMessage error={run.error} />}

      {result && (
        <div className="rounded-xl border border-slate-200 bg-white p-4 print:border-0 print:p-0">
          <p data-testid="report-summary" className="mb-3 text-sm text-slate-600 print:hidden">
            {[result.filtersText, `${count(result.rowCount)} ${result.rowCount === 1 ? 'row' : 'rows'}`, `Run ${result.ranAtText}`].filter(Boolean).join(' · ')}
          </p>
          {result.sheet ? (
            <PrePullSheet result={result} />
          ) : result.rowCount === 0 ? (
            <p className="text-sm text-slate-700">Nothing found{result.filtersText ? ` for ${result.filtersText}` : ''}.</p>
          ) : (
            <ReportTable result={result} />
          )}
          {(result.notes ?? []).map((note) => (
            <p key={note} role="note" className="mt-3 text-sm text-slate-700">
              {note}
            </p>
          ))}
          {result.cutOff && (
            <p role="note" className="mt-3 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
              Showing the first {count(result.shownCount)} of {count(result.rowCount)} rows. Download Excel for all of them.
            </p>
          )}
        </div>
      )}
    </div>
  )
}

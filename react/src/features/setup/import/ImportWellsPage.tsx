import { useRef, useState, type ChangeEvent } from 'react'
import { Link } from '@tanstack/react-router'
import { Button } from '@/components/ui/button'
import { ErrorMessage } from '@/components/ui/error-message'
import { downloadTemplate, useCheckWells, useLoadWells, useWellImport, verdicts, type ImportRow, type Verdict, type WellImportCheck, type WellImportRecord } from './api'

/** The most rows listed at once; a file may have hundreds. */
const listed = 50

const cell = 'px-3 py-2 align-top'
const head = 'px-3 py-2 text-left text-xs font-semibold uppercase tracking-wide text-slate-500'
const number = (n: number) => n.toLocaleString('en-US')
const some = (n: number, one: string, many: string) => `${number(n)} ${n === 1 ? one : many}`

const verdictWords: Record<Verdict, { text: string; style: string }> = {
  [verdicts.good]: { text: 'Good', style: 'bg-emerald-100 text-emerald-800' },
  [verdicts.wrong]: { text: 'Wrong', style: 'bg-red-100 text-red-800' },
  [verdicts.alreadyHere]: { text: 'Already here', style: 'bg-slate-200 text-slate-700' },
}

const singular: Record<string, string> = { Operators: 'operator', Leases: 'lease', Batteries: 'battery', Fields: 'field', Routes: 'route', Foremen: 'foreman' }

/** "1 operator, 12 leases and 4 routes" */
function inWords(check: WellImportCheck): string {
  const parts = check.wouldAdd.map((x) => some(x.names.length, singular[x.kind] ?? x.kind.toLowerCase(), x.kind.toLowerCase()))
  return parts.length <= 1 ? parts.join('') : `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`
}

function Steps({ at }: { at: 0 | 1 | 2 }) {
  return (
    <ol className="mb-4 flex gap-2 text-sm">
      {['1. Choose the file', '2. Check', '3. Load'].map((label, i) => (
        <li
          key={label}
          aria-current={i === at ? 'step' : undefined}
          className={`rounded-full border px-3 py-1 ${i === at ? 'border-brand-700 bg-brand-700 font-semibold text-white' : 'border-slate-200 bg-white text-slate-500'}`}
        >
          {label}
        </li>
      ))}
    </ol>
  )
}

function Rows({ rows, total }: { rows: ImportRow[]; total: number }) {
  const [all, setAll] = useState(false)
  const needALook = rows.filter((x) => x.verdict !== verdicts.good)
  const shown = all ? rows : needALook
  return (
    <>
      {shown.length > 0 && (
        <div className="mt-4 overflow-x-auto rounded-xl border border-slate-200 bg-white">
          <table aria-label="Rows" className="w-full text-sm">
            <thead className="border-b border-slate-200">
              <tr>
                <th className={head}>Row</th>
                <th className={head}>Well</th>
                <th className={head}>
                  <span className="sr-only">Verdict</span>
                </th>
                <th className={head}>What is wrong</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {shown.slice(0, listed).map((row) => (
                <tr key={row.row}>
                  <td className={cell}>{row.row}</td>
                  <td className={cell}>{row.well}</td>
                  <td className={cell}>
                    <span className={`inline-block whitespace-nowrap rounded-full px-2 text-xs font-semibold ${verdictWords[row.verdict].style}`}>
                      {verdictWords[row.verdict].text}
                    </span>
                  </td>
                  <td className={cell}>
                    {row.reasons.map((reason) => (
                      <div key={reason}>{reason}</div>
                    ))}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p className="mt-2 text-sm text-slate-600">
        {shown.length > listed && <span>and {number(shown.length - listed)} more</span>}
        {shown.length > listed && !all && ' · '}
        {!all && rows.length > needALook.length && (
          <button type="button" className="font-medium text-brand-700 underline" onClick={() => setAll(true)}>
            Show all {number(rows.length)} rows read
          </button>
        )}
      </p>
      {/* The server sends every row it read; a count that differs would mean rows were skipped as empty. */}
      {rows.length !== total && <p className="text-xs text-slate-500">{number(total)} rows of wells in the file.</p>}
    </>
  )
}

function Check({ check }: { check: WellImportCheck }) {
  const ignored = check.ignoredHeadings.map((x) => `"${x}"`)
  return (
    <>
      <dl className="flex flex-wrap gap-3">
        {[
          { n: check.good, label: 'wells ready', style: '' },
          { n: check.wrong, label: 'rows wrong', style: check.wrong > 0 ? 'text-red-700' : '' },
          { n: check.alreadyHere, label: 'already here', style: '' },
        ].map((x) => (
          <div key={x.label} className="rounded-lg border border-slate-200 bg-white px-4 py-2">
            <dd className={`text-xl font-semibold ${x.style}`}>{number(x.n)}</dd>
            <dt className="text-xs text-slate-500">{x.label}</dt>
          </div>
        ))}
      </dl>
      <Rows rows={check.rows} total={check.rowCount} />
      {ignored.length > 0 && (
        <p className="mt-2 text-sm text-slate-600">
          {ignored.length === 1
            ? `Column ${ignored[0]} is not one this import reads and is ignored.`
            : `Columns ${ignored.slice(0, -1).join(', ')} and ${ignored[ignored.length - 1]} are not ones this import reads and are ignored.`}
        </p>
      )}
      {check.wouldAdd.length > 0 && (
        <div className="mt-6">
          <h2 className="text-base font-semibold">What would be added with the wells</h2>
          <p className="text-sm text-slate-600">Names in the file that are not here yet. Look for misspellings: each becomes a new one.</p>
          <div className="mt-2 overflow-x-auto rounded-xl border border-slate-200 bg-white">
            <table aria-label="What would be added with the wells" className="w-full text-sm">
              <tbody className="divide-y divide-slate-100">
                {check.wouldAdd.map((x) => (
                  <tr key={x.kind}>
                    <th scope="row" className={`${cell} w-40 text-left font-medium`}>
                      {x.kind}
                    </th>
                    <td className={cell}>{x.names.join(', ')}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {check.lookAlikes.map((x) => (
            <p key={x} className="mt-2 text-sm text-amber-800">
              {x}
            </p>
          ))}
        </div>
      )}
    </>
  )
}

function Loaded({ loaded }: { loaded: WellImportRecord[] }) {
  return (
    <>
      <h2 className="mt-8 text-base font-semibold">Loaded before</h2>
      {loaded.length === 0 ? (
        <p className="mt-2 text-sm text-slate-600">Nothing has been loaded yet.</p>
      ) : (
        <div className="mt-2 overflow-x-auto rounded-xl border border-slate-200 bg-white">
          <table aria-label="Loaded before" className="w-full text-sm">
            <thead className="border-b border-slate-200">
              <tr>
                <th className={head}>When</th>
                <th className={head}>Who</th>
                <th className={head}>File</th>
                <th className={head}>Added</th>
                <th className={head}>Left alone</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {loaded.map((x) => (
                <tr key={x.id}>
                  <td className={`${cell} whitespace-nowrap`}>{x.atText}</td>
                  <td className={cell}>{x.who}</td>
                  <td className={cell}>{x.fileName}</td>
                  <td className={cell}>{x.addedText}</td>
                  <td className={cell}>{x.alreadyHere > 0 ? `${number(x.alreadyHere)} already here` : ''}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  )
}

/** Add many wells at once from an Excel file: choose it, see what it would do, then load it. */
export function ImportWellsPage() {
  const page = useWellImport()
  const check = useCheckWells()
  const load = useLoadWells()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [refusal, setRefusal] = useState<string | null>(null)
  const [templateError, setTemplateError] = useState<unknown>(null)

  const maxBytes = page.data?.maxBytes ?? 5 * 1024 * 1024
  const megabytes = Math.round(maxBytes / (1024 * 1024))
  // After a load that found something changed, the check to show is the one the load made.
  const result = load.data
  const shown = result && !result.loaded ? result.check : check.data
  const done = result?.loaded === true ? result : null
  const step = done ? 2 : file && shown ? 1 : 0

  function startOver() {
    setFile(null)
    setRefusal(null)
    check.reset()
    load.reset()
    if (input.current) {
      input.current.value = ''
    }
  }

  function chosen(event: ChangeEvent<HTMLInputElement>) {
    const picked = event.target.files?.[0]
    startOver()
    if (!picked) {
      return
    }

    if (!picked.name.toLowerCase().endsWith('.xlsx')) {
      setRefusal('Choose an Excel workbook (.xlsx). Save a .xls or .csv file as .xlsx first.')
      return
    }

    if (picked.size > maxBytes) {
      setRefusal(`The file is larger than ${megabytes} MB.`)
      return
    }

    setFile(picked)
    check.mutate(picked)
  }

  return (
    <div>
      <h1 className="text-2xl font-semibold">Import wells</h1>
      <p className="mt-1 text-sm text-slate-600">
        Add many wells at once from an Excel file. Nothing is changed or removed: a well that is already here is left as it is.
      </p>
      <ErrorMessage error={page.error} />

      {/* Refused the page itself (an account limited to part of the organization, say), there is nothing here to use. */}
      {!page.isError && (
      <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
        <Steps at={step} />
        {step === 0 && (
          <>
            <p className="text-sm text-slate-700">
              Start from the template. It has the headings, an example row, and a sheet of the statuses, classes and lift types set up here.{' '}
              <button
                type="button"
                className="font-semibold text-brand-700 underline"
                onClick={() => {
                  setTemplateError(null)
                  downloadTemplate().catch(setTemplateError)
                }}
              >
                Download the template
              </button>
            </p>
            {templateError !== null && <ErrorMessage error={templateError} />}
            <div className="mt-4 rounded-xl border-2 border-dashed border-slate-300 bg-slate-50 p-6 text-center text-sm text-slate-600">
              <label htmlFor="import-file" className="block font-medium text-slate-800">
                The filled-in file
              </label>
              <input
                id="import-file"
                ref={input}
                type="file"
                accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                className="mx-auto mt-2 block text-sm"
                disabled={check.isPending}
                onChange={chosen}
              />
              <span className="mt-2 block text-xs text-slate-500">
                .xlsx · up to {number(page.data?.maxRows ?? 500)} wells · up to {megabytes} MB
              </span>
            </div>
            <p className="mt-3 text-sm text-slate-600">Choosing a file checks it. Nothing is added until you press Load.</p>
            {check.isPending && (
              <p role="status" className="mt-2 text-sm text-slate-500">
                Checking {file?.name}…
              </p>
            )}
            {refusal && (
              <p role="alert" className="mt-2 text-sm text-red-700">
                {refusal}
              </p>
            )}
            <ErrorMessage error={check.error} />
          </>
        )}

        {step === 1 && file && shown && (
          <>
            <p className="mb-3 text-sm text-slate-600">
              {file.name} · sheet "{shown.sheetName}" · {some(shown.rowCount, 'row', 'rows')}
            </p>
            {result && !result.loaded && shown.wrong > 0 && (
              <p role="alert" className="mb-3 text-sm font-medium text-red-700">
                Something changed since the file was checked. Nothing was added.
              </p>
            )}
            {shown.wrong > 0 ? (
              <p className="mb-4 rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-900">
                <strong>{shown.wrong === 1 ? '1 row is wrong, so nothing can be loaded yet.' : `${number(shown.wrong)} rows are wrong, so nothing can be loaded yet.`}</strong>{' '}
                Correct {shown.wrong === 1 ? 'it' : 'them'} in the file and choose it again. Nothing has been added.
              </p>
            ) : shown.good === 0 ? (
              <p className="mb-4 rounded-lg border border-slate-200 bg-slate-50 px-4 py-3 text-sm text-slate-800">
                Every well in the file is already here. There is nothing to load.
              </p>
            ) : (
              <p className="mb-4 rounded-lg border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-900">
                <strong>Ready to load.</strong> {some(shown.good, 'well', 'wells')}
                {shown.wouldAdd.length > 0 ? `, with ${inWords(shown)} that ${shown.wouldAdd.length === 1 && shown.wouldAdd[0].names.length === 1 ? 'is' : 'are'} not here yet` : ''}.
                {shown.alreadyHere > 0 &&
                  ` ${shown.alreadyHere === 1 ? '1 well is already here and will be left as it is.' : `${number(shown.alreadyHere)} wells are already here and will be left as they are.`}`}
              </p>
            )}
            <Check check={shown} />
            <ErrorMessage error={load.error} />
            <div className="mt-5 flex gap-2">
              <Button variant="outline" onClick={startOver} disabled={load.isPending}>
                Choose another file
              </Button>
              {shown.wrong === 0 && shown.good > 0 && (
                <Button onClick={() => load.mutate(file)} disabled={load.isPending}>
                  {load.isPending ? 'Loading…' : `Load ${some(shown.good, 'well', 'wells')}`}
                </Button>
              )}
            </div>
          </>
        )}

        {done?.record && (
          <>
            <p className="rounded-lg border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-900">
              <strong>{some(done.record.wells, 'well', 'wells')} added.</strong>{' '}
              {done.record.addedText.includes(' · ') && `Also ${done.record.addedText.split(' · ').slice(1).join(' · ')}. `}
              <Link to="/wells" className="font-medium underline">
                Open Wells
              </Link>
            </p>
            <p className="mt-3 text-sm text-slate-600">There is no undo. A well that should not be here is deleted from its own page.</p>
            <div className="mt-4">
              <Button variant="outline" onClick={startOver}>
                Load another file
              </Button>
            </div>
          </>
        )}
      </div>
      )}

      {page.data && <Loaded loaded={page.data.loaded} />}
    </div>
  )
}

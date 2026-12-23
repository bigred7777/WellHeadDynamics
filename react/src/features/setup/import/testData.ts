import { http, HttpResponse } from 'msw'
import { server } from '@/test/server'
import { verdicts, type WellImportCheck, type WellImportPage, type WellImportRecord, type WellImportResult } from './api'

export const canImport = {
  tenant: { name: 'Caprock Ridge Energy', isAvailable: true },
  grantedPolicies: { 'WellStrap.Setup': true, 'WellStrap.Wells': true, 'WellStrap.Wells.Edit': true },
}

export const record = (overrides: Partial<WellImportRecord> = {}): WellImportRecord => ({
  id: 'load-1', atText: 'Dec 23, 2026 · 10:14 AM', who: 'admin', fileName: 'caprock-wells.xlsx',
  addedText: '238 wells · 3 operators · 12 leases', wells: 238, alreadyHere: 2,
  ...overrides,
})

export const page = (loaded: WellImportRecord[] = [record()]): WellImportPage => ({ maxRows: 2000, maxBytes: 5 * 1024 * 1024, loaded })

/** A check with four wrong rows, one already here, and the rest good. */
export const troubled = (): WellImportCheck => ({
  sheetName: 'Wells', rowCount: 244, good: 238, wrong: 4, alreadyHere: 2,
  rows: [
    { row: 2, well: 'Mesa Verde Unit # 1', verdict: verdicts.good, reasons: [] },
    { row: 4, well: 'Mesa Verde Unit # 7', verdict: verdicts.wrong, reasons: ['Status "Producing oil" is not one of the statuses set up here. See the Lists sheet of the template.', 'Total depth "deep" is not a number.'] },
    { row: 12, well: '', verdict: verdicts.wrong, reasons: ['Well number is missing.'] },
    { row: 57, well: 'Mesa Verde Unit # 5', verdict: verdicts.alreadyHere, reasons: ['Same API number as a well already here. It will be left as it is.'] },
  ],
  wouldAdd: [
    { kind: 'Operators', names: ['Juniper Partner'] },
    { kind: 'Leases', names: ['Mesa Verde Unit', 'Cottonwood Draw'] },
  ],
  lookAlikes: ['"Juniper Partner" is one letter from "Juniper Partners". If they are the same operator, correct the file.'],
  ignoredHeadings: ['Pumper', 'County'],
})

/** A check with nothing wrong: `good` wells ready and `alreadyHere` left alone. */
export const clean = (good = 240, alreadyHere = 2): WellImportCheck => ({
  sheetName: 'Wells', rowCount: good + alreadyHere, good, wrong: 0, alreadyHere,
  rows: [
    ...Array.from({ length: Math.min(good, 60) }, (_, i) => ({ row: i + 2, well: `Flats Unit # ${i + 1}`, verdict: verdicts.good, reasons: [] })),
    ...Array.from({ length: alreadyHere }, (_, i) => ({ row: 500 + i, well: `Mesa Verde Unit # ${i + 1}`, verdict: verdicts.alreadyHere, reasons: ['A well of this lease and number is already here. It will be left as it is.'] })),
  ],
  wouldAdd: good > 0 ? [{ kind: 'Operators', names: ['Red Mesa Oil'] }, { kind: 'Leases', names: ['Flats Unit'] }] : [],
  lookAlikes: [],
  ignoredHeadings: [],
})

export const refused = (code: string, message: string) => HttpResponse.json({ error: { code, message } }, { status: 403 })

interface Answers {
  check?: () => WellImportCheck | Response
  load?: () => WellImportResult | Response
  loaded?: WellImportRecord[]
}

/** Answers the import routes and keeps the files it is sent. */
export function answerImport({ check = clean, load, loaded = [record()] }: Answers = {}) {
  let list = loaded
  const checked: File[] = []
  const sent: File[] = []
  const fileOf = async (request: Request) => (await request.formData()).get('file') as File
  server.use(
    http.get('*/api/app/well-import', () => HttpResponse.json(page(list))),
    http.post('*/api/app/well-import/check', async ({ request }) => {
      checked.push(await fileOf(request))
      const answer = check()
      return answer instanceof Response ? answer : HttpResponse.json(answer)
    }),
    http.post('*/api/app/well-import/load', async ({ request }) => {
      sent.push(await fileOf(request))
      const answer = load ? load() : { loaded: true, check: clean(), record: record({ id: 'load-new', wells: 240, addedText: '240 wells · 1 operator · 1 lease', atText: 'Dec 23, 2026 · 11:02 AM' }) }
      if (answer instanceof Response) {
        return answer
      }

      if (answer.loaded && answer.record) {
        list = [answer.record, ...list]
      }

      return HttpResponse.json(answer)
    }),
  )
  return { checked, sent }
}

export const xlsx = (name = 'caprock-wells.xlsx') => new File(['workbook'], name, { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })

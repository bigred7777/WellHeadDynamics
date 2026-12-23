import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiDownload, apiFetch } from '@/lib/api/client'

/*
 * Import wells from an Excel file:
 *   GET  /api/app/well-import            the limits, and every load so far
 *   GET  /api/app/well-import/template   the workbook to fill in
 *   POST /api/app/well-import/check      the file, as a form: what loading it would do
 *   POST /api/app/well-import/load       the same file again: checked afresh, then added
 * The file is never kept on the server, so the page holds it between the two.
 */
const base = '/api/app/well-import'

export const verdicts = { good: 0, wrong: 1, alreadyHere: 2 } as const
export type Verdict = (typeof verdicts)[keyof typeof verdicts]

export interface ImportRow {
  /** The row's number in the spreadsheet. */
  row: number
  /** "Mesa Verde Unit # 7", as far as the row says. */
  well: string
  verdict: Verdict
  reasons: string[]
}

export interface ImportNewNames {
  /** "Operators", "Leases", "Batteries", "Fields", "Routes" or "Foremen". */
  kind: string
  names: string[]
}

export interface WellImportCheck {
  sheetName: string
  rowCount: number
  good: number
  wrong: number
  alreadyHere: number
  rows: ImportRow[]
  wouldAdd: ImportNewNames[]
  /** New names one letter from another of their kind, each as a sentence. */
  lookAlikes: string[]
  ignoredHeadings: string[]
}

export interface WellImportRecord {
  id: string
  atText: string
  who: string
  fileName: string
  /** "238 wells · 3 operators · 12 leases" */
  addedText: string
  wells: number
  alreadyHere: number
}

export interface WellImportPage {
  maxRows: number
  maxBytes: number
  loaded: WellImportRecord[]
}

export interface WellImportResult {
  /** False when the file, checked afresh, had a row that is wrong: nothing was added. */
  loaded: boolean
  check: WellImportCheck
  record: WellImportRecord | null
}

export const wellImportKey = ['well-import'] as const

export function useWellImport() {
  return useQuery({ queryKey: wellImportKey, queryFn: () => apiFetch<WellImportPage>(base) })
}

function asForm(file: File): FormData {
  const form = new FormData()
  // The name is given outright: it is what the record of the load shows.
  form.append('file', file, file.name)
  return form
}

export function useCheckWells() {
  return useMutation({ mutationFn: (file: File) => apiFetch<WellImportCheck>(`${base}/check`, { method: 'POST', body: asForm(file) }) })
}

export function useLoadWells() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => apiFetch<WellImportResult>(`${base}/load`, { method: 'POST', body: asForm(file) }),
    // Wells, leases, operators and the lists may all have grown.
    onSuccess: (result) => (result.loaded ? queryClient.invalidateQueries() : undefined),
  })
}

/** Asks for the template and hands it to the browser to save, under the name the server gave it. */
export async function downloadTemplate() {
  const { blob, fileName } = await apiDownload(`${base}/template`)
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName ?? 'wellstrap-wells-template.xlsx'
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(url)
}

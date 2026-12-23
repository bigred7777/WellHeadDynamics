import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { SetupLayout } from '../SetupLayout'
import { setupGranted } from '../testData'
import { ImportWellsPage } from './ImportWellsPage'
import { answerImport, canImport, clean, record, refused, troubled, xlsx } from './testData'

const show = () => renderWithProviders(<ImportWellsPage />, { ...canImport, route: '/setup/import-wells' })
const choose = async (file: File = xlsx()) => userEvent.upload(await screen.findByLabelText('The filled-in file'), file, { applyAccept: false })

describe('ImportWellsPage', () => {
  it('is one of the setup pages for someone who may also edit wells', async () => {
    const withEdit = renderWithProviders(<SetupLayout />, { ...setupGranted, grantedPolicies: { ...setupGranted.grantedPolicies, 'WellStrap.Wells.Edit': true } })
    expect(await screen.findByRole('link', { name: 'Import wells' })).toHaveAttribute('href', '/setup/import-wells')
    withEdit.unmount()

    renderWithProviders(<SetupLayout />, { ...setupGranted, grantedPolicies: { 'WellStrap.Setup': true, 'WellStrap.Wells': true } })
    await screen.findByRole('link', { name: 'Operators' })
    expect(screen.queryByRole('link', { name: 'Import wells' })).not.toBeInTheDocument()
  })

  it('explains itself, offers the template, and lists what was loaded before', async () => {
    answerImport()
    show()

    expect(await screen.findByRole('heading', { level: 1, name: 'Import wells' })).toBeInTheDocument()
    expect(screen.getByText(/Nothing is changed or removed: a well that is already here is left as it is\./)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Download the template' })).toBeInTheDocument()
    expect(await screen.findByText('.xlsx · up to 500 wells · up to 5 MB')).toBeInTheDocument()
    expect(screen.getByText('Choosing a file checks it. Nothing is added until you press Load.')).toBeInTheDocument()

    const before = within(await screen.findByRole('table', { name: 'Loaded before' }))
    const row = within(before.getByText('caprock-wells.xlsx').closest('tr') as HTMLElement)
    expect(row.getByText('Dec 23, 2026 · 10:14 AM')).toBeInTheDocument()
    expect(row.getByText('admin')).toBeInTheDocument()
    expect(row.getByText('238 wells · 3 operators · 12 leases')).toBeInTheDocument()
    expect(row.getByText('2 already here')).toBeInTheDocument()
  })

  it('says why, and offers nothing to choose, to someone the page is not for', async () => {
    server.use(http.get('*/api/app/well-import', () => refused('WellStrap:WellImport:NotYours', 'Importing wells needs an account that is not limited to part of the organization.')))
    show()

    expect(await screen.findByRole('alert')).toHaveTextContent('Importing wells needs an account that is not limited to part of the organization.')
    expect(screen.queryByLabelText('The filled-in file')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Download the template' })).not.toBeInTheDocument()
  })

  it('says so when nothing has been loaded yet', async () => {
    answerImport({ loaded: [] })
    show()

    expect(await screen.findByText('Nothing has been loaded yet.')).toBeInTheDocument()
  })

  it('downloads the template under the name the server gives it', async () => {
    answerImport()
    server.use(
      http.get('*/api/app/well-import/template', () =>
        new HttpResponse(new TextEncoder().encode('template'), { headers: { 'Content-Disposition': "attachment; filename*=UTF-8''wellstrap-wells-template.xlsx" } }),
      ),
    )
    const names: string[] = []
    URL.createObjectURL = vi.fn(() => 'blob:test')
    URL.revokeObjectURL = vi.fn()
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      names.push(this.download)
    })
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Download the template' }))

    await waitFor(() => expect(names).toEqual(['wellstrap-wells-template.xlsx']))
    click.mockRestore()
  })

  it('checks a chosen file and shows what is wrong, what is already here and what would be added', async () => {
    const { checked, sent } = answerImport({ check: troubled })
    show()

    await choose()

    expect(await screen.findByText('4 rows are wrong, so nothing can be loaded yet.')).toBeInTheDocument()
    expect(screen.getByText(/Correct them in the file and choose it again\. Nothing has been added\./)).toBeInTheDocument()
    // One file went to be checked. (Its name on the wire is not asserted: this test environment renames every file "blob".)
    expect(checked).toHaveLength(1)
    expect(await checked[0].text()).toBe('workbook')
    expect(screen.getByText('caprock-wells.xlsx · sheet "Wells" · 244 rows')).toBeInTheDocument()
    expect(within(screen.getByText('wells ready').parentElement as HTMLElement).getByText('238')).toBeInTheDocument()
    expect(within(screen.getByText('rows wrong').parentElement as HTMLElement).getByText('4')).toBeInTheDocument()
    expect(within(screen.getByText('already here').parentElement as HTMLElement).getByText('2')).toBeInTheDocument()

    const rows = within(screen.getByRole('table', { name: 'Rows' }))
    const seven = within(rows.getByText('Mesa Verde Unit # 7').closest('tr') as HTMLElement)
    expect(seven.getByText('4')).toBeInTheDocument()
    expect(seven.getByText('Wrong')).toBeInTheDocument()
    expect(seven.getByText('Status "Producing oil" is not one of the statuses set up here. See the Lists sheet of the template.')).toBeInTheDocument()
    expect(seven.getByText('Total depth "deep" is not a number.')).toBeInTheDocument()
    expect(within(rows.getByText('Well number is missing.').closest('tr') as HTMLElement).getByText('12')).toBeInTheDocument()
    expect(within(rows.getByText('Mesa Verde Unit # 5').closest('tr') as HTMLElement).getByText('Already here')).toBeInTheDocument()
    // Good rows are not listed until asked for.
    expect(rows.queryByText('Mesa Verde Unit # 1')).not.toBeInTheDocument()

    const adds = within(screen.getByRole('table', { name: 'What would be added with the wells' }))
    expect(within(adds.getByText('Operators').closest('tr') as HTMLElement).getByText('Juniper Partner')).toBeInTheDocument()
    expect(within(adds.getByText('Leases').closest('tr') as HTMLElement).getByText('Mesa Verde Unit, Cottonwood Draw')).toBeInTheDocument()
    expect(screen.getByText('"Juniper Partner" is one letter from "Juniper Partners". If they are the same operator, correct the file.')).toBeInTheDocument()
    expect(screen.getByText('Columns "Pumper" and "County" are not ones this import reads and are ignored.')).toBeInTheDocument()

    // Nothing to press that would load it.
    expect(screen.queryByRole('button', { name: /^Load \d/ })).not.toBeInTheDocument()
    expect(sent).toEqual([])
  })

  it('shows every row when asked', async () => {
    answerImport({ check: troubled })
    show()
    await choose()

    await userEvent.click(await screen.findByRole('button', { name: 'Show all 4 rows read' }))

    const rows = within(screen.getByRole('table', { name: 'Rows' }))
    expect(within(rows.getByText('Mesa Verde Unit # 1').closest('tr') as HTMLElement).getByText('Good')).toBeInTheDocument()
  })

  it('offers to load a file with nothing wrong, loads the same file, and says what was added', async () => {
    const { checked, sent } = answerImport()
    show()
    const file = xlsx()

    await choose(file)

    expect(await screen.findByText('Ready to load.')).toBeInTheDocument()
    expect(screen.getByText(/240 wells, with 1 operator and 1 lease that are not here yet\. 2 wells are already here and will be left as they are\./)).toBeInTheDocument()
    // With nothing wrong, there are only the wells already here to look at.
    expect(within(screen.getByRole('table', { name: 'Rows' })).getAllByText('Already here')).toHaveLength(2)

    await userEvent.click(screen.getByRole('button', { name: 'Load 240 wells' }))

    expect(await screen.findByText('240 wells added.')).toBeInTheDocument()
    expect(screen.getByText(/Also 1 operator · 1 lease\./)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open Wells' })).toHaveAttribute('href', '/wells')
    expect(screen.getByText('There is no undo. A well that should not be here is deleted from its own page.')).toBeInTheDocument()
    expect(sent).toHaveLength(1)
    expect(await sent[0].text()).toBe(await checked[0].text())
    // The record now has the new load, first.
    await waitFor(() => expect(screen.getByText('Dec 23, 2026 · 11:02 AM')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: /^Load \d/ })).not.toBeInTheDocument()
  })

  it('cuts a long list of rows and says how many more there are', async () => {
    answerImport({ check: () => clean(60, 0) })
    show()
    await choose()

    await userEvent.click(await screen.findByRole('button', { name: 'Show all 60 rows read' }))

    const rows = within(screen.getByRole('table', { name: 'Rows' }))
    expect(rows.getAllByText('Good')).toHaveLength(50)
    expect(screen.getByText('and 10 more')).toBeInTheDocument()
  })

  it('says there is nothing to load when every well is already here', async () => {
    answerImport({ check: () => clean(0, 3) })
    show()
    await choose()

    expect(await screen.findByText('Every well in the file is already here. There is nothing to load.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Load \d/ })).not.toBeInTheDocument()
  })

  it('shows the new check when something changed before the load', async () => {
    answerImport({ load: () => ({ loaded: false, check: troubled(), record: null }) })
    show()
    await choose()

    await userEvent.click(await screen.findByRole('button', { name: 'Load 240 wells' }))

    expect(await screen.findByText('Something changed since the file was checked. Nothing was added.')).toBeInTheDocument()
    expect(screen.getByText('4 rows are wrong, so nothing can be loaded yet.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Load \d/ })).not.toBeInTheDocument()
  })

  it('goes back to the start for another file', async () => {
    answerImport({ check: troubled })
    show()
    await choose()

    await userEvent.click(await screen.findByRole('button', { name: 'Choose another file' }))

    expect(screen.queryByText('4 rows are wrong, so nothing can be loaded yet.')).not.toBeInTheDocument()
    expect(screen.getByLabelText('The filled-in file')).toBeInTheDocument()
  })

  it('shows the sentence when the file is refused, at the first step', async () => {
    answerImport({ check: () => refused('WellStrap:WellImport:MissingColumn', 'The sheet has no column headed Status.') })
    show()
    await choose()

    expect(await screen.findByRole('alert')).toHaveTextContent('The sheet has no column headed Status.')
    expect(screen.getByLabelText('The filled-in file')).toBeInTheDocument()
  })

  it('shows the sentence when the load itself is refused, and keeps the check', async () => {
    answerImport({ load: () => refused('WellStrap:WellImport:NotYours', 'Importing wells needs an account that is not limited to part of the organization.') })
    show()
    await choose()
    await userEvent.click(await screen.findByRole('button', { name: 'Load 240 wells' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Importing wells needs an account that is not limited to part of the organization.')
    expect(screen.getByRole('button', { name: 'Load 240 wells' })).toBeInTheDocument()
  })

  it('refuses a file that is not .xlsx, or is too big, without sending it', async () => {
    const { checked } = answerImport()
    show()

    await choose(new File(['a,b'], 'wells.csv', { type: 'text/csv' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Choose an Excel workbook (.xlsx). Save a .xls or .csv file as .xlsx first.')

    const big = xlsx('big.xlsx')
    Object.defineProperty(big, 'size', { value: 5 * 1024 * 1024 + 1 })
    await choose(big)
    expect(await screen.findByRole('alert')).toHaveTextContent('The file is larger than 5 MB.')
    expect(checked).toEqual([])
    expect(record().id).toBe('load-1')
  })
})

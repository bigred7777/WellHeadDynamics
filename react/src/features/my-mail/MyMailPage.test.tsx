import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { coversText, frequencies, mailKinds, outcomes, weekdays } from './api'
import { reportDates } from '@/features/reports/api'
import { MyMailPage } from './MyMailPage'
import { answerMyMail, myMail, refused, sentLine, tenantUser } from './testData'

const show = () => renderWithProviders(<MyMailPage />, { ...tenantUser, route: '/my-mail' })
const rowOf = (text: string) => screen.getByText(text).closest('tr') as HTMLElement

describe('MyMailPage', () => {
  it('says where mail goes and lists what is scheduled, with what each covers and when it goes next', async () => {
    answerMyMail()
    show()

    expect(await screen.findByRole('heading', { level: 1, name: 'My mail' })).toBeInTheDocument()
    expect(await screen.findByText(/What WellStrap mails to r\.castillo@caprock\.example, by Caprock Ridge Energy's clock \(Central \(Chicago\)\)\./)).toBeInTheDocument()
    expect(screen.getByText(/Each message holds only the wells you may see\./)).toBeInTheDocument()

    const scheduled = within(screen.getByRole('table', { name: 'Scheduled' }))
    const today = within(scheduled.getByText('Weekdays at 6:00 AM').closest('tr') as HTMLElement)
    expect(today.getByText('Today')).toBeInTheDocument()
    expect(today.getByText('Thu, Dec 24 at 6:00 AM')).toBeInTheDocument()
    const report = within(scheduled.getByText('Weekly, Monday at 6:00 AM').closest('tr') as HTMLElement)
    expect(report.getByText('Daily production')).toBeInTheDocument()
    expect(report.getByText('Report · Route: North Loop')).toBeInTheDocument()
    expect(report.getByText('Covers the seven days before the day it is sent.')).toBeInTheDocument()
    expect(report.getByText('Mon, Dec 28 at 6:00 AM')).toBeInTheDocument()
  })

  it('shows what became of each message in the last thirty days', async () => {
    answerMyMail()
    show()

    const sent = within(await screen.findByRole('table', { name: 'Sent in the last 30 days' }))
    expect(within(sent.getByText('Wed, Dec 23 · 6:02 AM').closest('tr') as HTMLElement).getByText('25 things across 212 wells')).toBeInTheDocument()
    expect(within(sent.getByText('Tue, Dec 22 · 9:14 AM').closest('tr') as HTMLElement).getByText('Sent late')).toBeInTheDocument()
    const failed = within(sent.getByText('Mon, Dec 21 · 6:01 AM').closest('tr') as HTMLElement)
    expect(failed.getByText('Not sent')).toBeInTheDocument()
    expect(failed.getByText('The mail service could not be reached. It will be tried once more.')).toBeInTheDocument()
  })

  it('says so when nothing is scheduled or sent yet', async () => {
    answerMyMail(myMail({ scheduled: [], sent: [] }))
    show()

    expect(await screen.findByText('Nothing is scheduled. Press Add to have Today or a report mailed to you.')).toBeInTheDocument()
    expect(screen.getByText('Nothing has been sent yet.')).toBeInTheDocument()
  })

  it('adds Today on weekdays at an hour, skipping empty mornings if asked', async () => {
    const { added } = answerMyMail(myMail({ scheduled: [] }))
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Add to my mail' }))
    expect(dialog.getByLabelText('What')).toHaveValue('today')
    expect(dialog.getByLabelText('At')).toHaveValue('6')
    // Monday to Friday are ticked to begin with.
    expect(['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map((day) => (dialog.getByLabelText(day) as HTMLInputElement).checked)).toEqual([true, true, true, true, true, false, false])
    expect(dialog.queryByLabelText('Report')).not.toBeInTheDocument()

    await userEvent.selectOptions(dialog.getByLabelText('At'), '5:00 AM')
    await userEvent.click(dialog.getByLabelText('Sat'))
    await userEvent.click(dialog.getByLabelText('Mon'))
    await userEvent.click(dialog.getByLabelText('Skip a morning with nothing to show'))
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(added).toEqual([{ kind: mailKinds.today, frequency: frequencies.daily, hour: 5, days: weekdays - 1 + 32, skipEmpty: true }]))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('adds a report from those that need no well, weekly on a day or monthly on the 1st', async () => {
    const { added } = answerMyMail()
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Add to my mail' }))
    await userEvent.selectOptions(dialog.getByLabelText('What'), 'A report')
    const report = await dialog.findByLabelText('Report')
    expect(within(report).getAllByRole('option').map((x) => x.textContent)).toEqual(['Casing', 'Daily production', 'Injection monthly', 'Stock on hand', 'Well list', 'Well test detail'])
    expect(dialog.getByText(/Added here, it covers everything you may see\./)).toBeInTheDocument()

    await userEvent.selectOptions(report, 'Daily production')
    expect(dialog.getByText('Covers the day before it is sent.')).toBeInTheDocument()
    await userEvent.selectOptions(dialog.getByLabelText('How often'), 'Weekly')
    expect(dialog.getByText('Covers the seven days before the day it is sent.')).toBeInTheDocument()
    await userEvent.selectOptions(dialog.getByLabelText('On'), 'Wednesday')
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(added).toEqual([{ kind: mailKinds.report, reportKey: 'daily-production', frequency: frequencies.weekly, hour: 6, days: 4, skipEmpty: false }]))

    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const again = within(await screen.findByRole('dialog', { name: 'Add to my mail' }))
    await userEvent.selectOptions(again.getByLabelText('What'), 'A report')
    await userEvent.selectOptions(await again.findByLabelText('Report'), 'Stock on hand')
    await userEvent.selectOptions(again.getByLabelText('How often'), 'Monthly')
    expect(again.getByText('On the 1st of each month.')).toBeInTheDocument()
    expect(again.getByText('Covers the day before it is sent.')).toBeInTheDocument()
    await userEvent.click(again.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(added[1]).toEqual({ kind: mailKinds.report, reportKey: 'stock-on-hand', frequency: frequencies.monthly, hour: 6, days: 0, skipEmpty: false }))
  })

  it('shows the sentence when what is asked for is refused, and keeps the dialog open', async () => {
    answerMyMail()
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const dialog = within(await screen.findByRole('dialog'))
    await userEvent.selectOptions(dialog.getByLabelText('At'), '11:00 PM')
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))

    expect(await dialog.findByRole('alert')).toHaveTextContent('You already have this scheduled at that time.')
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('will not save a daily mail with no day ticked', async () => {
    const { added } = answerMyMail()
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const dialog = within(await screen.findByRole('dialog'))
    for (const day of ['Mon', 'Tue', 'Wed', 'Thu', 'Fri']) {
      await userEvent.click(dialog.getByLabelText(day))
    }

    expect(dialog.getByRole('button', { name: 'Save' })).toBeDisabled()
    expect(dialog.getByText('Choose at least one day.')).toBeInTheDocument()
    expect(added).toEqual([])
  })

  it('changes when a mail goes and leaves what it is alone', async () => {
    const { changed } = answerMyMail()
    show()

    await screen.findByText('Weekly, Monday at 6:00 AM')
    await userEvent.click(within(rowOf('Weekly, Monday at 6:00 AM')).getByRole('button', { name: 'Change' }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Change Daily production' }))
    expect(dialog.queryByLabelText('What')).not.toBeInTheDocument()
    expect(dialog.getByText('Daily production · Route: North Loop')).toBeInTheDocument()
    expect(dialog.getByLabelText('How often')).toHaveValue(String(frequencies.weekly))
    expect(dialog.getByLabelText('On')).toHaveValue('1')

    await userEvent.selectOptions(dialog.getByLabelText('How often'), 'Daily')
    await userEvent.selectOptions(dialog.getByLabelText('At'), '7:00 AM')
    await userEvent.click(dialog.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(changed).toEqual([{ id: 'mail-report', body: { frequency: frequencies.daily, hour: 7, days: weekdays, skipEmpty: false } }]))
  })

  it('asks before stopping one', async () => {
    const { stopped } = answerMyMail()
    show()

    await screen.findByText('Weekdays at 6:00 AM')
    await userEvent.click(within(rowOf('Weekdays at 6:00 AM')).getByRole('button', { name: 'Stop' }))
    const confirm = within(await screen.findByRole('dialog', { name: 'Stop mailing Today?' }))
    expect(confirm.getByText(/What was sent stays listed below\./)).toBeInTheDocument()
    expect(stopped).toEqual([])

    await userEvent.click(confirm.getByRole('button', { name: 'Stop' }))

    await waitFor(() => expect(stopped).toEqual(['mail-today']))
    await waitFor(() => expect(screen.queryByText('Weekdays at 6:00 AM')).not.toBeInTheDocument())
  })

  it('sends one now and says what became of it', async () => {
    const { sentNow } = answerMyMail()
    show()

    await screen.findByText('Weekdays at 6:00 AM')
    await userEvent.click(within(rowOf('Weekdays at 6:00 AM')).getByRole('button', { name: 'Send now' }))

    expect(await screen.findByText('Today: Sent. 25 things across 212 wells')).toHaveAttribute('role', 'status')
    expect(sentNow).toEqual(['mail-today'])
    expect(await screen.findByText('Wed, Dec 23 · 9:30 AM')).toBeInTheDocument()
  })

  it('says why when a message sent now did not go', async () => {
    answerMyMail(myMail(), () => sentLine({ id: 'send-now', outcome: outcomes.notSent, outcomeText: 'Not sent', note: 'The mail service refused your address.' }))
    show()

    await screen.findByText('Weekdays at 6:00 AM')
    await userEvent.click(within(rowOf('Weekdays at 6:00 AM')).getByRole('button', { name: 'Send now' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Today: Not sent. The mail service refused your address.')
  })

  it('shows the sentence when sending now is refused', async () => {
    answerMyMail(myMail(), () => refused('WellStrap:ScheduledMail:SwitchedOff', 'Scheduled mail is switched off for this organization.'))
    show()

    await screen.findByText('Weekdays at 6:00 AM')
    await userEvent.click(within(rowOf('Weekdays at 6:00 AM')).getByRole('button', { name: 'Send now' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Scheduled mail is switched off for this organization.')
  })

  it('says nothing can be scheduled when the site cannot send mail', async () => {
    answerMyMail(myMail({ mailIsSetUp: false, scheduled: [] }))
    show()

    expect(await screen.findByText('This site is not set up to send mail, so nothing can be scheduled. Whoever looks after the site sets it up.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add' })).not.toBeInTheDocument()
  })

  it('says the organization has it turned off, keeps the list, and offers no sending', async () => {
    answerMyMail(myMail({ switchIsOn: false }))
    show()

    expect(await screen.findByText('Caprock Ridge Energy has scheduled mail turned off. What you had scheduled is kept and is not being sent.')).toBeInTheDocument()
    expect(screen.getByText('Weekdays at 6:00 AM')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Send now' })).not.toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'Stop' })).toHaveLength(2)
  })

  it('offers no more once the most a person may have is reached', async () => {
    answerMyMail(myMail({ max: 2 }))
    show()

    expect(await screen.findByText('You have the most a person may have, 2. Stop one to add another.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add' })).not.toBeInTheDocument()
  })
})

describe('what a mailed report covers', () => {
  it('follows from the dates the report takes and how often it goes, as the server says it', () => {
    expect(coversText(reportDates.range, frequencies.daily)).toBe('Covers the day before it is sent.')
    expect(coversText(reportDates.range, frequencies.weekly)).toBe('Covers the seven days before the day it is sent.')
    expect(coversText(reportDates.range, frequencies.monthly)).toBe('Covers last month.')
    expect(coversText(reportDates.day, frequencies.weekly)).toBe('Covers the day before it is sent.')
    expect(coversText(reportDates.asOf, frequencies.daily)).toBe('As things stand on the day it is sent.')
    expect(coversText(reportDates.none, frequencies.daily)).toBe('As things stand when it is sent.')
    expect(coversText(reportDates.monthRange, frequencies.daily)).toBe('Covers the month the day before falls in.')
    expect(coversText(reportDates.monthRange, frequencies.monthly)).toBe('Covers last month.')
  })
})

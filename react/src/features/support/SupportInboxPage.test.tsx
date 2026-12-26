import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { intervals } from '@/features/messages/api'
import { message } from '@/features/messages/testData'
import { renderWithProviders } from '@/test/render'
import { SupportInboxPage } from './SupportInboxPage'
import { answerInbox, inbox, row, supportUser } from './testData'

const show = (route = '/support') => renderWithProviders(<SupportInboxPage />, { ...supportUser, route })
const rows = async () => (await within(await screen.findByRole('navigation', { name: 'Conversations' })).findAllByRole('link'))
const pane = async (name: string) => within(await screen.findByRole('region', { name }))

describe('SupportInboxPage', () => {
  const real = { ...intervals }
  beforeEach(() => {
    intervals.open = 40
    intervals.counts = 60_000
  })
  afterEach(() => {
    Object.assign(intervals, real)
  })

  it('lists what people have written, those waiting first, each with their organization', async () => {
    answerInbox()
    show()

    expect(await screen.findByRole('heading', { level: 1, name: 'Support' })).toBeInTheDocument()
    expect(screen.getByText(/Messages people in every organization have written to support\./)).toBeInTheDocument()
    expect(screen.getByText(/the first answer clears "Waiting" for everyone\./)).toBeInTheDocument()
    expect(await screen.findByText('2 waiting for an answer')).toBeInTheDocument()

    const all = await rows()
    expect(all.map((x) => within(x).getByTestId('who').textContent)).toEqual(['Rosa Castillo', 'Pat Nguyen', 'Sol Moreno', 'Tom Alvarez'])
    expect(within(all[0]).getByText('Waiting')).toBeInTheDocument()
    expect(within(all[0]).getByText('Caprock Ridge Energy')).toBeInTheDocument()
    expect(within(all[0]).getByText('Any news on this one?')).toBeInTheDocument()
    expect(within(all[1]).getByText('Waiting')).toBeInTheDocument()
    expect(within(all[1]).getByText('Juniper Partners')).toBeInTheDocument()
    expect(within(all[1]).getByLabelText('1 unread')).toBeInTheDocument()
    expect(within(all[2]).queryByText('Waiting')).not.toBeInTheDocument()
    expect(within(all[2]).getByText('Luis: Yes, 500 rows a file. Split it in two.')).toBeInTheDocument()
    expect(within(all[3]).getByText('Dec 18')).toBeInTheDocument()
    expect(within(all[3]).getByText('Red Mesa Oil')).toBeInTheDocument()

    expect(screen.getByText('Choose a conversation to read and answer it.')).toBeInTheDocument()
  })

  it('says how many wait in words', async () => {
    answerInbox(inbox({ waiting: 1, conversations: [row()] }))
    const first = show()
    expect(await screen.findByText('1 waiting for an answer')).toBeInTheDocument()
    first.unmount()

    answerInbox(inbox({ waiting: 0, conversations: [row({ isWaiting: false, lastFrom: 'Dana' })] }))
    show()
    expect(await screen.findByText('Nobody is waiting for an answer.')).toBeInTheDocument()
  })

  it('says so when nobody has written yet', async () => {
    answerInbox(inbox({ waiting: 0, conversations: [] }))
    show()

    expect(await screen.findByText('Nobody has written to support yet.')).toBeInTheDocument()
    expect(screen.queryByText(/waiting for an answer/)).not.toBeInTheDocument()
  })

  it('opens a conversation headed with who is asking', async () => {
    answerInbox()
    show('/support/t-rosa')

    const open = await pane('Rosa Castillo')
    expect(await open.findByText('Caprock Ridge Energy · Engineer · r.castillo@caprock.example')).toBeInTheDocument()
    expect(await open.findByText('Any news on this one?')).toBeInTheDocument()
    // The person's messages are theirs; an answer is on support's side under the name of who wrote it.
    expect(open.getByText('Any news on this one?').closest('li')).toHaveAttribute('data-mine', 'false')
    const answer = open.getByText('Thanks for telling us. It should count once.').closest('li') as HTMLElement
    expect(answer).toHaveAttribute('data-mine', 'true')
    expect(within(answer).getByText('Dana')).toBeInTheDocument()
    expect((await rows())[0]).toHaveAttribute('aria-current', 'page')
  })

  it('answers, and the conversation stops waiting', async () => {
    const { answered } = answerInbox()
    show('/support/t-rosa')

    const open = await pane('Rosa Castillo')
    await open.findByText('Any news on this one?')
    await userEvent.type(open.getByLabelText('Message'), 'It is in the next update.{Enter}')

    await waitFor(() => expect(answered).toEqual([{ id: 't-rosa', text: 'It is in the next update.' }]))
    expect(await open.findByText('It is in the next update.')).toBeInTheDocument()
    expect(open.getByLabelText('Message')).toHaveValue('')
    expect(await screen.findByText('1 waiting for an answer')).toBeInTheDocument()
    await waitFor(async () => expect(within((await rows())[0]).queryByText('Waiting')).not.toBeInTheDocument())
  })

  it('shows why an answer was refused and keeps it', async () => {
    answerInbox()
    show('/support/t-rosa')

    const open = await pane('Rosa Castillo')
    await open.findByText('Any news on this one?')
    await userEvent.type(open.getByLabelText('Message'), 'this is too long')
    await userEvent.click(open.getByRole('button', { name: 'Send' }))

    expect(await open.findByRole('alert')).toHaveTextContent('A message can be up to 2,000 characters.')
    expect(open.getByLabelText('Message')).toHaveValue('this is too long')
  })

  it('brings in what the person writes while the conversation is open, and reads it', async () => {
    const { now, markedRead } = answerInbox()
    show('/support/t-rosa')

    const open = await pane('Rosa Castillo')
    await open.findByText('Any news on this one?')
    now.threads['t-rosa'] = { ...now.threads['t-rosa'], messages: [...now.threads['t-rosa'].messages, message('Never mind, I found it.', { id: 'i-live' })] }

    expect(await open.findByText('Never mind, I found it.')).toBeInTheDocument()
    await waitFor(() => expect(markedRead).toContain('t-rosa'))
  })

  it('says so when the conversation is not there', async () => {
    answerInbox()
    show('/support/t-nobody')

    expect(await screen.findByRole('alert')).toHaveTextContent('There is no such conversation.')
  })
})

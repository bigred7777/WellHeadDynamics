import { focusManager } from '@tanstack/react-query'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { intervals } from './api'
import { MessagesPage } from './MessagesPage'
import { answerMessages, dan, lee, list, luz, message, mika, mikaThread, sol, summary, tenantUser, world } from './testData'

const show = (route = '/messages', support = false) => renderWithProviders(<MessagesPage support={support} />, { ...tenantUser, route })
const conversations = async () => within(await screen.findByRole('navigation', { name: 'Conversations' }))
const pane = async (name: string) => within(await screen.findByRole('region', { name }))
const box = (inside: ReturnType<typeof within>) => inside.getByLabelText('Message')

describe('how often the page asks', () => {
  it('is every five seconds for an open conversation and every thirty for counts', () => {
    expect(intervals).toEqual({ open: 5000, counts: 30000 })
  })
})

describe('MessagesPage', () => {
  const real = { ...intervals }
  beforeEach(() => {
    // The page asks on a timer; the tests do not wait five seconds for it.
    intervals.open = 40
    intervals.counts = 60_000
  })
  afterEach(() => {
    Object.assign(intervals, real)
    focusManager.setFocused(undefined)
  })

  it('lists support first, then the conversations newest first with their last message and what is unread', async () => {
    answerMessages()
    show()

    expect(await screen.findByRole('heading', { level: 1, name: 'Messages' })).toBeInTheDocument()
    expect(await screen.findByText(/Between you and one other person at Caprock Ridge Energy, or you and Wellhead Dynamics support\./)).toBeInTheDocument()
    expect(screen.getByText(/Only the two of you can read a conversation\./)).toBeInTheDocument()

    const rows = await (await conversations()).findAllByRole('link')
    expect(rows).toHaveLength(4)
    expect(within(rows[0]).getByText('Wellhead Dynamics support')).toBeInTheDocument()
    expect(within(rows[0]).getByText('Support · Luis: It is in the next update, due this week.')).toBeInTheDocument()
    expect(within(rows[0]).getByText('Mon')).toBeInTheDocument()
    expect(within(rows[1]).getByText('Mika Tanaka')).toBeInTheDocument()
    expect(within(rows[1]).getByText('9:42 AM')).toBeInTheDocument()
    expect(within(rows[1]).queryByLabelText(/unread/)).not.toBeInTheDocument()
    expect(within(rows[2]).getByText('Dan Ortiz')).toBeInTheDocument()
    expect(within(rows[2]).getByLabelText('2 unread')).toHaveTextContent('2')
    expect(within(rows[3]).getByText('Lee Aver')).toBeInTheDocument()
    expect(within(rows[3]).getByText('You: Thanks, got it.')).toBeInTheDocument()

    expect(screen.getByText('Choose a conversation, or press New to begin one.')).toBeInTheDocument()
  })

  it('says so when there is nobody yet but support', async () => {
    answerMessages(world({ list: list({ conversations: [], support: { lastText: '', lastIsMine: false, lastFrom: null, lastAtText: '', unread: 0 } }) }))
    show()

    const rows = await (await conversations()).findAllByRole('link')
    expect(rows).toHaveLength(1)
    expect(within(rows[0]).getByText('Write to the people who look after WellStrap.')).toBeInTheDocument()
  })

  it('opens a conversation with its messages under the day they were sent, and reads it', async () => {
    const { now } = answerMessages()
    show('/messages/c-dan')

    const open = await pane('Dan Ortiz')
    expect(open.getByText('Pumper')).toBeInTheDocument()
    expect(await open.findByText('Whenever suits.')).toBeInTheDocument()
    expect(open.getAllByText('Today')).toHaveLength(1)
    // The two that were unread are read by opening, and the list says so when it is next asked.
    await waitFor(() => expect(within(screen.getByRole('navigation', { name: 'Conversations' })).queryByLabelText('2 unread')).not.toBeInTheDocument())
    expect(now.list.conversations.find((x) => x.id === 'c-dan')?.unread).toBe(0)
  })

  it('divides the days and keeps each side on its own', async () => {
    answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    const days = (await open.findAllByRole('separator')).map((x) => x.textContent)
    expect(days).toEqual(['Friday, December 18', 'Today'])
    expect(open.getByText('Good. Did the top gauge move?').closest('li')).toHaveAttribute('data-mine', 'true')
    expect(open.getByText('Up an inch and a quarter.').closest('li')).toHaveAttribute('data-mine', 'false')
    expect(within(open.getByText('Up an inch and a quarter.').closest('li') as HTMLElement).getByText('9:42 AM')).toBeInTheDocument()
  })

  it('sends what is written, clears the box and shows it', async () => {
    const { sent } = answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await open.findByText('Up an inch and a quarter.')
    expect(open.getByRole('button', { name: 'Send' })).toBeDisabled()
    await userEvent.type(box(open), '   ')
    expect(open.getByRole('button', { name: 'Send' })).toBeDisabled()
    await userEvent.clear(box(open))
    await userEvent.type(box(open), 'I entered the gauge again.')
    await userEvent.click(open.getByRole('button', { name: 'Send' }))

    expect(await open.findByText('I entered the gauge again.')).toBeInTheDocument()
    expect(sent).toEqual([{ toUserId: mika.id, text: 'I entered the gauge again.' }])
    expect(box(open)).toHaveValue('')
    expect(open.getByText('I entered the gauge again.').closest('li')).toHaveAttribute('data-mine', 'true')
  })

  it('sends on Enter and breaks the line on Shift and Enter', async () => {
    const { sent } = answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await open.findByText('Up an inch and a quarter.')
    await userEvent.type(box(open), 'Two things:{Shift>}{Enter}{/Shift}rods and tubing{Enter}')

    await waitFor(() => expect(sent).toEqual([{ toUserId: mika.id, text: 'Two things:\nrods and tubing' }]))
    await waitFor(() => expect(box(open)).toHaveValue(''))
    // The line break is kept on the page as it was typed.
    expect((await open.findByText(/Two things:/)).textContent).toBe('Two things:\nrods and tubing')
  })

  it('shows what was typed as text, never as markup', async () => {
    const thread = mikaThread()
    thread.messages.push(message('<b>bold</b> <img src=x onerror=alert(1)>', { id: 'm-html' }))
    answerMessages(world({ threads: { 'c-mika': thread } }))
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    expect(await open.findByText('<b>bold</b> <img src=x onerror=alert(1)>')).toBeInTheDocument()
    expect(document.querySelector('img')).toBeNull()
  })

  it('shows why a message was refused and keeps what was typed', async () => {
    answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await open.findByText('Up an inch and a quarter.')
    await userEvent.type(box(open), 'this is too fast')
    await userEvent.click(open.getByRole('button', { name: 'Send' }))

    expect(await open.findByRole('alert')).toHaveTextContent('You are sending messages very quickly. Wait a moment and try again.')
    expect(box(open)).toHaveValue('this is too fast')
  })

  it('brings in a message that arrives while the conversation is open, and reads it', async () => {
    const { now, markedRead } = answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await open.findByText('Up an inch and a quarter.')
    now.threads['c-mika'] = { ...now.threads['c-mika'], messages: [...now.threads['c-mika'].messages, message('Back at the yard now.', { id: 'm-live', atText: '9:55 AM' })] }

    expect(await open.findByText('Back at the yard now.')).toBeInTheDocument()
    await waitFor(() => expect(markedRead).toContain('c-mika'))
    // It is there once, however many times the page has asked since.
    await new Promise((resolve) => setTimeout(resolve, 150))
    expect(open.getAllByText('Back at the yard now.')).toHaveLength(1)
  })

  it('asks nothing while the tab is hidden, and catches up when it is shown again', async () => {
    const { now, asked } = answerMessages()
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await open.findByText('Up an inch and a quarter.')
    await waitFor(() => expect(asked.news).toBeGreaterThan(0))

    focusManager.setFocused(false)
    await new Promise((resolve) => setTimeout(resolve, 100))
    const whileHidden = asked.news
    now.threads['c-mika'] = { ...now.threads['c-mika'], messages: [...now.threads['c-mika'].messages, message('Are you there?', { id: 'm-hidden' })] }
    await new Promise((resolve) => setTimeout(resolve, 200))
    expect(asked.news).toBe(whileHidden)
    expect(open.queryByText('Are you there?')).not.toBeInTheDocument()

    focusManager.setFocused(true)
    expect(await open.findByText('Are you there?')).toBeInTheDocument()
  })

  it('adds the earlier messages above when asked for them', async () => {
    const thread = { ...mikaThread(), hasEarlier: true }
    answerMessages(world({
      threads: { 'c-mika': thread },
      earlier: { 'm-old': { hasEarlier: false, messages: [message('First of all, welcome.', { id: 'm-first', dayText: 'Monday, December 14' })] } },
    }))
    show('/messages/c-mika')

    const open = await pane('Mika Tanaka')
    await userEvent.click(await open.findByRole('button', { name: 'Earlier messages' }))

    expect(await open.findByText('First of all, welcome.')).toBeInTheDocument()
    const texts = open.getAllByRole('listitem').map((x) => x.querySelector('p')?.textContent)
    expect(texts.slice(0, 2)).toEqual(['First of all, welcome.', 'The rig is off Mesa Verde # 5 as of noon.'])
    expect(open.queryByRole('button', { name: 'Earlier messages' })).not.toBeInTheDocument()
  })

  it('puts a sentence in place of the box for someone who can no longer be written to', async () => {
    answerMessages()
    show('/messages/c-lee')

    const open = await pane('Lee Aver')
    expect(await open.findByText('My last day is Friday.')).toBeInTheDocument()
    expect(open.getByText('Lee Aver can no longer be written to.')).toBeInTheDocument()
    expect(open.queryByLabelText('Message')).not.toBeInTheDocument()
    expect(open.queryByRole('button', { name: 'Send' })).not.toBeInTheDocument()
  })

  it('says so when the conversation is not there', async () => {
    answerMessages()
    show('/messages/c-nobody')

    expect(await screen.findByRole('alert')).toHaveTextContent('There is no such conversation.')
  })

  describe('New', () => {
    it('lists who can be written to and narrows as letters are typed', async () => {
      const { asked } = answerMessages()
      show()

      await userEvent.click(await screen.findByRole('button', { name: 'New' }))
      const dialog = within(await screen.findByRole('dialog', { name: 'New conversation' }))
      expect(dialog.getByText('Anyone at Caprock Ridge Energy who may use Messages.')).toBeInTheDocument()
      expect((await dialog.findAllByRole('button', { name: /Pumper|Foreman|Engineer/ })).map((x) => x.textContent)).toEqual([
        'Dan OrtizPumper', 'Luz OrtegaPumper', 'Mika TanakaForeman', 'Sol MorenoEngineer',
      ])

      await userEvent.type(dialog.getByLabelText('Find someone'), 'ort')
      await waitFor(() => expect(dialog.getAllByRole('button', { name: /Pumper|Foreman|Engineer/ })).toHaveLength(2))
      expect(asked.people).toContain('ort')
      await userEvent.clear(dialog.getByLabelText('Find someone'))
      await userEvent.type(dialog.getByLabelText('Find someone'), 'zzz')
      expect(await dialog.findByText('Nobody by that name can be written to.')).toBeInTheDocument()
    })

    it('opens the conversation there already is with someone', async () => {
      answerMessages()
      const { router } = show()

      await userEvent.click(await screen.findByRole('button', { name: 'New' }))
      const dialog = within(await screen.findByRole('dialog', { name: 'New conversation' }))
      await userEvent.click(await dialog.findByRole('button', { name: /Dan Ortiz/ }))

      await waitFor(() => expect(router.state.location.pathname).toBe('/messages/c-dan'))
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })

    it('begins one with someone new when the first message is sent', async () => {
      const { sent } = answerMessages()
      const { router } = show()

      await userEvent.click(await screen.findByRole('button', { name: 'New' }))
      const dialog = within(await screen.findByRole('dialog', { name: 'New conversation' }))
      await userEvent.click(await dialog.findByRole('button', { name: /Sol Moreno/ }))

      const open = await pane('Sol Moreno')
      expect(open.getByText('Engineer')).toBeInTheDocument()
      expect(open.getByText('Nothing yet. Write the first message.')).toBeInTheDocument()
      expect(router.state.location.pathname).toBe('/messages')
      await userEvent.type(box(open), 'Do you have the Juniper Flat tests?{Enter}')

      await waitFor(() => expect(sent).toEqual([{ toUserId: sol.id, text: 'Do you have the Juniper Flat tests?' }]))
      await waitFor(() => expect(router.state.location.pathname).toBe(`/messages/c-new-${sol.id}`))
    })
  })

  describe('support', () => {
    it('explains who answers and heads each answer with support and a first name', async () => {
      answerMessages()
      show('/messages/support', true)

      const open = await pane('Wellhead Dynamics support')
      expect(open.getByText('The people who look after WellStrap. Whoever is in answers; it may not be the same person each time.')).toBeInTheDocument()
      expect(await open.findByText('Thanks for telling us. It should count once.')).toBeInTheDocument()
      const answer = within(open.getByText('Thanks for telling us. It should count once.').closest('li') as HTMLElement)
      expect(answer.getByText('Support · Dana')).toBeInTheDocument()
      expect(within(open.getByText('It is in the next update, due this week.').closest('li') as HTMLElement).getByText('Support · Luis')).toBeInTheDocument()
      expect(open.getByText('Any news on this one?').closest('li')).toHaveAttribute('data-mine', 'true')
      expect((await open.findAllByRole('separator')).map((x) => x.textContent)).toEqual(['Monday, December 21', 'Today'])
    })

    it('sends to support and brings in an answer when it comes', async () => {
      const { now, sentToSupport, markedRead } = answerMessages()
      show('/messages/support', true)

      const open = await pane('Wellhead Dynamics support')
      await open.findByText('Any news on this one?')
      await userEvent.type(box(open), 'Thank you.{Enter}')

      await waitFor(() => expect(sentToSupport).toEqual(['Thank you.']))
      expect(await open.findByText('Thank you.')).toBeInTheDocument()
      now.support = { ...now.support, messages: [...now.support.messages, message('You are welcome.', { id: 's-live', from: 'Support · Dana' })] }
      expect(await open.findByText('You are welcome.')).toBeInTheDocument()
      await waitFor(() => expect(markedRead).toContain('support'))
    })

    it('has a place to write before anything has been written', async () => {
      answerMessages(world({ support: { hasEarlier: false, messages: [] } }))
      show('/messages/support', true)

      const open = await pane('Wellhead Dynamics support')
      expect(await open.findByText('Nothing yet. Write the first message.')).toBeInTheDocument()
      expect(box(open)).toBeInTheDocument()
    })
  })

  it('keeps the unread count of a conversation that is not the open one', async () => {
    answerMessages(world({ list: list({ conversations: [summary(), summary({ id: 'c-dan', person: dan, unread: 3 }), summary({ id: 'c-luz', person: luz, unread: 1 })] }) }))
    show('/messages/c-mika')

    const nav = await conversations()
    expect(await nav.findByLabelText('3 unread')).toBeInTheDocument()
    expect(nav.getByLabelText('1 unread')).toBeInTheDocument()
    expect(nav.getByRole('link', { name: /Mika Tanaka/ })).toHaveAttribute('aria-current', 'page')
    expect(lee.canBeWritten).toBe(false)
  })
})

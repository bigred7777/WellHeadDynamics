import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { EmailPage } from './EmailPage'
import { faultSentence, type EmailStatus } from './api'

const host = { grantedPolicies: { 'WellStrap.Tenants': true } }

const service: EmailStatus = {
  isSetUp: true, provider: 'SendGrid', hasKey: true, server: null, port: null, security: null, userName: null,
  hasPassword: false, from: 'WellStrap <no-reply@example.com>', sendsPasswordInTheClear: false, yourAddress: 'admin@example.com',
}
const mailServer: EmailStatus = {
  ...service, provider: 'Smtp', hasKey: false, server: 'smtp.example.com', port: 587, security: 'StartTls',
  userName: 'no-reply@example.com', hasPassword: true,
}
const notSetUp: EmailStatus = {
  isSetUp: false, provider: null, hasKey: false, server: null, port: null, security: null, userName: null,
  hasPassword: false, from: null, sendsPasswordInTheClear: false, yourAddress: 'admin@example.com',
}

function statusIs(status: EmailStatus) {
  server.use(http.get('*/api/app/email', () => HttpResponse.json(status)))
}

function testAnswers(result: object, seen?: { count: number }) {
  server.use(
    http.post('*/api/app/email/send-test', () => {
      if (seen) seen.count += 1
      return HttpResponse.json(result)
    }),
  )
}

describe('EmailPage', () => {
  it('shows mail going through the mail service, and that a key is set without showing it', async () => {
    statusIs(service)
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText('Twilio SendGrid, over its web API')).toBeInTheDocument()
    expect(screen.getByText('API key').nextElementSibling).toHaveTextContent('Set (not shown)')
    expect(screen.getByText('Messages come from').nextElementSibling).toHaveTextContent('WellStrap <no-reply@example.com>')
    expect(screen.queryByText('Mail server')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send a test message to admin@example.com' })).toBeEnabled()
    expect(screen.getByText(/come from the site's settings file/)).toBeInTheDocument()
  })

  it('shows mail going through a mail server, and that a password is set without showing it', async () => {
    statusIs(mailServer)
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText('A mail server (SMTP)')).toBeInTheDocument()
    expect(screen.getByText('Mail server').nextElementSibling).toHaveTextContent('smtp.example.com, port 587, secured (STARTTLS)')
    expect(screen.getByText('Signs in as').nextElementSibling).toHaveTextContent('no-reply@example.com')
    expect(screen.getByText('Password').nextElementSibling).toHaveTextContent('Set (not shown)')
    expect(screen.queryByText('API key')).not.toBeInTheDocument()
  })

  it('says when mail only goes to the log, as on a developer\'s machine', async () => {
    statusIs({ ...notSetUp, isSetUp: true, provider: 'Log' })
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText("The site's log: nothing is sent (development only)")).toBeInTheDocument()
    expect(screen.queryByText('Messages come from')).not.toBeInTheDocument()
    expect(screen.queryByText('API key')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Send a test message/ })).toBeEnabled()
  })

  it('says how a mail server is secured, and when it signs in with nothing', async () => {
    statusIs({ ...mailServer, security: 'SslOnConnect', port: 465, userName: null, hasPassword: false })
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText('smtp.example.com, port 465, secured (SSL)')).toBeInTheDocument()
    expect(screen.getByText('Signs in as').nextElementSibling).toHaveTextContent('Nobody: the server asks for no sign-in')
    expect(screen.getByText('Password').nextElementSibling).toHaveTextContent('None')
  })

  it('warns when the password would travel unprotected', async () => {
    statusIs({ ...mailServer, security: 'None', sendsPasswordInTheClear: true })
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText('smtp.example.com, port 587, not secured')).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('The password is sent to the mail server unprotected.')
  })

  it('says the message was taken after a test that worked', async () => {
    statusIs(service)
    const seen = { count: 0 }
    testAnswers({ sent: true, to: 'admin@example.com', kind: null, said: null }, seen)
    renderWithProviders(<EmailPage />, host)

    await userEvent.click(await screen.findByRole('button', { name: /Send a test message/ }))

    expect(await screen.findByRole('status')).toHaveTextContent('Sent. The message for admin@example.com was taken. Look for it in a minute or two.')
    expect(seen.count).toBe(1)
  })

  it.each([
    ['KeyOrSignInRefused', '401 The provided authorization grant is invalid, expired, or revoked', 'Check the API key in the settings file.'],
    ['FromRefused', '403 The from address does not match a verified Sender Identity.', 'It will not send mail from this from address.'],
    ['RecipientRefused', '400 Does not contain a valid address.', 'It will not send to your address.'],
    ['CouldNotReach', 'No such host is known.', 'The site could not reach it at all.'],
    ['TookTooLong', 'The mail service did not answer within 20 seconds.', 'It was reached and did not finish in time.'],
    ['Other', '500 Something unexpected', 'This is not one of the usual faults.'],
  ])('after a test that failed (%s) says what was answered and what that usually means', async (kind, said, means) => {
    statusIs(service)
    testAnswers({ sent: false, to: 'admin@example.com', kind, said })
    renderWithProviders(<EmailPage />, host)

    await userEvent.click(await screen.findByRole('button', { name: /Send a test message/ }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Not sent.')
    expect(alert).toHaveTextContent(said)
    expect(alert).toHaveTextContent(means)
  })

  it('names the user name and password, not a key, when a mail server refuses the sign-in', () => {
    expect(faultSentence('KeyOrSignInRefused', 'Smtp')).toBe('Check the user name and password in the settings file.')
    expect(faultSentence('KeyOrSignInRefused', 'SendGrid')).toBe('Check the API key in the settings file.')
    expect(faultSentence('SomethingNew', 'Smtp')).toMatch(/not one of the usual faults/)
  })

  it('says so, with no button, when no way of sending mail is set up', async () => {
    statusIs(notSetUp)
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText(/No way of sending mail is set up, so the site sends none/)).toBeInTheDocument()
    expect(screen.getByText(/add the Email settings to the site's settings file/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Send a test message/ })).not.toBeInTheDocument()
  })

  it('turns the button off when the administrator has no address of their own', async () => {
    statusIs({ ...service, yourAddress: null })
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByText(/Your own account has no email address/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send a test message' })).toBeDisabled()
  })

  it('shows the error when the state of mail cannot be read', async () => {
    server.use(http.get('*/api/app/email', () => HttpResponse.json({ error: { message: 'Mail is looked after on the host side.' } }, { status: 403 })))
    renderWithProviders(<EmailPage />, host)

    expect(await screen.findByRole('alert')).toHaveTextContent('Mail is looked after on the host side.')
  })

  it('cannot be pressed twice while a test is on its way', async () => {
    statusIs(service)
    let release: () => void = () => {}
    server.use(
      http.post('*/api/app/email/send-test', async () => {
        await new Promise<void>((resolve) => (release = resolve))
        return HttpResponse.json({ sent: true, to: 'admin@example.com' })
      }),
    )
    renderWithProviders(<EmailPage />, host)

    const button = await screen.findByRole('button', { name: /Send a test message/ })
    await userEvent.click(button)
    await waitFor(() => expect(button).toBeDisabled())
    release()
    await waitFor(() => expect(button).toBeEnabled())
  })
})

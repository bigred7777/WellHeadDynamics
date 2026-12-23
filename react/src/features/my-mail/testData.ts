import { http, HttpResponse } from 'msw'
import { server } from '@/test/server'
import { answerReports } from '@/features/reports/testData'
import { frequencies, mailKinds, outcomes, weekdays, type MailSend, type MyMail, type ScheduledMail } from './api'

export const tenantUser = {
  tenant: { name: 'Caprock Ridge Energy', isAvailable: true },
  grantedPolicies: { 'WellStrap.Reports': true, 'WellStrap.Wells': true, 'WellStrap.Gauging': true, 'WellStrap.Production': true },
}

export const todayMail = (overrides: Partial<ScheduledMail> = {}): ScheduledMail => ({
  id: 'mail-today', kind: mailKinds.today, reportKey: null, what: 'Today', choicesText: null,
  whenText: 'Weekdays at 6:00 AM', coversText: null, nextText: 'Thu, Dec 24 at 6:00 AM',
  frequency: frequencies.daily, hour: 6, days: weekdays, skipEmpty: false,
  ...overrides,
})

export const reportMail = (overrides: Partial<ScheduledMail> = {}): ScheduledMail => ({
  id: 'mail-report', kind: mailKinds.report, reportKey: 'daily-production', what: 'Daily production', choicesText: 'Route: North Loop',
  whenText: 'Weekly, Monday at 6:00 AM', coversText: 'Covers the seven days before the day it is sent.', nextText: 'Mon, Dec 28 at 6:00 AM',
  frequency: frequencies.weekly, hour: 6, days: 1, skipEmpty: false,
  ...overrides,
})

export const sentLine = (overrides: Partial<MailSend> = {}): MailSend => ({
  id: 'send-1', atText: 'Wed, Dec 23 · 6:02 AM', what: 'Today', outcome: outcomes.sent, outcomeText: 'Sent', note: '25 things across 212 wells',
  ...overrides,
})

export const myMail = (overrides: Partial<MyMail> = {}): MyMail => ({
  mailIsSetUp: true, switchIsOn: true, address: 'r.castillo@caprock.example', organization: 'Caprock Ridge Energy', zoneText: 'Central (Chicago)', max: 20,
  scheduled: [todayMail(), reportMail()],
  sent: [
    sentLine(),
    sentLine({ id: 'send-2', atText: 'Tue, Dec 22 · 9:14 AM', outcome: outcomes.sentLate, outcomeText: 'Sent late', note: 'Sent late; it was due at 6:00 AM. 18 things across 212 wells' }),
    sentLine({ id: 'send-3', atText: 'Mon, Dec 21 · 6:01 AM', what: 'Daily production', outcome: outcomes.notSent, outcomeText: 'Not sent', note: 'The mail service could not be reached. It will be tried once more.' }),
  ],
  ...overrides,
})

export function refused(code: string, message: string) {
  return HttpResponse.json({ error: { code, message } }, { status: 403 })
}

/** Answers My mail and the reports list, and keeps what is asked of it. */
export function answerMyMail(start: MyMail = myMail(), sendNow: () => Response | MailSend = () => sentLine({ id: 'send-now', atText: 'Wed, Dec 23 · 9:30 AM' })) {
  let now = start
  const added: Record<string, unknown>[] = []
  const changed: { id: string; body: Record<string, unknown> }[] = []
  const stopped: string[] = []
  const sentNow: string[] = []
  answerReports()
  server.use(
    http.get('*/api/app/my-mail', () => HttpResponse.json(now)),
    http.post('*/api/app/my-mail', async ({ request }) => {
      const body = (await request.json()) as Record<string, unknown>
      added.push(body)
      if (body.hour === 23) {
        return refused('WellStrap:ScheduledMail:Duplicate', 'You already have this scheduled at that time.')
      }

      const made = body.kind === mailKinds.today ? todayMail({ id: 'mail-new' }) : reportMail({ id: 'mail-new' })
      now = { ...now, scheduled: [...now.scheduled, made] }
      return HttpResponse.json(made)
    }),
    http.put('*/api/app/my-mail/:id', async ({ request, params }) => {
      const body = (await request.json()) as Record<string, unknown>
      changed.push({ id: String(params.id), body })
      return HttpResponse.json(now.scheduled.find((x) => x.id === params.id))
    }),
    http.delete('*/api/app/my-mail/:id', ({ params }) => {
      stopped.push(String(params.id))
      now = { ...now, scheduled: now.scheduled.filter((x) => x.id !== params.id) }
      return new HttpResponse(null, { status: 204 })
    }),
    http.post('*/api/app/my-mail/:id/send-now', ({ params }) => {
      sentNow.push(String(params.id))
      const answer = sendNow()
      if (answer instanceof Response) {
        return answer
      }

      now = { ...now, sent: [answer, ...now.sent] }
      return HttpResponse.json(answer)
    }),
  )
  return { added, changed, stopped, sentNow }
}

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/lib/api/client'
import { reportDates, type ReportDatesValue } from '@/features/reports/api'

/*
 * What a person has asked to be mailed, and, under Setup, what everyone has:
 *   GET    /api/app/my-mail
 *   POST   /api/app/my-mail
 *   PUT    /api/app/my-mail/{id}
 *   DELETE /api/app/my-mail/{id}
 *   POST   /api/app/my-mail/{id}/send-now
 *   GET    /api/app/scheduled-mail-admin
 *   POST   /api/app/scheduled-mail-admin/set
 *   POST   /api/app/scheduled-mail-admin/{id}/stop
 */
const base = '/api/app/my-mail'
const adminBase = '/api/app/scheduled-mail-admin'

export const mailKinds = { today: 0, report: 1 } as const
export type MailKind = (typeof mailKinds)[keyof typeof mailKinds]

export const frequencies = { daily: 0, weekly: 1, monthly: 2 } as const
export type Frequency = (typeof frequencies)[keyof typeof frequencies]

export const outcomes = { sent: 0, sentLate: 1, notSent: 2, missed: 3, skipped: 4 } as const
export type Outcome = (typeof outcomes)[keyof typeof outcomes]

/** The days of the week as the server keeps them: one bit each, Monday first. */
export const mailDays = [
  { bit: 1, short: 'Mon', long: 'Monday' },
  { bit: 2, short: 'Tue', long: 'Tuesday' },
  { bit: 4, short: 'Wed', long: 'Wednesday' },
  { bit: 8, short: 'Thu', long: 'Thursday' },
  { bit: 16, short: 'Fri', long: 'Friday' },
  { bit: 32, short: 'Sat', long: 'Saturday' },
  { bit: 64, short: 'Sun', long: 'Sunday' },
] as const
export const weekdays = 31

export interface ScheduledMail {
  id: string
  kind: MailKind
  reportKey: string | null
  /** "Today", or the report's title. */
  what: string
  /** What a report is narrowed to; null when it is not. */
  choicesText: string | null
  /** "Weekdays at 6:00 AM" */
  whenText: string
  /** For a report: "Covers the seven days before the day it is sent." */
  coversText: string | null
  /** "Thu, Dec 24 at 6:00 AM", by the organization's clock. */
  nextText: string | null
  frequency: Frequency
  hour: number
  days: number
  skipEmpty: boolean
}

export interface MailSend {
  id: string
  /** "Wed, Dec 23 · 6:02 AM" */
  atText: string
  what: string
  outcome: Outcome
  outcomeText: string
  note: string | null
}

export interface MyMail {
  /** False when the site has no way of sending mail. */
  mailIsSetUp: boolean
  /** False when the organization has scheduled mail turned off. */
  switchIsOn: boolean
  address: string
  organization: string
  zoneText: string
  /** The most one person may have. */
  max: number
  scheduled: ScheduledMail[]
  sent: MailSend[]
}

export interface ChangeScheduledMail {
  frequency: Frequency
  hour: number
  days: number
  skipEmpty: boolean
}

/** A report keeps its choices and not its dates. */
export interface SaveScheduledMail extends ChangeScheduledMail {
  kind: MailKind
  reportKey?: string
  operatorId?: string
  leaseId?: string
  batteryId?: string
  routeId?: string
  foremanId?: string
  superintendentId?: string
  wellId?: string
  recordId?: string
  option?: string
}

export interface EveryonesMail {
  id: string
  userName: string
  userIsActive: boolean
  what: string
  whenText: string
  /** "Dec 23 · Sent"; null when nothing has become of it yet. */
  lastText: string | null
}

export interface ScheduledMailAdmin {
  isOn: boolean
  mailIsSetUp: boolean
  everyone: EveryonesMail[]
}

/** What a mailed report covers, in the server's own words (ReportPeriod.InWords), for a choice not yet saved. */
export function coversText(dates: ReportDatesValue, frequency: Frequency): string {
  if (dates === reportDates.range && frequency === frequencies.weekly) {
    return 'Covers the seven days before the day it is sent.'
  }

  if ((dates === reportDates.range || dates === reportDates.monthRange) && frequency === frequencies.monthly) {
    return 'Covers last month.'
  }

  switch (dates) {
    case reportDates.monthRange:
      return 'Covers the month the day before falls in.'
    case reportDates.range:
    case reportDates.day:
      return 'Covers the day before it is sent.'
    case reportDates.asOf:
      return 'As things stand on the day it is sent.'
    default:
      return 'As things stand when it is sent.'
  }
}

/** 6 as "6:00 AM". */
export function hourText(hour: number): string {
  return `${hour % 12 === 0 ? 12 : hour % 12}:00 ${hour < 12 ? 'AM' : 'PM'}`
}

export const myMailKey = ['my-mail'] as const
export const scheduledMailAdminKey = ['scheduled-mail-admin'] as const

export function useMyMail(enabled = true) {
  return useQuery({ queryKey: myMailKey, queryFn: () => apiFetch<MyMail>(base), enabled })
}

function useChange<T, R>(change: (input: T) => Promise<R>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: change,
    // Whatever was done, the list, the record and what Setup shows may have moved.
    onSettled: () => Promise.all([queryClient.invalidateQueries({ queryKey: myMailKey }), queryClient.invalidateQueries({ queryKey: scheduledMailAdminKey })]),
  })
}

export const useAddMail = () => useChange((input: SaveScheduledMail) => apiFetch<ScheduledMail>(base, { method: 'POST', body: input }))

export const useChangeMail = () =>
  useChange(({ id, ...input }: ChangeScheduledMail & { id: string }) => apiFetch<ScheduledMail>(`${base}/${id}`, { method: 'PUT', body: input }))

export const useStopMail = () => useChange((id: string) => apiFetch<void>(`${base}/${id}`, { method: 'DELETE' }))

export const useSendNow = () => useChange((id: string) => apiFetch<MailSend>(`${base}/${id}/send-now`, { method: 'POST' }))

export function useScheduledMailAdmin() {
  return useQuery({ queryKey: scheduledMailAdminKey, queryFn: () => apiFetch<ScheduledMailAdmin>(adminBase) })
}

export const useSetScheduledMail = () => useChange((on: boolean) => apiFetch<ScheduledMailAdmin>(`${adminBase}/set`, { method: 'POST', body: { on } }))

export const useStopAnyMail = () => useChange((id: string) => apiFetch<void>(`${adminBase}/${id}/stop`, { method: 'POST' }))

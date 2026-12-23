import { Link } from '@tanstack/react-router'
import type { ReactNode } from 'react'
import type { Today, TodayCard, TodayLine } from './api'

const link = 'text-brand-700 underline'

/** 2026-12-22 as "Dec 22". */
function shortDay(date: string | null) {
  return date ? new Date(`${date}T00:00:00Z`).toLocaleDateString('en-US', { month: 'short', day: 'numeric', timeZone: 'UTC' }) : ''
}

function longDay(date: string) {
  return new Date(`${date}T00:00:00Z`).toLocaleDateString('en-US', { weekday: 'long', month: 'long', day: 'numeric', year: 'numeric', timeZone: 'UTC' })
}

const plural = (n: number, one: string) => (n === 1 ? `1 ${one}` : `${n} ${one}s`)

/** What each card is called, what it says it counts, and where its full list is. */
function describe(card: TodayCard, today: Today): { title: string; what: string; more: ReactNode } {
  const { limits } = today
  const report = (key: string, label: string, search: Record<string, string | number>) =>
    today.mayRunReports ? (
      <Link to="/reports/$key" params={{ key }} search={{ ...search, run: 1 }} className={link}>
        {label}
      </Link>
    ) : null

  switch (card.key) {
    case 'down-now':
      return {
        title: 'Down now',
        what: 'Wells that are down, longest first.',
        more: (
          <Link to="/events" className={link}>
            See all events
          </Link>
        ),
      }
    case 'no-gauge':
      return {
        title: 'No gauge yesterday',
        what: `Tanks and meters in use with no entry for ${shortDay(card.to)}.`,
        more: report('missing-gauges', 'Missing gauges report', { from: card.from ?? '', to: card.to ?? '' }),
      }
    case 'tests-overdue':
      return {
        title: 'Well tests overdue',
        what: `Producing wells not tested in ${limits.daysBetweenTests} days, or never.`,
        more: (
          <Link to="/gauging/tests" className={link}>
            Well tests
          </Link>
        ),
      }
    case 'under-target':
      return {
        title: 'Under target',
        what: `Oil over the last seven days more than ${limits.percentUnderTarget}% below target.`,
        more: report('production-against-target', 'Production against target report', { from: card.from ?? '', to: card.to ?? '', option: 'gross' }),
      }
    case 'units-due':
      return {
        title: 'Pumping units due',
        what: 'Units due an inspection, most overdue first.',
        more: report('pumping-units-due', 'Pumping units due report', { to: card.to ?? '' }),
      }
    case 'failed-again':
      return {
        title: 'Failed again',
        what: 'Wells that failed in the last 30 days within 90 days of the time before.',
        more: report('failure-frequency', 'Failure frequency report', { from: card.from ?? '', to: card.to ?? '' }),
      }
    default:
      return { title: card.key, what: '', more: null }
  }
}

function Named({ line, card }: { line: TodayLine; card: TodayCard }) {
  if (line.wellId) {
    return (
      <Link to="/wells/$wellId" params={{ wellId: line.wellId }} className={link}>
        {line.name}
      </Link>
    )
  }

  if (line.batteryId && card.to) {
    return (
      <Link to="/gauging/$batteryId/$date" params={{ batteryId: line.batteryId, date: card.to }} className={link}>
        {line.name}
      </Link>
    )
  }

  return <>{line.name}</>
}

function Card({ card, today }: { card: TodayCard; today: Today }) {
  const { title, what, more } = describe(card, today)
  const rest = card.count - card.lines.length

  return (
    <section aria-label={title} className="rounded-xl border border-slate-200 bg-white p-5">
      <h2 className="flex items-baseline gap-2.5 text-base font-semibold">
        <span className={`text-2xl font-bold leading-none ${card.count === 0 ? 'text-slate-400' : ''}`}>{card.count}</span>
        {title}
      </h2>
      <p className="mt-1 text-sm text-slate-500">{what}</p>
      {card.count === 0 ? (
        <p className="mt-2 text-sm text-emerald-800">Nothing to show.</p>
      ) : (
        <>
          <ul className="mt-2 divide-y divide-slate-100 text-sm">
            {card.lines.map((line, index) => (
              <li key={index} className="flex items-baseline justify-between gap-3 py-1.5">
                <span>
                  <Named line={line} card={card} />
                  {line.what ? ` · ${line.what}` : ''}
                </span>
                <span className="whitespace-nowrap text-right">
                  {line.marked && (
                    <span className="mr-2 inline-block rounded-full bg-red-100 px-2 text-xs font-semibold text-red-800">over {today.limits.daysDown} days</span>
                  )}
                  {line.detail}
                </span>
              </li>
            ))}
          </ul>
          <div className="mt-2 flex justify-between text-sm text-slate-500">
            <span>{rest > 0 ? `and ${rest} more` : ''}</span>
            {more}
          </div>
        </>
      )}
    </section>
  )
}

/** What needs a look this morning, among the wells the person may see. */
export function TodayPage({ today }: { today: Today }) {
  return (
    <div>
      <h1 className="text-2xl font-semibold">Today</h1>
      <p className="mt-1 text-sm text-slate-500">
        {longDay(today.date)} · worked out at {today.workedOutAtText} · {plural(today.things, 'thing')} across {plural(today.wells, 'well')}
      </p>
      <div className="mt-5 grid gap-4 lg:grid-cols-2">
        {today.cards.map((card) => (
          <Card key={card.key} card={card} today={today} />
        ))}
      </div>
    </div>
  )
}

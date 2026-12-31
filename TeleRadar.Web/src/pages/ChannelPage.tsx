import { useCallback, useEffect, useRef } from 'react'
import { Link, useSearchParams } from 'react-router'
import { api, type Programme } from '../api'
import { Loading, Logo, StarButton } from '../components/Shared'
import { useData, useNow } from '../hooks'
import { addDays, dayLabel, formatTime, minutesLeft, polishDay, progress } from '../time'

export function ChannelPage() {
  const [params, setParams] = useSearchParams()
  const now = useNow()
  const today = polishDay(now)
  const id = params.get('id') ?? ''
  const day = params.get('dzien') ?? today

  const load = useCallback((signal: AbortSignal) => api.schedule(id, day, signal), [id, day])
  const { data, error, retry } = useData(load)
  const { data: status } = useData(api.status)

  const lastDay = status?.coversUntil ? polishDay(Date.parse(status.coversUntil)) : today
  const days = [today]
  while (days[days.length - 1] < lastDay && days.length < 10) days.push(addDays(days[days.length - 1], 1))

  // Open today's programme at what is on now.
  const currentRow = useRef<HTMLLIElement>(null)
  useEffect(() => {
    if (data) currentRow.current?.scrollIntoView({ block: 'start' })
  }, [data])

  return (
    <>
      <Link to="/teraz" className="back">
        ← Teraz w TV
      </Link>
      {data && (
        <div className="heading channel-heading">
          <Logo channel={data.channel} />
          <h1>{data.channel.name}</h1>
          <StarButton channel={data.channel} />
        </div>
      )}
      <div className="tabs days" role="group" aria-label="Dzień">
        {days.map((d) => (
          <button
            key={d}
            type="button"
            aria-pressed={d === day}
            onClick={() => setParams(d === today ? { id } : { id, dzien: d }, { replace: true })}
          >
            {dayLabel(d, today)}
          </button>
        ))}
      </div>
      {!data && <Loading error={error} retry={retry} />}
      {data?.programmes.length === 0 && <p className="empty">Nie ma programu na ten dzień.</p>}
      <ol className="schedule">
        {data?.programmes.map((p) => {
          const isCurrent = Date.parse(p.start) <= now && now < Date.parse(p.stop)
          const isPast = Date.parse(p.stop) <= now
          return (
            <li key={p.start} ref={isCurrent ? currentRow : undefined} className={isCurrent ? 'current' : isPast ? 'past' : undefined}>
              <time dateTime={p.start}>{formatTime(p.start)}</time>
              <ProgrammeDetails programme={p} now={isCurrent ? now : null} />
            </li>
          )
        })}
      </ol>
    </>
  )
}

function ProgrammeDetails({ programme: p, now }: { programme: Programme; now: number | null }) {
  const facts = [p.category, p.episode, p.year, p.minAge ? `od ${p.minAge} lat` : null].filter(Boolean).join(' · ')
  const heading = (
    <>
      <strong>{p.title}</strong>
      {facts && <span className="meta">{facts}</span>}
      {now !== null && (
        <>
          <span className="bar" aria-hidden="true">
            <span style={{ width: `${progress(p, now) * 100}%` }} />
          </span>
          <span className="meta">Teraz, {minutesLeft(p, now)}</span>
        </>
      )}
    </>
  )
  if (!p.description && !p.imageUrl) return <div className="programme">{heading}</div>
  return (
    <details className="programme" open={now !== null}>
      <summary>{heading}</summary>
      <div className="more">
        {p.imageUrl && <img src={p.imageUrl} alt="" loading="lazy" onError={(e) => e.currentTarget.remove()} />}
        {p.description && <p>{p.description}</p>}
      </div>
    </details>
  )
}

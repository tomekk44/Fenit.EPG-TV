import { memo, useDeferredValue, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { api, type ChannelNow } from '../api'
import { Loading, Logo, StarButton } from '../components/Shared'
import { useData, useNow } from '../hooks'
import { formatTime, minutesLeft, progress } from '../time'
import { useUser } from '../user'

const searchable = (text: string) =>
  text.toLocaleLowerCase('pl').normalize('NFD').replace(/\p{M}/gu, '').replace(/ł/g, 'l')

export function NowPage() {
  const { login, channelIds, setChannelIds } = useUser()
  const { data, error, retry } = useData(api.now, 60_000)
  const now = useNow()
  const [picked, setPicked] = useState<'mine' | 'all' | null>(null)
  const [ordering, setOrdering] = useState(false)
  const [search, setSearch] = useState('')
  const query = searchable(useDeferredValue(search).trim())

  // Choose the first list once. Otherwise, adding the first channel would switch the list under the cursor.
  if (login && picked === null) setPicked(channelIds.length > 0 ? 'mine' : 'all')
  const view = login && picked ? picked : 'all'

  const channels = useMemo(() => {
    if (!data) return []
    const byId = new Map(data.channels.map((c) => [c.channel.id, c]))
    const shown = view === 'mine' ? channelIds.flatMap((id) => byId.get(id) ?? []) : data.channels
    return query
      ? shown.filter((c) => searchable(`${c.channel.name} ${c.current?.title ?? ''} ${c.current?.category ?? ''}`).includes(query))
      : shown
  }, [data, view, channelIds, query])

  // Hold the page until it is known which list to open with.
  if (!data || login === undefined) return <Loading error={data ? undefined : error} retry={retry} />

  const isOrdering = ordering && view === 'mine' && !query
  const move = (id: string, step: number) => {
    const ids = [...channelIds]
    const from = ids.indexOf(id)
    ids.splice(from, 1)
    ids.splice(from + step, 0, id)
    setChannelIds(ids)
  }

  return (
    <>
      <div className="heading">
        <h1>Teraz w TV</h1>
        <time dateTime={new Date(now).toISOString()}>{formatTime(new Date(now).toISOString())}</time>
      </div>
      <div className="tools">
        {login && (
          <div className="tabs" role="group" aria-label="Lista kanałów">
            <button type="button" aria-pressed={view === 'mine'} onClick={() => setPicked('mine')}>
              Moje kanały
            </button>
            <button type="button" aria-pressed={view === 'all'} onClick={() => setPicked('all')}>
              Wszystkie
            </button>
          </div>
        )}
        <input
          type="search"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="Szukaj kanału lub programu"
          aria-label="Szukaj kanału lub programu"
        />
        {view === 'mine' && channelIds.length > 1 && !query && (
          <button type="button" className="quiet" aria-pressed={ordering} onClick={() => setOrdering(!ordering)}>
            {ordering ? 'Gotowe' : 'Zmień kolejność'}
          </button>
        )}
      </div>

      {channels.length === 0 && (
        <p className="empty">
          {query
            ? `Nic teraz nie pasuje do „${search.trim()}”.`
            : 'Nie masz jeszcze swoich kanałów. Przejdź do „Wszystkie” i oznacz je gwiazdką.'}
        </p>
      )}
      <ul className="channels">
        {channels.map((c, i) => (
          <li key={c.channel.id}>
            <ChannelRow item={c} now={now} />
            {isOrdering ? (
              <span className="order">
                <button type="button" aria-label={`${c.channel.name}: wyżej`} disabled={i === 0} onClick={() => move(c.channel.id, -1)}>
                  ↑
                </button>
                <button
                  type="button"
                  aria-label={`${c.channel.name}: niżej`}
                  disabled={i === channels.length - 1}
                  onClick={() => move(c.channel.id, 1)}
                >
                  ↓
                </button>
              </span>
            ) : (
              <StarButton channel={c.channel} />
            )}
          </li>
        ))}
      </ul>
    </>
  )
}

const ChannelRow = memo(function ChannelRow({ item, now }: { item: ChannelNow; now: number }) {
  const { channel, next } = item
  // Between refreshes, a programme that has just ended gives way to the next one.
  const ended = item.current && Date.parse(item.current.stop) <= now
  const started = next && Date.parse(next.start) <= now
  const current = started ? next : ended ? null : item.current
  const upcoming = started ? null : next

  return (
    <Link className="channel" to={`/kanal?${new URLSearchParams({ id: channel.id })}`}>
      <Logo channel={channel} />
      <span className="on-air">
        <span className="channel-name">{channel.name}</span>
        {current ? (
          <>
            <strong>{current.title}</strong>
            <span className="bar" aria-hidden="true">
              <span style={{ width: `${progress(current, now) * 100}%` }} />
            </span>
            <span className="meta">
              {formatTime(current.start)}–{formatTime(current.stop)} · {minutesLeft(current, now)}
              {current.category && ` · ${current.category}`}
            </span>
          </>
        ) : (
          <span className="meta">Przerwa w programie</span>
        )}
      </span>
      {upcoming && (
        <span className="upcoming">
          <span className="meta">{formatTime(upcoming.start)}</span> {upcoming.title}
        </span>
      )}
    </Link>
  )
})

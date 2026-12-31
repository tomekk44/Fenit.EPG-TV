import { useState } from 'react'
import { useNavigate } from 'react-router'
import { describeError, type Channel } from '../api'
import { useUser } from '../user'

export function Logo({ channel }: { channel: Channel }) {
  const [failed, setFailed] = useState(false)
  return (
    <span className="logo">
      {channel.logoUrl && !failed ? (
        <img src={channel.logoUrl} alt="" loading="lazy" onError={() => setFailed(true)} />
      ) : (
        <span aria-hidden="true">{channel.name.slice(0, 3)}</span>
      )}
    </span>
  )
}

export function StarButton({ channel }: { channel: Channel }) {
  const { login, channelIds, toggleChannel } = useUser()
  const navigate = useNavigate()
  const picked = channelIds.includes(channel.id)
  return (
    <button
      type="button"
      className="star"
      aria-pressed={picked}
      aria-label={`${channel.name}: moje kanały`}
      title={picked ? 'Usuń z moich kanałów' : 'Dodaj do moich kanałów'}
      disabled={login === undefined}
      onClick={() => (login ? toggleChannel(channel.id) : void navigate('/logowanie'))}
    >
      <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true">
        <path d="m12 3.6 2.6 5.3 5.8.8-4.2 4.1 1 5.8-5.2-2.7-5.2 2.7 1-5.8-4.2-4.1 5.8-.8z" />
      </svg>
    </button>
  )
}

export function Loading({ error, retry }: { error: unknown; retry: () => void }) {
  if (!error) return <p className="empty">Wczytuję program…</p>
  return (
    <div className="empty" role="alert">
      <p>{describeError(error)}</p>
      <button type="button" className="button" onClick={retry}>
        Spróbuj ponownie
      </button>
    </div>
  )
}

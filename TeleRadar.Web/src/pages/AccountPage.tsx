import { useState, type FormEvent } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { describeError } from '../api'
import { GoogleButton } from '../components/GoogleButton'
import { useUser } from '../user'

/** The API adds these codes to the address when signing in with Google fails. */
const googleErrors: Record<string, string> = {
  google: 'Nie udało się zalogować przez Google. Spróbuj ponownie.',
  'google-brak': 'Logowanie przez Google nie jest jeszcze włączone. Zaloguj się hasłem.',
}

export function AccountPage({ mode }: { mode: 'login' | 'register' }) {
  const user = useUser()
  const [params] = useSearchParams()
  const [error, setError] = useState<string | null>(googleErrors[params.get('blad') ?? ''] ?? null)
  const [busy, setBusy] = useState(false)
  const isNew = mode === 'register'

  if (user.login) return <Navigate to="/" replace />

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const login = String(form.get('login')).trim()
    const password = String(form.get('password'))
    setBusy(true)
    setError(null)
    try {
      await (isNew ? user.register(login, password) : user.logIn(login, password))
    } catch (e) {
      setError(describeError(e))
      setBusy(false)
    }
  }

  return (
    <form className="account" onSubmit={(e) => void submit(e)}>
      <h1>{isNew ? 'Załóż konto' : 'Zaloguj się'}</h1>
      <p className="meta">Na koncie zapiszesz swoje kanały i ich kolejność.</p>
      <GoogleButton />
      <p className="or">albo</p>
      <label>
        Login
        <input name="login" required maxLength={256} autoComplete="username" autoCapitalize="none" autoFocus />
      </label>
      <label>
        Hasło
        <input
          name="password"
          type="password"
          required
          minLength={isNew ? 8 : undefined}
          autoComplete={isNew ? 'new-password' : 'current-password'}
        />
        {isNew && <span className="meta">Co najmniej 8 znaków</span>}
      </label>
      {error && (
        <p className="notice" role="alert">
          {error}
        </p>
      )}
      <button type="submit" className="button" disabled={busy}>
        {isNew ? 'Załóż konto' : 'Zaloguj'}
      </button>
      <p className="meta">
        {isNew ? 'Masz już konto? ' : 'Nie masz konta? '}
        <Link to={isNew ? '/logowanie' : '/rejestracja'}>{isNew ? 'Zaloguj się' : 'Załóż konto'}</Link>
      </p>
    </form>
  )
}

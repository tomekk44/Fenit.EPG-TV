import { Link, NavLink, Route, Routes } from 'react-router'
import { AccountPage } from './pages/AccountPage'
import { ChannelPage } from './pages/ChannelPage'
import { NowPage } from './pages/NowPage'
import { useUser } from './user'

export function App() {
  const { login, logOut, saveError } = useUser()

  return (
    <>
      <header className="top">
        <Link to="/" className="brand">
          <img src="/favicon.svg" alt="" width="28" height="28" />
          Co leci w TV
        </Link>
        <nav aria-label="Konto">
          {login && (
            <>
              <span className="login-name">{login}</span>
              <button type="button" className="quiet" onClick={() => void logOut()}>
                Wyloguj
              </button>
            </>
          )}
          {login === null && (
            <>
              <NavLink to="/logowanie">Zaloguj</NavLink>
              <NavLink to="/rejestracja" className="button">
                Załóż konto
              </NavLink>
            </>
          )}
        </nav>
      </header>
      <main>
        {saveError && (
          <p className="notice" role="alert">
            {saveError}
          </p>
        )}
        <Routes>
          <Route path="/" element={<NowPage />} />
          <Route path="/kanal" element={<ChannelPage />} />
          <Route path="/logowanie" element={<AccountPage key="login" mode="login" />} />
          <Route path="/rejestracja" element={<AccountPage key="register" mode="register" />} />
          <Route
            path="*"
            element={
              <p className="notice">
                Nie ma takiej strony. <Link to="/">Zobacz, co leci teraz</Link>
              </p>
            }
          />
        </Routes>
      </main>
      <footer>Program TV: epg.ovh</footer>
    </>
  )
}

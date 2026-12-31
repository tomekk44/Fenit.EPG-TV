import { Link, NavLink, Route, Routes } from 'react-router'
import { AccountPage } from './pages/AccountPage'
import { ChannelPage } from './pages/ChannelPage'
import { HomePage } from './pages/HomePage'
import { NowPage } from './pages/NowPage'
import { useUser } from './user'

export function App() {
  const { login, logOut, saveError } = useUser()

  return (
    <>
      <header className="top">
        <Link to="/" className="brand">
          <img src={`${import.meta.env.BASE_URL}favicon.svg`} alt="" width="28" height="28" />
          TeleRadar
        </Link>
        <nav aria-label="Konto">
          {login && (
            <>
              <span className="login-name" title={login}>
                {login}
              </span>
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
          <Route path="/" element={<HomePage />} />
          <Route path="/teraz" element={<NowPage />} />
          <Route path="/kanal" element={<ChannelPage />} />
          <Route path="/logowanie" element={<AccountPage key="login" mode="login" />} />
          <Route path="/rejestracja" element={<AccountPage key="register" mode="register" />} />
          <Route
            path="*"
            element={
              <p className="notice">
                Nie ma takiej strony. <Link to="/">Wróć na stronę główną</Link>
              </p>
            }
          />
        </Routes>
      </main>
      <footer>Program TV: epg.ovh</footer>
    </>
  )
}

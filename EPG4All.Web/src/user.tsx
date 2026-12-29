import { createContext, use, useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { api, ApiError, describeError } from './api'

interface UserState {
  /** undefined while checking, null when nobody is logged in. */
  login: string | null | undefined
  channelIds: string[]
  saveError: string | null
  setChannelIds: (ids: string[]) => void
  toggleChannel: (id: string) => void
  logIn: (login: string, password: string) => Promise<void>
  register: (login: string, password: string) => Promise<void>
  logOut: () => Promise<void>
}

const UserContext = createContext<UserState | null>(null)

export function useUser(): UserState {
  const user = use(UserContext)
  if (!user) throw new Error('useUser needs a UserProvider')
  return user
}

export function UserProvider({ children }: { children: ReactNode }) {
  const [login, setLogin] = useState<string | null>()
  const [channelIds, setIds] = useState<string[]>([])
  const [saveError, setSaveError] = useState<string | null>(null)
  const saving = useRef(Promise.resolve())

  const load = useCallback(async () => {
    const me = await api.me()
    const channels = await api.myChannels()
    setIds(channels.map((c) => c.id))
    setLogin(me.login)
  }, [])

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>
    const check = () =>
      load().catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 503) timer = setTimeout(check, 2_000)
        else setLogin(null)
      })
    void check()
    return () => clearTimeout(timer)
  }, [load])

  const setChannelIds = useCallback((ids: string[]) => {
    // The change shows at once. Saves run one after another, so the last one wins on the server too.
    setIds(ids)
    saving.current = saving.current
      .then(() => api.saveMyChannels(ids))
      .then(() => setSaveError(null))
      .catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 401) {
          setLogin(null)
          setSaveError('Sesja wygasła. Zaloguj się ponownie, żeby zapisać kanały.')
        } else {
          setSaveError(`Nie udało się zapisać kanałów. ${describeError(error)}`)
        }
      })
  }, [])

  const value = useMemo<UserState>(() => {
    const logIn = async (name: string, password: string) => {
      await api.logIn(name, password)
      setSaveError(null)
      await load()
    }
    return {
      login,
      channelIds,
      saveError,
      setChannelIds,
      toggleChannel: (id) =>
        setChannelIds(channelIds.includes(id) ? channelIds.filter((other) => other !== id) : [...channelIds, id]),
      logIn,
      register: async (name, password) => {
        await api.register(name, password)
        await logIn(name, password)
      },
      logOut: async () => {
        await saving.current
        await api.logOut()
        setIds([])
        setSaveError(null)
        setLogin(null)
      },
    }
  }, [login, channelIds, saveError, setChannelIds, load])

  return <UserContext value={value}>{children}</UserContext>
}

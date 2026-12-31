import { useCallback, useEffect, useState } from 'react'
import { ApiError } from './api'

/** The current time, updated twice a minute. */
export function useNow(): number {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 30_000)
    return () => clearInterval(timer)
  }, [])
  return now
}

/**
 * Loads data, and again whenever `load` changes. With `refreshMs`, keeps it fresh while the page is visible.
 * Data already shown stays on screen when a refresh fails.
 */
export function useData<T>(load: (signal: AbortSignal) => Promise<T>, refreshMs?: number) {
  const [state, setState] = useState<{ load: unknown; data?: T; error?: unknown }>({ load })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const abort = new AbortController()
    let timer: ReturnType<typeof setTimeout> | undefined

    const run = async () => {
      clearTimeout(timer)
      let delay = refreshMs
      try {
        const data = await load(abort.signal)
        if (abort.signal.aborted) return
        setState({ load, data })
      } catch (error) {
        if (abort.signal.aborted) return
        setState((old) => ({ load, data: old.load === load ? old.data : undefined, error }))
        // The server has just started and is still reading the guide.
        if (error instanceof ApiError && error.status === 503) delay = 2_000
      }
      if (delay) timer = setTimeout(tick, delay)
    }
    const tick = () => {
      if (document.visibilityState === 'visible') void run()
    }

    void run()
    if (refreshMs) document.addEventListener('visibilitychange', tick)
    return () => {
      abort.abort()
      clearTimeout(timer)
      document.removeEventListener('visibilitychange', tick)
    }
  }, [load, refreshMs, attempt])

  const retry = useCallback(() => setAttempt((n) => n + 1), [])
  const current = state.load === load ? state : { data: undefined, error: undefined }
  return { data: current.data, error: current.error, retry }
}

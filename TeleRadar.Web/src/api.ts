export interface Channel {
  id: string
  name: string
  logoUrl: string | null
}

export interface ProgrammeSummary {
  start: string
  stop: string
  title: string
  category: string | null
  imageUrl: string | null
}

export interface Programme extends ProgrammeSummary {
  description: string | null
  episode: string | null
  year: number | null
  minAge: number | null
}

export interface ChannelNow {
  channel: Channel
  current: ProgrammeSummary | null
  next: ProgrammeSummary | null
}

export interface Schedule {
  channel: Channel
  date: string
  programmes: Programme[]
}

export class ApiError extends Error {
  readonly status: number
  /** Codes of the rejected fields, such as DuplicateUserName. */
  readonly codes: string[]

  constructor(status: number, message: string, codes: string[]) {
    super(message)
    this.status = status
    this.codes = codes
  }
}

async function request<T>(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`${import.meta.env.BASE_URL}api${path}`, {
    method,
    signal,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const text = await response.text()
  if (!response.ok) {
    let problem: { detail?: string; errors?: Record<string, string[]> } = {}
    try {
      problem = JSON.parse(text)
    } catch {
      // A proxy or IIS can answer with its own HTML page.
    }
    throw new ApiError(response.status, problem.detail ?? `HTTP ${response.status}`, Object.keys(problem.errors ?? {}))
  }
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  now: (signal?: AbortSignal) => request<{ channels: ChannelNow[] }>('GET', '/now', undefined, signal),
  schedule: (channelId: string, date: string, signal?: AbortSignal) =>
    request<Schedule>('GET', `/schedule?${new URLSearchParams({ channel: channelId, date })}`, undefined, signal),
  status: (signal?: AbortSignal) =>
    request<{ ready: boolean; coversUntil: string | null }>('GET', '/status', undefined, signal),
  me: () => request<{ login: string }>('GET', '/me'),
  myChannels: () => request<Channel[]>('GET', '/me/channels'),
  saveMyChannels: (ids: string[]) => request<void>('PUT', '/me/channels', ids),
  register: (login: string, password: string) => request<void>('POST', '/auth/register', { login, password }),
  logIn: (login: string, password: string) =>
    request<void>('POST', '/auth/login?useCookie=true', { login, password }),
  logOut: () => request<void>('POST', '/auth/logout'),
}

/** A message for the person, in Polish. */
export function describeError(error: unknown): string {
  if (!(error instanceof ApiError)) return 'Brak połączenia z serwerem. Sprawdź internet i spróbuj ponownie.'
  if (error.codes.includes('DuplicateUserName')) return 'Ten login jest już zajęty.'
  if (error.codes.includes('InvalidUserName')) return 'Login może zawierać litery bez polskich znaków, cyfry oraz znaki - . _ @ +'
  if (error.codes.includes('PasswordTooShort')) return 'Hasło musi mieć co najmniej 8 znaków.'
  switch (error.status) {
    case 401:
      return 'Nieprawidłowy login lub hasło. Po kilku błędnych próbach konto blokuje się na 5 minut.'
    case 404:
      return 'Nie ma takiego kanału.'
    case 429:
      return 'Za dużo prób. Odczekaj minutę i spróbuj ponownie.'
    case 503:
      return 'Program TV jeszcze się wczytuje. Za chwilę spróbujemy ponownie.'
    default:
      return 'Coś poszło nie tak po stronie serwera. Spróbuj ponownie za chwilę.'
  }
}

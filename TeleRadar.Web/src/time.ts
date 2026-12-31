const zone = 'Europe/Warsaw'
const clock = new Intl.DateTimeFormat('pl-PL', { timeZone: zone, hour: '2-digit', minute: '2-digit' })
const isoDay = new Intl.DateTimeFormat('sv-SE', { timeZone: zone })
const weekday = new Intl.DateTimeFormat('pl-PL', { timeZone: 'UTC', weekday: 'short', day: 'numeric', month: 'numeric' })

export const formatTime = (iso: string) => clock.format(new Date(iso))

/** The date in Poland, as 2026-12-28. */
export const polishDay = (time: Date | number) => isoDay.format(time)

export function addDays(day: string, count: number): string {
  const date = new Date(`${day}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + count)
  return date.toISOString().slice(0, 10)
}

export function dayLabel(day: string, today: string): string {
  if (day === today) return 'Dziś'
  if (day === addDays(today, 1)) return 'Jutro'
  return weekday.format(new Date(`${day}T00:00:00Z`))
}

/** How much of the programme has passed, from 0 to 1. */
export function progress(programme: { start: string; stop: string }, now: number): number {
  const start = Date.parse(programme.start)
  return Math.min(1, Math.max(0, (now - start) / (Date.parse(programme.stop) - start)))
}

export function minutesLeft(programme: { stop: string }, now: number): string {
  const minutes = Math.max(1, Math.ceil((Date.parse(programme.stop) - now) / 60_000))
  return minutes < 60 ? `jeszcze ${minutes} min` : `jeszcze ${Math.floor(minutes / 60)} godz. ${minutes % 60} min`
}

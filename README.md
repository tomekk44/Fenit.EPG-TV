# Fenit.EPG-TV

Program polskiej telewizji: co leci teraz i co będzie później.

## Serwer (`EPG4All.Api`)

Pobiera program z [epg.ovh](https://epg.ovh/) (format XMLTV) i udostępnia go aplikacji mobilnej jako JSON.
Wymaga [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet run --project EPG4All.Api
dotnet test EPG4All.Api.slnx
```

Po uruchomieniu serwer działa pod adresem http://localhost:5288.

| Zapytanie | Odpowiedź |
|---|---|
| `/api/now` | co leci teraz i co będzie następne, na wszystkich kanałach |
| `/api/now?channel=TVP%201&channel=TVN` | to samo dla wybranych kanałów |
| `/api/schedule?channel=TVP%201` | dzisiejszy program kanału, z opisami |
| `/api/schedule?channel=TVP%201&date=2026-12-29` | program na wybrany dzień |
| `/api/channels` | lista kanałów z logo |
| `/api/status` | czy program jest wczytany i do kiedy sięga |

- Godziny są w UTC. Dzień w `/api/schedule` liczy się według czasu polskiego.
- Identyfikator kanału w adresie trzeba zakodować: `Canal+ 1` to `Canal%2B%201`.
- Zanim program się wczyta, zapytania zwracają kod 503.

Serwer sprawdza co 6 godzin, czy jest nowy plik. Ostatni dobry plik trzyma w `EPG4All.Api/App_Data`, więc awaria źródła
ani restart nie przerywają działania. Adres źródła i częstotliwość zmienia się w sekcji `Epg` pliku `appsettings.json`.

**Przed publikacją aplikacji:** epg.ovh nie podaje warunków użycia danych, więc potrzebna jest zgoda autorów (info@epg.ovh)
albo inne źródło.

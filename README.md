# Fenit.EPG-TV

Program polskiej telewizji: co leci teraz i co będzie później.

## Uruchomienie

Potrzebne są [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), MS SQL LocalDB i
[Node.js](https://nodejs.org/) 22 lub nowszy. W dwóch osobnych terminalach:

```
dotnet run --project EPG4All.Api
```

```
cd EPG4All.Web
npm install
npm run dev
```

Strona działa pod adresem http://localhost:5173 i sama łączy się z API.

## Strona WWW (`EPG4All.Web`)

React, TypeScript i Vite. Pokazuje, co leci teraz, program każdego kanału na kolejne dni oraz własne kanały po
zalogowaniu.

## Serwer (`EPG4All.Api`)

Pobiera program z [epg.ovh](https://epg.ovh/) (format XMLTV) i udostępnia go aplikacji mobilnej jako JSON.
Konta użytkowników i ich kanały trzyma w bazie MS SQL (Entity Framework Core i ASP.NET Core Identity).

Domyślnie używa LocalDB, które instaluje się razem z Visual Studio. Bazę i tabele tworzy przy starcie. Działa pod adresem
http://localhost:5288. Testy uruchamia `dotnet test EPG4All.Api.slnx`.

| Zapytanie | Odpowiedź |
|---|---|
| `/api/now` | co leci teraz i co będzie następne, na wszystkich kanałach |
| `/api/now?channel=TVP%201&channel=TVN` | to samo dla wybranych kanałów |
| `/api/schedule?channel=TVP%201` | dzisiejszy program kanału, z opisami |
| `/api/schedule?channel=TVP%201&date=2026-12-29` | program na wybrany dzień |
| `/api/channels` | lista kanałów z logo |
| `/api/status` | czy program jest wczytany i do kiedy sięga |

Konta i kanały użytkownika:

| Zapytanie | Działanie |
|---|---|
| `POST /api/auth/register` | zakłada konto: `{"login": "...", "password": "..."}` |
| `POST /api/auth/login` | loguje i zwraca token (dla aplikacji mobilnej) |
| `POST /api/auth/login?useCookie=true` | loguje przez ciasteczko (dla strony WWW) |
| `POST /api/auth/refresh` | wymienia `{"refreshToken": "..."}` na nowy token |
| `POST /api/auth/logout` | wylogowuje z ciasteczka |
| `GET /api/me` | login zalogowanego użytkownika |
| `GET /api/me/channels` | kanały użytkownika, w jego kolejności |
| `PUT /api/me/channels` | zapisuje całą listę: `["TVP 1", "TVN"]` |
| `GET /api/me/now` | co leci teraz na kanałach użytkownika |

- Token wysyła się w nagłówku `Authorization: Bearer ...`.
- Hasło ma co najmniej 8 znaków. W bazie jest tylko jego skrót.
- Po 5 błędnych hasłach konto blokuje się na 5 minut.
- Godziny są w UTC. Dzień w `/api/schedule` liczy się według czasu polskiego.
- Identyfikator kanału w adresie trzeba zakodować: `Canal+ 1` to `Canal%2B%201`.
- Zanim program się wczyta, zapytania zwracają kod 503.

Serwer sprawdza co 6 godzin, czy jest nowy plik. Ostatni dobry plik trzyma w `EPG4All.Api/App_Data`, więc awaria źródła
ani restart nie przerywają działania. Adres źródła i częstotliwość zmienia się w sekcji `Epg` pliku `appsettings.json`.

## Baza danych

Adres bazy to ustawienie `ConnectionStrings:Default`. Hasła do bazy nie zapisuj w repozytorium. Zmiana tabel:

```
dotnet tool restore
dotnet ef migrations add NazwaZmiany --project EPG4All.Api -o Data/Migrations
```

Testy zakładają własną, tymczasową bazę w LocalDB. Inny serwer można podać w zmiennej `EPG_TEST_SERVER`.

## Publikacja na Webio

1. W panelu Webio załóż bazę MS SQL.
2. Utwórz plik `EPG4All.Api/appsettings.Production.json` (jest pomijany przez git):

   ```json
   { "ConnectionStrings": { "Default": "Server=ADRES;Database=BAZA;User Id=LOGIN;Password=HASLO;TrustServerCertificate=True" } }
   ```

3. Opublikuj projekt `EPG4All.Api` z Visual Studio albo poleceniem `dotnet publish EPG4All.Api -c Release`. Publikacja
   sama buduje też stronę WWW (potrzebny jest Node.js), więc na serwer trafia jedna aplikacja ze stroną i API.

Webio podaje na stronie MS SQL 2012, dlatego `Database:CompatibilityLevel` wynosi 110. Na nowszym serwerze można go
podnieść. Microsoft oficjalnie wspiera w EF Core dopiero MS SQL 2019, więc działanie na 2012 trzeba sprawdzić na miejscu.

**Przed publikacją aplikacji:** epg.ovh nie podaje warunków użycia danych, więc potrzebna jest zgoda autorów (info@epg.ovh)
albo inne źródło.

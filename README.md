# TeleRadar

Program polskiej telewizji: co leci teraz i co będzie później.

## Uruchomienie

Potrzebne są [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), MS SQL LocalDB i
[Node.js](https://nodejs.org/) 22 lub nowszy. W dwóch osobnych terminalach:

```
dotnet run --project TeleRadar.Api
```

```
cd TeleRadar.Web
npm install
npm run dev
```

Strona działa pod adresem http://localhost:5173 i sama łączy się z API.

## Strona WWW (`TeleRadar.Web`)

React, TypeScript i Vite. Pokazuje, co leci teraz, program każdego kanału na kolejne dni oraz własne kanały po
zalogowaniu.

## Serwer (`TeleRadar.Api`)

Pobiera program z [epg.ovh](https://epg.ovh/) (format XMLTV) i udostępnia go aplikacji mobilnej jako JSON.
Konta użytkowników i ich kanały trzyma w bazie MS SQL (Entity Framework Core i ASP.NET Core Identity).

Domyślnie używa LocalDB (ustawienie w `appsettings.Development.json`), które instaluje się razem z Visual Studio. Bazę i tabele tworzy przy starcie. Działa pod adresem
http://localhost:5288. Testy uruchamia `dotnet test TeleRadar.slnx`.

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
| `GET /api/auth/google` | przechodzi do logowania kontem Google i wraca na stronę z ciasteczkiem |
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

Serwer **niczego nie pobiera przy starcie**. Program wczytuje osobna akcja:

```
POST /api/guide/refresh
X-Refresh-Key: <klucz z Epg:RefreshKey>
```

- Klucz ustaw w `appsettings.Production.json` (lub `appsettings.Local.json`), w sekcji `Epg` → `RefreshKey`. Bez klucza akcja nie istnieje (404).
- Zły klucz daje 401, trwające odświeżanie 409, błąd źródła 502. Po sukcesie odpowiedź ma tę samą postać co `/api/status`.
- Po restarcie wywołaj akcję ponownie. Jeśli źródło nie ma nowszego pliku, program wczyta się z ostatniego dobrego pliku w `App_Data`.
- Wywołuj ją ręcznie albo z harmonogramu (np. zewnętrzny cron co kilka godzin). Adres źródła jest w sekcji `Epg` pliku `appsettings.json`.

## Baza danych (`TeleRadar.Data`)

Encje, `AppDbContext` i migracje są w osobnym projekcie `TeleRadar.Data`. Wszystkie tabele są w schemacie `TeleRadar`,
np. `TeleRadar.Users`, więc mogą dzielić bazę z innymi aplikacjami.

- `Users`, `UserChannels`: użytkownik i jego kanały.
- `Accounts`, `AccountLogins`, `AccountTokens`, `AccountClaims`: logowanie. Konta Google są w
  `AccountLogins`.
- `DataProtectionKeys`: klucze serwera, którymi podpisuje logowania.

Adres, login i hasło do bazy na swoim komputerze wpisz w `TeleRadar.Api/appsettings.Local.json`. Ten plik jest pomijany
przez git i nie trafia na serwer przy publikacji. Bez niego API używa bazy z `appsettings.Development.json` (LocalDB). Ten plik też jest tylko lokalny, bo git go pomija, więc po sklonowaniu repozytorium utwórz jeden z nich. Zawartość `appsettings.Local.json`:

```json
{ "ConnectionStrings": { "Default": "Server=ADRES;Database=TeleRadar;User Id=LOGIN;Password=HASLO;TrustServerCertificate=True" } }
```

Konto testowe: gdy w `appsettings.Local.json` są `TestUser:Login` i `TestUser:Password`, API założy je przy starcie, jeśli
jeszcze nie istnieje. Działa to tylko w trybie Development.

Zmiana tabel:

```
dotnet tool restore
dotnet ef migrations add NazwaZmiany --project TeleRadar.Data --startup-project TeleRadar.Api
```

Testy zakładają własną, tymczasową bazę w LocalDB. Inny serwer można podać w zmiennej `EPG_TEST_SERVER`.

## Logowanie przez Google

Zalogować można się loginem i hasłem albo kontem Google. Logowanie przez Google włącza się po podaniu danych aplikacji:

1. W [Google Cloud Console](https://console.cloud.google.com/auth/clients) utwórz klienta OAuth typu „Web application”.
2. Jako „Authorized redirect URIs” dodaj `http://localhost:5173/api/auth/google/callback` i ten sam adres w domenie strony,
   np. `https://DOMENA/api/auth/google/callback`.
3. Client ID i Client secret wpisz w `appsettings.Local.json`, a na serwerze w `appsettings.Production.json`, obok
   `ConnectionStrings`:

   ```json
   "Google": { "ClientId": "...", "ClientSecret": "..." }
   ```

## Publikacja na Webio

1. W panelu Webio załóż bazę MS SQL.
2. Utwórz plik `TeleRadar.Api/appsettings.Production.json` (jest pomijany przez git):

   ```json
   { "ConnectionStrings": { "Default": "Server=ADRES;Database=BAZA;User Id=LOGIN;Password=HASLO;TrustServerCertificate=True" } }
   ```

   To główny plik ustawień aplikacji na serwerze: nakłada się na `appsettings.json`. Publikacja wysyła go za każdym razem,
   a bez niego przerywa się z komunikatem, bo aplikacja bez bazy kończy się pustym błędem 500. Plików
   `appsettings.Development.json` i `appsettings.Local.json` na serwer nie wysyła.

3. Opublikuj projekt `TeleRadar.Api` z Visual Studio albo poleceniem `dotnet publish TeleRadar.Api -c Release`. Publikacja
   sama buduje też stronę WWW (potrzebny jest Node.js), więc na serwer trafia jedna aplikacja ze stroną i API.
4. W panelu Webio folder `TeleRadarApi` musi być katalogiem wirtualnym z własną aplikacją, z ustawieniem „No Managed Code”.
   Jako zwykły folder zwraca pusty błąd 500.

Adres `/TeleRadarApi/` jest zapisany w `WebsiteBase` w `TeleRadar.Api.csproj`. Dla osobnej domeny zmień go na `/`.

Webio podaje na stronie MS SQL 2012, dlatego `Database:CompatibilityLevel` wynosi 110. Na nowszym serwerze można go
podnieść. Microsoft oficjalnie wspiera w EF Core dopiero MS SQL 2019, więc działanie na 2012 trzeba sprawdzić na miejscu.

**Przed publikacją aplikacji:** epg.ovh nie podaje warunków użycia danych, więc potrzebna jest zgoda autorów (info@epg.ovh)
albo inne źródło.

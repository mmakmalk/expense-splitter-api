# Expense Splitter API

API do dzielenia wspólnych wydatków w grupie (np. na wyjeździe): kto zapłacił, ile i kto komu ile oddaje.

**Stack:** ASP.NET Core (.NET 10, Minimal APIs) · PostgreSQL · EF Core · JWT · Docker Compose · Testcontainers

> Projekt w budowie. Decyzje architektoniczne są w [`docs/adr/`](docs/adr/).

## Uruchomienie

**Wymagania:** .NET 10 SDK, Docker Desktop.

### Przez Docker (API + baza)
```bash
cp .env.example .env      # potem ustaw własne hasło i JWT_SIGNING_KEY (openssl rand -base64 48)
docker compose up --build
curl http://localhost:5080/health   # → Healthy
```

### Przykład: konto i logowanie
```bash
curl -X POST localhost:5080/auth/register -H "Content-Type: application/json" \
  -d '{"email":"ania@example.pl","displayName":"Ania","password":"correct-horse-battery"}'
curl -X POST localhost:5080/auth/login -H "Content-Type: application/json" \
  -d '{"email":"ania@example.pl","password":"correct-horse-battery"}'      # → { "accessToken": "..." }
curl localhost:5080/auth/me -H "Authorization: Bearer <accessToken>"
# po 15 min: nowa para tokenów bez hasła
curl -X POST localhost:5080/auth/refresh -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'
# wylogowanie
curl -X POST localhost:5080/auth/logout -H "Content-Type: application/json" -d '{"refreshToken":"<refreshToken>"}'
```

### Przykład: grupy
```bash
T="Authorization: Bearer <accessToken>"; J="Content-Type: application/json"
curl -X POST localhost:5080/groups -H "$T" -H "$J" -d '{"name":"Wyjazd w góry"}'           # → 201 { "id": "...", "members": [...] }
curl -X POST localhost:5080/groups/<id>/members -H "$T" -H "$J" -d '{"email":"bartek@example.pl"}'
curl localhost:5080/groups -H "$T"                  # moje grupy
curl localhost:5080/groups/<id> -H "$T"             # szczegóły (spoza grupy → 404)
curl -X DELETE localhost:5080/groups/<id> -H "$T"   # tylko twórca
```
> **Windows / Git Bash:** polskie znaki wpisane w `-d '...'` mogą dotrzeć jako złe kodowanie (API odpowie 400). Zapisz JSON do pliku w UTF-8 i wyślij go przez `--data-binary @plik.json`.

Grupa w innej walucie: `-d '{"name":"Trip","currency":"EUR"}'` (domyślnie PLN).

### Przykład: wydatki
```bash
# Ania zapłaciła 100 zł za pizzę dla 3 osób, po równo → 33.34 + 33.33 + 33.33
curl -X POST localhost:5080/groups/<groupId>/expenses -H "$T" -H "$J" -d '{
  "description": "Pizza", "amount": 100.00, "paidByUserId": "<ania>",
  "splitMethod": "equal",
  "participants": [ {"userId":"<ania>"}, {"userId":"<bartek>"}, {"userId":"<celina>"} ] }'
# inne sposoby: "exact" (participants[].amount), "percent" (participants[].weight, suma 100), "shares" (participants[].weight)
curl localhost:5080/groups/<groupId>/expenses -H "$T"            # wszystkie, od najnowszego
curl localhost:5080/groups/<groupId>/expenses/<id> -H "$T"
curl -X PUT localhost:5080/groups/<groupId>/expenses/<id> -H "$T" -H "$J" -d '{ ...jak przy dodawaniu..., "version": <z ostatniej odpowiedzi> }'   # tylko autor; stara wersja → 409
curl -X DELETE localhost:5080/groups/<groupId>/expenses/<id> -H "$T"                                # tylko autor
```

### Przykład: kto komu ile oddaje
```bash
curl localhost:5080/groups/<groupId>/balances -H "$T"
# → { "currency": "PLN",
#     "balances":  [ {"userId":"<ania>","displayName":"Ania","net":150.00}, {"userId":"<bartek>","displayName":"Bartek","net":0},
#                    {"userId":"<celina>","displayName":"Celina","net":-150.00} ],
#     "transfers": [ {"fromUserId":"<celina>","fromDisplayName":"Celina","toUserId":"<ania>","toDisplayName":"Ania","amount":150.00} ] }
# Osoby rozpoznawaj po userId: imiona (displayName) mogą się powtarzać.

# Celina oddała Ani 150 zł (zapisuje Celina albo Ania) → salda wracają do zera
curl -X POST localhost:5080/groups/<groupId>/settlements -H "$T" -H "$J" -d '{"fromUserId":"<celina>","toUserId":"<ania>","amount":150.00}'
curl localhost:5080/groups/<groupId>/settlements -H "$T"           # historia spłat
curl -X DELETE localhost:5080/groups/<groupId>/settlements/<id> -H "$T"   # pomyłka albo fałszywa spłata: usuwa oddający lub odbiorca
```

### Samo API, bez Dockera
Uruchom samą bazę i raz podaj aplikacji jej adres jako lokalny sekret (nie trafia do gita):
```bash
docker compose up db -d
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=expense_splitter;Username=expense;Password=<hasło z .env>" --project src/ExpenseSplitter.Api
dotnet user-secrets set "Jwt:SigningKey" "<min. 32 losowe znaki>" --project src/ExpenseSplitter.Api
dotnet run --project src/ExpenseSplitter.Api
```
Tabele w bazie tworzą się same przy starcie aplikacji.

## Znane ograniczenia (wersja 1.0)
Świadomie odłożone (ADR-0014, decyzja 19D):
- **Nie można opuścić grupy.** Członka może dodać każdy członek, ale nikt nie może z grupy wyjść ani zostać usunięty; zostaje tylko usunięcie całej grupy przez twórcę.
- **Brak limitu prób logowania.** Hasło można zgadywać bez ograniczeń. Przed wystawieniem API do internetu dodaj rate limiting (np. na reverse proxy).
- **Brak automatycznych testów na GitHubie (CI).** Testy uruchamia się lokalnie: `dotnet test ExpenseSplitter.slnx`.
- **Usunięcie spłaty nie zostawia śladu** (ADR-0013, decyzja 18b). Każda ze stron może ją skasować i nigdzie tego nie widać.
- **Podwójne wysłanie spłaty zapisze ją dwa razy** (brak klucza idempotencji). Listy wydatków i spłat nie są stronicowane.

Historia zmian: [CHANGELOG.md](CHANGELOG.md).

## Struktura
```
src/
  ExpenseSplitter.Api/      # endpointy (Minimal APIs), Features/<Funkcja>/...
  ExpenseSplitter.Domain/   # czysta logika: pieniądze, podział, rozliczenia
docs/adr/                   # decyzje architektoniczne
```

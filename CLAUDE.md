# Expense Splitter API

API do dzielenia wspólnych wydatków w grupie: kto zapłacił, ile i kto komu ile oddaje.
Stack: ASP.NET Core, PostgreSQL, EF Core (migracje), JWT, Docker Compose, testy integracyjne z Testcontainers.

## Zasady współpracy
1. Nie piszemy kodu, dopóki decyzja, której dotyczy, nie jest zatwierdzona.
2. Przy każdej ważnej decyzji: 2–3 opcje (zalety, wady, kiedy lepsza) i rekomendacja. Wybiera właściciel projektu.
3. Każda zatwierdzona decyzja trafia jako ADR do `docs/adr/` (szablon: `docs/adr/0000-szablon.md`).
4. Jeden krok = jeden branch = jeden PR. Po każdym kroku: co powstało, jak działa w środku, co może się zepsuć.
5. Słabszy wybór mówimy wprost.
6. Tłumaczymy prostymi słowami i z rysunkiem (tablica).

## Git
- Nigdy nie pushujemy bezpośrednio na `main`. Zawsze branch, a potem PR.
- Nazwy branchy: `feat/...`, `fix/...`, `chore/...`, `test/...`, `docs/...`, `ci/...`.
- Każdy PR przed mergem przechodzi `/code-review` i `/security-review`.

## Automatyzacja Claude Code (`.claude/`)
- `hooks/block-push-main.sh` (PreToolUse, Bash): blokuje push na `main`/`master`, force push (`--force`, `-f`, `+refspec`), `--mirror` i `--all`.
- `hooks/build-after-edit.sh` (PostToolUse, Edit/Write): `dotnet build` po edycji pliku `.cs`/`.csproj`/`.props`/`.targets`/`.sln(x)`.
- `hooks/run-tests-on-stop.sh` (Stop): `dotnet test` na koniec tury, gdy kod się zmienił. Maksymalnie 3 próby naprawy. Wymaga działającego Dockera.
- `hooks/lib.sh`: wspólne funkcje (czytanie pól z JSON-a hooka bez `jq`).
- `settings.json`: lista tego, co wolno bez pytania (build, test, git status...), i tego, czego nie wolno nigdy (.env, force push, reset --hard, merge PR).
- Własne ustawienia lokalne trzymaj w `.claude/settings.local.json` (nie trafia do gita).

## Architektura
Zobacz `docs/adr/`. Najważniejsze:
- ADR-0001: vertical slices w `ExpenseSplitter.Api`, czysta logika w `ExpenseSplitter.Domain` (bez zależności od EF Core i ASP.NET).
- ADR-0003: .NET 10. Wspólne ustawienia w `Directory.Build.props` (ostrzeżenia = błędy).
- ADR-0004: Minimal APIs. Jeden endpoint = jeden plik w `Features/<Funkcja>/`. Bez MediatR.
- ADR-0006: migracje bazy wykonują się przy starcie aplikacji.
- ADR-0007: wszystkie błędy jako ProblemDetails. ADR-0008: walidacja wbudowana w .NET 10 (atrybuty).
- ADR-0009: logowanie: JWT na 15 min + refresh token na 7 dni (rotacja). Klucz `Jwt:SigningKey` nigdy w repo.
- ADR-0010: grupy: tylko osoby z kontem, wszyscy członkowie równi, usuwa tylko twórca. Spoza grupy → zawsze 404 (zapytania zawężone do członka: `GroupQueries.LoadForMemberAsync`).
- ADR-0013: rozliczenia: saldo = zapłacone − udziały, przelewy algorytmem zachłannym (`Domain/Balances/BalanceCalculator`). Spłaty (`Domain/Settlements`) zapisuje i usuwa tylko ten, kto oddaje albo dostaje (17A, 18A).
- ADR-0012: wydatki: 4 sposoby podziału (equal/exact/percent/shares), zmienia tylko autor, usunięcie grupy usuwa wydatki. Reguły w `Domain/Expenses`, `ExpenseRuleException` → 400.
- ADR-0011: pieniądze tylko jako `Money` (grosze w `long` + waluta). Nigdy `double`/`float`. Dzielenie tylko przez `SplitEvenly`/`Allocate` (reszta groszy dla kolejnych osób).
- ADR-0005: testy integracyjne z prawdziwym Postgresem (Testcontainers), jeden kontener na przebieg, czyszczenie bazy przez Respawn przed każdym testem.

## Testy
- Jednostkowe (logika Domain, bez bazy, ułamek sekundy): `tests/ExpenseSplitter.Domain.Tests`. Każda reguła liczenia pieniędzy ma tu test.
- Integracyjne: `tests/ExpenseSplitter.Api.IntegrationTests`. Nowa klasa testów:
  `[Collection(ApiCollection.Name)] public class XTests(ApiFactory api) : IntegrationTest(api)`.
  Masz wtedy `Client` (HttpClient do API) i czystą bazę na starcie każdego testu.
- Nazwy testów opisują zachowanie: `Health_returns_200_Healthy`.
- Zegar w testach: `Api.Time` (FakeTimeProvider), wspólny dla wszystkich testów, który może iść tylko do przodu. Liczymy czas zawsze względem `Api.Time.GetUtcNow()`, nigdy względem stałej daty ani `DateTime.UtcNow`.
- Wymagają działającego Docker Desktop.

## Komendy
- Build: `dotnet build ExpenseSplitter.slnx`
- Testy: `dotnet test ExpenseSplitter.slnx`
- API + baza: `docker compose up --build` (wymaga `.env`, wzór w `.env.example`)
- Health check: `GET /health` (sprawdza też bazę)
- Nowa migracja EF Core: `dotnet ef migrations add <Nazwa> -p src/ExpenseSplitter.Api -o Infrastructure/Persistence/Migrations`. Migracje wykonują się same przy starcie API (ADR-0006).

## Wydania
- `/release <wersja>` (`.claude/skills/release/`): numer wersji w `Directory.Build.props`, wpis w `CHANGELOG.md`, PR. Po scaleniu: `/release publish <wersja>` robi tag i stronę wydania na GitHubie (ADR-0014). SemVer, tagów się nie przesuwa.

## Endpointy (wzór dla każdej funkcji)
- **Nowy endpoint dodawaj komendą `/new-endpoint <Funkcja> <Akcja> <METODA> <ścieżka>`** (`.claude/skills/new-endpoint/`). Skill prowadzi przez poniższy wzór, szablony i testy.
- `src/ExpenseSplitter.Api/Features/<Funkcja>/<Akcja>.cs`: statyczna klasa z `Request` (record + atrybuty walidacji), `Response`, `Map(group)` i `HandleAsync(...)`. Gdy kilka akcji zwraca dokładnie to samo, mogą dzielić jeden typ odpowiedzi w osobnym pliku (np. `Features/Auth/TokenResponse.cs`). To samo dotyczy zapytań, które z założenia są identyczne, np. dodanie i zmiana wydatku (`Features/Expenses/ExpenseRequest.cs`).
- Limity długości: stałe w jednym miejscu (np. `User.EmailMaxLength`, `RefreshTokenIssuer.TokenMaxLength`), nigdy liczby wpisane na sztywno.
- `Features/<Funkcja>/<Funkcja>Endpoints.cs` tworzy grupę (`MapGroup("/...")`) i wywołuje `Map` każdej akcji. `Program.cs` wywołuje `app.Map<Funkcja>Endpoints()`.
- Wyniki przez `TypedResults`. Błędy przez `TypedResults.Problem(detail, statusCode, title)` (ADR-0007).
- Walidacja kształtu danych: atrybuty na requeście (ADR-0008). Reguły biznesowe: w Domain albo w handlerze.
- Endpoint wymagający logowania: `.RequireAuthorization()`. Id zalogowanego użytkownika: `principal.GetUserId()` (`Infrastructure/Auth/CurrentUser.cs`). Nie parsuj claimu `sub` ręcznie.
- Czas zawsze z wstrzykniętego `TimeProvider`, nigdy z `DateTime.UtcNow`.

## Baza danych
- `AppDbContext` jest w `src/ExpenseSplitter.Api/Infrastructure/Persistence/`. Mapowanie encji tylko przez `IEntityTypeConfiguration` w `Configurations/`, nigdy przez atrybuty w Domain.
- Encje (np. `User`) żyją w `ExpenseSplitter.Domain`. Id to UUID v7 tworzony w domenie (`Guid.CreateVersion7`).
- Nazwy tabel i kolumn: snake_case (automatycznie).

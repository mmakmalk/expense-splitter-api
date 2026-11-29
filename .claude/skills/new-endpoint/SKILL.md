---
name: new-endpoint
description: Dodaje nowy endpoint API w tym projekcie według ustalonego wzoru (vertical slice + Minimal API + walidacja + ProblemDetails + testy integracyjne). Użyj, gdy użytkownik wpisze /new-endpoint albo poprosi o nowy adres/endpoint API.
argument-hint: "<Funkcja> <Akcja> <METODA> <ścieżka>, np. Groups CreateGroup POST /groups"
---

# /new-endpoint: nowy endpoint według wzoru projektu

Argumenty: `$ARGUMENTS`. Oczekiwany format: `<Funkcja> <Akcja> <METODA> <ścieżka>`, np. `Groups CreateGroup POST /groups`.
Jeśli czegoś brakuje albo opis jest niejasny (co endpoint przyjmuje, co zwraca, kto ma dostęp), **zapytaj, zanim napiszesz kod**.

## 0. Zanim zaczniesz
1. Sprawdź `git branch --show-current`. Na `main` nie pracujemy: utwórz branch `feat/<krótka-nazwa>`.
2. Przeczytaj `CLAUDE.md` (sekcje „Endpointy”, „Baza danych”, „Testy”) i ADR-y w `docs/adr/`, których dotyczy zmiana.
3. **Zasada nr 1 projektu:** jeśli endpoint wymaga decyzji, której jeszcze nie ma w ADR (np. nowa reguła uprawnień, nowy sposób liczenia), zatrzymaj się. Przedstaw 2–3 opcje z zaletami i wadami oraz rekomendację, i poczekaj na wybór.

## 1. Pliki do utworzenia lub zmiany
| Co | Gdzie |
|---|---|
| Endpoint (Request, Response, Map, HandleAsync) | `src/ExpenseSplitter.Api/Features/<Funkcja>/<Akcja>.cs` (szablon: `templates/Endpoint.cs.txt`) |
| Rejestracja w grupie | `src/ExpenseSplitter.Api/Features/<Funkcja>/<Funkcja>Endpoints.cs`: dopisz `<Akcja>.Map(group);`. Jeśli plik nie istnieje, utwórz go jak `Features/Auth/AuthEndpoints.cs` i dodaj `app.Map<Funkcja>Endpoints();` w `Program.cs` |
| Logika biznesowa (liczenie, reguły) | `src/ExpenseSplitter.Domain/...`, **nie** w handlerze (ADR-0001) |
| Nowa encja | klasa w Domain + `IEntityTypeConfiguration` w `Infrastructure/Persistence/Configurations/` + `DbSet` w `AppDbContext` + migracja: `dotnet ef migrations add <Nazwa> -p src/ExpenseSplitter.Api -o Infrastructure/Persistence/Migrations` |
| Testy | `tests/ExpenseSplitter.Api.IntegrationTests/<Funkcja>/<Akcja>Tests.cs` (szablon: `templates/EndpointTests.cs.txt`) |

## 2. Zasady, których szablon pilnuje
- **Walidacja kształtu danych** atrybutami na `Request` (`[property: Required, MaxLength(...)]`). Limity bierz ze stałych (np. `User.EmailMaxLength`), nigdy nie wpisuj liczb na sztywno (ADR-0008).
- **Błędy** zawsze przez `TypedResults.Problem(detail, statusCode, title)`. `title` to krótka, stała nazwa błędu, a `detail` to zdanie dla człowieka (ADR-0007).
- **Typ wyniku** jawnie: `Task<Results<Ok<Response>, ProblemHttpResult>>` itd.
- **GET i DELETE nie mają ciała:** usuń parametr `Request` z szablonu, a dane bierz z adresu (`/groups/{id}` → `Guid id`) albo z query (`[AsParameters]`). Inaczej aplikacja nie wystartuje.
- Szablony używają nazw `MyFeature`/`MyAction`: zamień je **wszystkie**. Szablon testów zawiera `Assert.Fail("TODO...")` w teście dostępu do cudzych danych: test trzeba wypełnić, nie usuwać.
- **Logowanie:** domyślnie `.RequireAuthorization()`. `AllowAnonymous()` tylko tam, gdzie to konieczne (rejestracja, logowanie). Id użytkownika: `principal.GetUserId()`.
- **Dostęp do cudzych danych:** zawsze filtruj zapytanie po zalogowanym użytkowniku (np. „tylko grupy, do których należy”). Nigdy nie zakładaj, że skoro ktoś zna id, to ma dostęp. Ustaloną regułę (403 czy 404) sprawdź w ADR.
- **Czas** tylko z wstrzykniętego `TimeProvider`.
- **Baza:** `CancellationToken ct` przekazuj do każdego wywołania EF. Do odczytu używaj `AsNoTracking()`.

## 3. Testy (minimum dla każdego endpointu)
1. Szczęśliwa ścieżka: poprawny status i treść odpowiedzi.
2. Złe dane → 400 z listą pól (`ValidationProblemDetails`).
3. Bez tokenu → 401 (jeśli endpoint wymaga logowania).
4. Cudze dane: inny użytkownik nie widzi i nie zmienia zasobu.
5. Każdy przypadek biznesowy, który zwraca inny kod (409, 404...).

Czas w testach liczymy względem `Api.Time.GetUtcNow()`. Każdy test zaczyna od pustej bazy.

## 4. Sprawdzenie
1. `dotnet build ExpenseSplitter.slnx`: 0 ostrzeżeń (ostrzeżenie = błąd).
2. `dotnet test ExpenseSplitter.slnx`: wszystko zielone (wymaga działającego Dockera).
3. Dopisz przykład `curl` w `README.md` (sekcja z przykładami), jeśli to nowa funkcja dla użytkownika.

## 5. Raport dla użytkownika (prostymi słowami)
- Co powstało: adres, co przyjmuje, co zwraca.
- Jak to działa w środku: 2–3 zdania.
- Co może się zepsuć.
- Wyniki testów.

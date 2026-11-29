# ADR-0006: Migracje bazy uruchamiane przy starcie aplikacji

- **Data:** 2026-11-29
- **Status:** Zaakceptowana

## Kontekst
EF Core generuje migracje, czyli przepisy na zmiany w bazie („dodaj tabelę users”). Trzeba ustalić, kto i kiedy je wykonuje: w Dockerze, w testach i przy `dotnet run`.

## Opcje
1. **Przy starcie aplikacji** (`Database.MigrateAsync()` przed przyjęciem pierwszego żądania). Docker i testy działają bez dodatkowych kroków. Ryzyko: kilka kopii API startujących naraz. Od EF Core 9 migracje biorą jednak blokadę w bazie, więc druga kopia czeka, zamiast migrować drugi raz.
2. **Osobny kontener-„budowniczy”** (migration bundle) uruchamiany w compose przed API. Tak robi się w dużych systemach. Więcej konfiguracji, a testy i tak musiałyby migrować same.
3. **Ręcznie** (`dotnet ef database update`). Pełna kontrola, ale łatwo zapomnieć i wtedy aplikacja pada.

## Decyzja
**Opcja 1: przy starcie aplikacji.**

## Konsekwencje
- `Program.cs` wywołuje `app.MigrateDatabaseAsync()` (`Infrastructure/Persistence/PersistenceSetup.cs`) przed `app.Run()`.
- Testy integracyjne dostają aktualny schemat automatycznie, przy starcie API w `ApiFactory`.
- Jeśli migracja się nie uda, aplikacja nie wystartuje, i dobrze: lepiej nie działać niż działać na złym schemacie.
- Przy pierwszym starcie na pustej bazie w logach pojawia się `fail: ... SELECT ... FROM "__EFMigrationsHistory"`. To niegroźne: EF Core sprawdza historię, zanim jej tabela istnieje, a zaraz potem ją tworzy.
- Nowa migracja: `dotnet ef migrations add <Nazwa> -p src/ExpenseSplitter.Api -o Infrastructure/Persistence/Migrations`. Do tworzenia migracji nie trzeba bazy, wystarczy `DesignTimeDbContextFactory`.
- Gdyby API kiedyś działało w wielu kopiach na produkcji, wracamy do opcji 2.

## Inne ustalenia w tym kroku (bez osobnej decyzji)
- **Id użytkownika: UUID v7** (`Guid.CreateVersion7`). Nie da się go zgadnąć, jak `/users/2`, a jest uporządkowany w czasie, więc indeksy zostają szybkie.
- **E-mail zapisywany małymi literami**, z unikalnym indeksem: jedno konto na adres, bez względu na wielkość liter.
- **Nazwy w bazie w stylu snake_case** (`display_name`), zgodnie z konwencją PostgreSQL (`EFCore.NamingConventions`).
- **`/health` sprawdza też bazę**: gdy baza nie odpowiada, zwraca 503 „Unhealthy”.

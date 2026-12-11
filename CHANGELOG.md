# Changelog

Wszystkie ważne zmiany w projekcie. Format: [Keep a Changelog](https://keepachangelog.com/pl/1.1.0/), wersje: [SemVer](https://semver.org/lang/pl/).
Wpisy dodaje komenda `/release` (ADR-0014).

## [1.0.0] - 2026-12-11

Pierwsze wydanie: API do dzielenia wspólnych wydatków w grupie.

### Dodane
- **Konta i logowanie:** rejestracja, logowanie, `GET /auth/me`. Token dostępu JWT na 15 minut i refresh token na 7 dni z rotacją; ponowne użycie starego refresh tokenu unieważnia całą rodzinę tokenów. Wylogowanie (#5, #6).
- **Grupy:** tworzenie (z walutą, domyślnie PLN), lista moich grup, szczegóły, dodawanie członków po e-mailu, usuwanie przez twórcę. Osoba spoza grupy zawsze dostaje 404 (#8).
- **Wydatki:** dodawanie, lista, szczegóły, zmiana i usuwanie (tylko autor). Cztery sposoby podziału: po równo, dokładne kwoty, procenty, udziały. Kwoty liczone w groszach, bez błędów zaokrągleń (#9, #10, #11).
- **Ochrona przed edycją ze starej kopii:** każdy wydatek ma `version`; zmiana ze starą wersją → 409 (#11).
- **Salda i przelewy:** `GET /groups/{id}/balances` pokazuje saldo każdej osoby i najmniejszą (w praktyce) listę przelewów, po których wszyscy są na zero (#12).
- **Spłaty:** zapis „X oddał Y kwotę” przez jedną ze stron, historia spłat, usuwanie przez oddającego lub odbiorcę. Spłaty zmieniają salda (#13, #14).
- Błędy w jednym formacie (ProblemDetails, RFC 9457), walidacja danych wejściowych, `GET /health` ze sprawdzeniem bazy (#2, #4).
- Uruchamianie jednym poleceniem: `docker compose up --build` (API + PostgreSQL, migracje bazy przy starcie) (#2, #4).
- Testy: jednostkowe logiki pieniędzy i sald oraz integracyjne na prawdziwym PostgreSQL (Testcontainers) (#3).
- Automatyzacja Claude Code: hooki (build po edycji, testy na koniec tury, blokada pushy na `main`), komendy `/new-endpoint` i `/release` (#1, #7, #15).

### Znane ograniczenia
Zobacz sekcję „Znane ograniczenia” w README.

[1.0.0]: https://github.com/mmakmalk/expense-splitter-api/releases/tag/v1.0.0

# ADR-0012: Wydatki: sposoby podziału i uprawnienia

- **Data:** 2026-11-30
- **Status:** Zaakceptowana

## Kontekst
Członek grupy dodaje wydatek („Ania zapłaciła 120 zł za pizzę dla 3 osób”). Trzeba ustalić, jak można go podzielić i kto może go później zmienić.

## Decyzja 13: sposoby podziału
1. Tylko po równo.
2. Po równo + dokładne kwoty.
3. **Po równo + dokładne kwoty + procenty + udziały.** ← **wybrane** (`Money.Allocate` już to umie)

## Decyzja 14: kto może zmienić / usunąć wydatek
1. **Tylko autor wpisu.** ← **wybrane**
2. Każdy członek.
3. Autor + twórca grupy.

## Decyzja 15: edycja ze starej kopii (np. druga karta przeglądarki)
1. **Numer wersji w treści:** każda odpowiedź ma `"version"`, a `PUT` musi go odesłać. Inna wersja w bazie → 409, nic nie zostaje nadpisane. ← **wybrane**
2. ETag + `If-Match` (standard HTTP): to samo w nagłówkach, trudniejsze do testowania z curl.
3. Ostatni zapis wygrywa: zero pracy, ale cicha utrata zmian.

Szczegóły: `version` to PostgreSQL `xmin` (`Expense.Version`). Brak `version` w `PUT` → 400. Wersja jest sprawdzana dwa razy: od razu w handlerze i jeszcze raz w samym `UPDATE` (`OriginalValue`), więc zapis, który wciśnie się pomiędzy, też dostanie 409. Przy `POST` pole jest ignorowane.

## Ustalone bez osobnej decyzji (zaakceptowane przez właściciela 2026-11-30)
- **Usunięcie grupy usuwa jej wydatki** (kaskada w bazie). Grupę może usunąć tylko twórca (ADR-0010). Alternatywa: blokować usuwanie grupy z wydatkami.
- Dodać wydatek może każdy członek (wszyscy równi, ADR-0010), także za kogoś innego (płacący ≠ autor).
- Kwoty w API to liczby dziesiętne z maksymalnie 2 miejscami po przecinku (`120.50`). W środku są grosze (ADR-0011). Więcej miejsc → 400.
- Limity: kwota od 0,01 do 100 000 000,00, maksymalnie 100 osób w jednym wydatku, opis 1–200 znaków.
- Waluta wydatku = waluta grupy (podawana przy tworzeniu grupy, domyślnie PLN).
- Kolejność osób w podziale = kolejność podana przez klienta. Ona decyduje, kto dostaje „zgubiony grosz” (ADR-0011).
- Reguły biznesowe sprawdza Domain (`ExpenseRuleException` → 400 z czytelnym powodem). Baza dodatkowo pilnuje `amount_minor > 0`.

## Konsekwencje
- `POST /groups/{groupId}/expenses`, `GET /groups/{groupId}/expenses`, `GET /groups/{groupId}/expenses/{id}`.
- Krok 6c: `PUT /groups/{groupId}/expenses/{id}` (zastępuje cały wydatek, to samo ciało co przy dodawaniu) i `DELETE`. **Tylko autor**: inny członek dostaje 403, obcy 404. Waluty wydatku nie da się zmienić. Edycja ze starej kopii → 409 (decyzja 15, niżej).
- Czas zapisu jest zaokrąglany do mikrosekundy (dokładność PostgreSQL), więc API zwraca ten sam czas przed odczytem z bazy i po nim.
- Osoba spoza grupy dostaje 404 (ADR-0010). Id wydatku z innej grupy również daje 404.
- Konta osoby, która występuje w wydatkach, nie da się usunąć (`ON DELETE RESTRICT`). Usuwania kont jeszcze nie ma.
- Wiersz wydatku ma wersję (`xmin`) na potrzeby jednoczesnych edycji w kroku 6c.

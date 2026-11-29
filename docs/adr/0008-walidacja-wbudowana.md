# ADR-0008: Walidacja danych wejściowych wbudowana w .NET 10

- **Data:** 2026-11-29
- **Status:** Zaakceptowana

## Kontekst
Trzeba sprawdzać dane od ludzi, zanim trafią do logiki: czy e-mail ma format e-maila, czy hasło ma co najmniej 8 znaków itd.

## Opcje
1. **Wbudowana walidacja Minimal API w .NET 10** (`AddValidation()` + atrybuty `[Required]`, `[EmailAddress]`, `[MinLength]`...). Bez dodatkowych bibliotek, błędy automatycznie jako 400 ProblemDetails z listą pól.
2. **FluentValidation.** Reguły w osobnych klasach, większe możliwości (np. reguły zależne od innych pól). Kosztem jest dodatkowa biblioteka i więcej kodu.

## Decyzja
**Wbudowana walidacja .NET 10.**

## Konsekwencje
- Request to `record` z atrybutami `[property: ...]` na polach. Endpoint dostaje już sprawdzone dane.
- Walidacja „kształtu” danych (format, długość) jest w requestach. Reguły biznesowe (np. „e-mail zajęty”) są w endpoincie albo w Domain.
- Gdyby reguły stały się bardzo złożone, możemy dla jednego endpointu dodać FluentValidation bez zmiany pozostałych.

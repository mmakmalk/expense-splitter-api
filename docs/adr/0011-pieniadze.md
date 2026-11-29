# ADR-0011: Pieniądze: grosze jako liczby całkowite, jedna waluta na grupę, „zgubiony grosz” po kolei

- **Data:** 2026-11-29
- **Status:** Zaakceptowana

## Kontekst
Wydatki trzeba dzielić między ludzi: 100 zł na 3 osoby to 33,33 zł z groszem reszty. Musimy ustalić, jak przechowujemy kwoty i kto dostaje resztę, tak żeby suma części **zawsze** równała się całości.

## Decyzja 11: jak trzymamy kwoty
1. **Grosze jako liczby całkowite (`long`) + jedna waluta na grupę.** ← **wybrane**
2. Złotówki jako `decimal` + jedna waluta: też dokładne, ale łatwiej przypadkiem dostać 33,333… i trzeba pilnować zaokrągleń w wielu miejscach.
3. Wiele walut w jednej grupie: kursy, przeliczanie, dużo kodu.

## Decyzja 12: kto dostaje resztę („zgubiony grosz”)
1. **Kolejne osoby z listy, zawsze w tej samej kolejności.** ← **wybrane**
2. Płacący: zawsze ta sama osoba dopłaca.
3. Losowo: nie da się przewidzieć ani przetestować.

## Konsekwencje
- `ExpenseSplitter.Domain.Amounts.Money`: `Minor` (grosze, `long`) + `Currency`. Dodawanie i odejmowanie tylko w tej samej walucie (inaczej wyjątek), z kontrolą przepełnienia (`checked`).
- `SplitEvenly(n)` i `Allocate(wagi)` (procenty albo udziały): każda część jest zaokrąglana w dół, a pozostałe grosze idą po jednym do kolejnych osób z niezerową wagą. **Suma części = kwota, co do grosza.** Sprawdza to test na 2000 losowych kwot.
- Obliczenia na `Int128`, więc nawet ogromne kwoty się nie przepełnią.
- Kwotę ujemną (zwrot, korekta) dzielimy jak dodatnią i odwracamy znaki, z tą samą kolejnością reszty.
- `Money` zawsze ma walutę: brak waluty (`default`) to wyjątek. Kod waluty sprawdzamy jako litery ASCII **przed** zamianą na wielkie (inaczej np. turecka litera „ı” zamieniłaby się w „I”).
- `Currency`: trzy wielkie litery (ISO 4217), np. `PLN`. Każda waluta ma 100 jednostek drobnych. Waluty bez groszy (np. JPY) na razie nie są obsługiwane.
- Kolejność „listy osób” ustali endpoint wydatku (krok 6b). Musi być stała, np. kolejność podana przez klienta.
- Nowy projekt `tests/ExpenseSplitter.Domain.Tests`: szybkie testy bez bazy i Dockera (ułamek sekundy).

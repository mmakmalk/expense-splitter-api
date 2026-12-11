# ADR-0013: Rozliczenia: salda, najmniej przelewów i zapis spłat

- **Data:** 2026-11-30
- **Status:** Zaakceptowana. Wdrożona: 16B w kroku 7a, 17A w kroku 7b.

## Kontekst
Z wydatków trzeba policzyć, kto komu ile oddaje. Przykład: Ania zapłaciła 300 zł (hotel), Bartek 150 zł (jedzenie), oba wydatki po równo na 3 osoby.

## Decyzja 16: jak pokazać, kto komu ile oddaje
1. Każdy dług osobno: w przykładzie 4 przelewy.
2. **Saldo każdej osoby + najmniej przelewów:** w przykładzie Ania +150, Bartek 0, Celina −150, czyli 1 przelew (Celina → Ania 150). ← **wybrane**
3. Tylko saldo, bez propozycji przelewów.

## Decyzja 17: jak zapisać, że ktoś oddał pieniądze
1. **Osobny zapis spłaty** („Celina oddała Ani 150 zł”), który przesuwa salda do zera. ← **wybrane** (krok 7b)
2. Spłata jako zwykły wydatek.
3. Bez zapisu spłat.

## Jak liczymy (krok 7a)
- **Saldo** = suma zapłaconych wydatków − suma swoich udziałów (w groszach, ADR-0011). Suma sald w grupie zawsze wynosi 0. Jeśli nie, dane są uszkodzone i `BalanceCalculator` rzuca wyjątek.
- **Przelewy (algorytm zachłanny):** w kółko osoba z największym minusem oddaje osobie z największym plusem, aż wszyscy są na zero. Remisy rozstrzyga id, więc wynik jest zawsze ten sam.
  - Najwyżej (liczba osób − 1) przelewów.
  - Nie zawsze daje matematyczne minimum (to problem NP-trudny), ale jest prosty i przewidywalny.
  - Test na 500 losowych grupach sprawdza, że po przelewach wszyscy mają 0.
- Logika jest w `Domain/Balances/BalanceCalculator`. Sumy liczy baza (`GROUP BY`) w jednej transakcji `REPEATABLE READ`, żeby wszystkie odczyty pochodziły z tej samej chwili.
- `GET /groups/{groupId}/balances` → `{ currency, balances[{userId, displayName, net}], transfers[{from…, to…, amount}] }`. Tylko członkowie, obcy → 404.
- Osoby bez wydatków są pokazane z saldem 0, w kolejności dołączenia do grupy.

## Spłaty (krok 7b, decyzja 17A)
- `POST /groups/{groupId}/settlements` `{ fromUserId, toUserId, amount }` → 201. Zapisać może **tylko osoba, która oddaje, albo ta, która dostaje**. Inny członek dostaje 403, obcy 404.
- `GET /groups/{groupId}/settlements` → lista od najnowszej (tylko członkowie). `DELETE .../{id}` → **obie strony spłaty** (decyzja 18, niżej). Inni członkowie dostają 403.
- Saldo = zapłacone − udziały **+ oddane − otrzymane**. Częściowe spłaty się sumują. Nadpłata przesuwa saldo na drugą stronę, a przelewy to pokażą.
- Reguły w `Domain/Settlements/Settlement`: dwie różne osoby, obie w grupie, kwota 0,01–100 000 000, waluta grupy. Baza dodatkowo pilnuje `amount_minor > 0` i `from_user_id <> to_user_id`.
- Usunięcie grupy usuwa jej spłaty (tak jak wydatki). Kont uczestników nie da się usunąć (`RESTRICT`).
- Spłat się nie edytuje: pomyłkę usuwa się i zapisuje od nowa.
- Kolejność sprawdzania: najpierw poprawność danych (400), na końcu „czy wolno” (403).
- **Znane ograniczenia:** (1) wysłanie tego samego zapisu dwa razy (podwójne kliknięcie, ponowienie po zerwanym połączeniu) zapisze spłatę dwa razy, bo nie ma klucza idempotencji. Pomyłkę trzeba usunąć. (2) Lista spłat nie jest stronicowana; przy bardzo długiej historii do rozważenia.

## Decyzja 18: fałszywa spłata
Problem znaleziony przez oba przeglądy PR #13: dłużnik mógł zapisać „oddałem”, choć nie oddał, a wierzyciel nie mógł tego cofnąć (usuwał tylko ten, kto zapisał).
1. **Obie strony spłaty mogą usunąć zapis.** ← **wybrane**. Wierzyciel usuwa fałszywy zapis i dług wraca.
2. Potwierdzenie przez odbiorcę (stan „czeka”): bezpieczniej, ale więcej kodu.
3. Zapisuje tylko odbiorca: zmienia decyzję 17A.

Konsekwencja: usunięcie jest **trwałe i nie zostawia śladu**. Odbiorca może więc skasować spłatę, która naprawdę była (dług „wraca”), a dłużnik nie ma w aplikacji dowodu. Przyjęte świadomie (decyzja 18b, niżej): grupa to znajomi, którzy sobie ufają.

### Decyzja 18b: ślad po usuniętych spłatach (znalezione przez `/code-review` PR #14)
1. **Zostawić jak jest, opisać ograniczenie.** ← **wybrane** (2026-12-11, priorytet: szybkie wydanie 1.0)
2. Usunięta spłata zostaje na liście jako „usunięta przez X” (miękkie usuwanie).
3. Odbiorca potwierdza spłatę (stan „czeka”).

Do rozważenia po 1.0: opcja 2. Reguła jest w jednym miejscu: `Settlement.CanBeDeletedBy`. Ten sam warunek powtarza samo `DELETE` w bazie.

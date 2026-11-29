# ADR-0010: Grupy: kto może być członkiem i co może robić

- **Data:** 2026-11-29
- **Status:** Zaakceptowana

## Kontekst
Grupa (np. „Wyjazd w góry”) zbiera ludzi, między których dzielimy wydatki. Trzeba ustalić, kto może być członkiem i kto co może zrobić.

## Decyzja 9: kto może być w grupie
1. **Tylko osoby z kontem** (dodawane po e-mailu). ← **wybrane**
2. Także „goście” bez konta (samo imię): bliżej życia, ale dwa rodzaje członków to więcej kodu i przypadków (np. gość później zakłada konto).
3. Zaproszenia linkiem: wygodne, ale to kody zaproszeń, ich wygasanie i więcej bezpieczeństwa do pilnowania.

## Decyzja 10: co może członek
1. **Wszyscy członkowie równi:** każdy dodaje ludzi (i później wydatki). Usunąć grupę może tylko twórca. ← **wybrane**
2. Tylko twórca dodaje i usuwa ludzi.
3. Role (admin/member) do nadawania.

## Ustalone bez osobnej decyzji
- **Osoba spoza grupy zawsze dostaje 404** („nie ma takiej grupy”), także gdy grupa istnieje. Nie zdradzamy nawet jej istnienia. Każde zapytanie o grupę jest zawężone warunkiem „pytający jest członkiem”.
- **Członek, który próbuje usunąć cudzą grupę, dostaje 403.** On i tak widzi grupę, więc ukrywanie jej nie ma sensu.
- Twórca automatycznie zostaje pierwszym członkiem.
- Dodanie kogoś, kto już jest w grupie → 409. E-mail bez konta → 404 „User not found” (dodaj osobę, gdy się zarejestruje). Ujawnia to, czy e-mail ma konto, ale tę informację i tak zdradza rejestracja (ADR-0009).
- Baza pilnuje „raz w grupie” kluczem głównym `(group_id, user_id)`. Usunięcie grupy kasuje jej członkostwa (kaskada).
- Konta twórcy nie da się usunąć, dopóki istnieje jego grupa (`ON DELETE RESTRICT`). Usuwania kont jeszcze nie ma.

## Znane ryzyko
Każdy członek może dodać do swojej grupy **dowolną** osobę z kontem, bez jej zgody, a ta osoba nie ma jeszcze jak wyjść. Obcy znający czyjś e-mail może więc „zaśmiecić” mu listę grup i pokazać jego e-mail członkom swojej grupy. To konsekwencja decyzji 9A/10A (bez zaproszeń). Naprawi to endpoint „opuść grupę” albo zaproszenia z akceptacją. Do rozważenia przed wersją 1.0.

## Odpowiedzi
- `POST /groups` → 201 + `Location: /groups/{id}`.
- `POST /groups/{id}/members` → **200** (grupa już istniała, tylko się zmieniła) z aktualną listą członków.
- Grupa usunięta w trakcie dodawania członka → 404. Bilet ważny, ale konto już nie istnieje → 401.

## Konsekwencje
- Adresy: `POST /groups`, `GET /groups`, `GET /groups/{id}`, `POST /groups/{id}/members`, `DELETE /groups/{id}`.
- Na razie nie ma wychodzenia z grupy ani usuwania członków. Wrócimy do tego przy wydatkach, bo usunięcie osoby z wydatkami wymaga przemyślenia rozliczeń.
- Usunięcie grupy z wydatkami: zdecydujemy w kroku 6 (wydatki).

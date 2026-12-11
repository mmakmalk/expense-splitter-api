---
name: release
description: Wydaje nową wersję projektu (decyzja 20B, ADR-0014): numer wersji, wpis w CHANGELOG.md, PR, a po scaleniu tag i strona wydania na GitHubie. Użyj, gdy użytkownik wpisze /release albo poprosi o wydanie wersji.
argument-hint: "<wersja, np. 1.1.0> | publish <wersja>"
---

# /release: nowa wersja projektu

`main` jest chroniony (nie pushujemy na niego), więc wydanie ma **dwie fazy**:

1. **`/release <wersja>`**: przygotowuje PR z numerem wersji i listą zmian.
2. **`/release publish <wersja>`**: po scaleniu tego PR tworzy tag i stronę wydania na GitHubie.

Wersje według SemVer (`MAJOR.MINOR.PATCH`):
- poprawka błędu → PATCH (1.0.1)
- nowa funkcja zgodna wstecz → MINOR (1.1.0)
- zmiana łamiąca API (inne pola, adresy, kody odpowiedzi) → MAJOR (2.0.0)

Jeśli użytkownik nie poda wersji: zaproponuj ją na podstawie zmian i poczekaj na zgodę.

## Faza 1: `/release <wersja>`

1. Sprawdź stan:
   - `git status` musi być czysty, a gałąź to `main` po `git pull`.
   - `gh pr list --state open` nie może mieć PR-ów, które mają wejść do tego wydania. Jeśli są, zapytaj, czy czekamy.
   - Tag `v<wersja>` nie może istnieć **na GitHubie**: `git ls-remote --tags origin v<wersja>` musi zwrócić pusto (samo `git tag -l` widzi tylko tagi lokalne).
2. Testy: `dotnet test ExpenseSplitter.slnx` (wymaga Dockera). Gdy któryś nie przechodzi, przerwij.
3. Zbierz zmiany od ostatniego tagu (`git fetch --tags`, potem `git describe --tags --abbrev=0`; brak tagu = cała historia).
   Numery PR-ów bierz **tylko** z `git log <ostatni-tag>..HEAD --merges --pretty="%s"` („Merge pull request #N”), a tytuły z `gh pr view <N> --json title`.
   Nie używaj `gh pr list --search merged:>=<data>`: domyślnie zwraca tylko 30 PR-ów, a porównanie po samej dacie powtarza PR-y z dnia ostatniego tagu.
4. Utwórz branch `chore/release-<wersja>` i zmień:
   - `Directory.Build.props`: `<Version><wersja></Version>`.
   - `CHANGELOG.md`: nowa sekcja **na górze** (format [Keep a Changelog](https://keepachangelog.com/pl/1.1.0/)):
     ```
     ## [<wersja>] - <RRRR-MM-DD>
     ### Dodane / Zmienione / Naprawione / Usunięte / Bezpieczeństwo
     - zdanie po polsku, zrozumiałe dla użytkownika API, z numerem PR (#12)
     ```
     Pomijaj zmiany niewidoczne dla użytkownika (refaktoryzacje, testy), chyba że są ważne. Na dole pliku zaktualizuj link `[<wersja>]: https://github.com/<owner>/<repo>/releases/tag/v<wersja>`.
5. `dotnet build`, commit `chore: release <wersja>`, push brancha, `gh pr create` z treścią sekcji CHANGELOG.
6. Uruchom `/code-review` i `/security-review` na tym PR (wymóg z CLAUDE.md), popraw znalezione błędy. Dopiero potem powiedz użytkownikowi: „scal PR, potem wpisz `/release publish <wersja>`”. **Nie scalaj sam** (zabronione w `settings.json`).

## Faza 2: `/release publish <wersja>`

1. `git switch main && git pull && git fetch --tags`. Sprawdź PR wydania: `gh pr view chore/release-<wersja> --json state,mergeCommit,headRefOid`.
   - `state` musi być `MERGED`. Jeśli nie, przerwij.
   - Ostatni commit brancha (`headRefOid`) musi być w PR przed scaleniem, czyli nie może być „spóźnionych” poprawek poza PR. Działa też przy squash merge, bo sprawdzamy stan PR, a nie przodków.
2. Commit do otagowania = **`mergeCommit` tego PR**, nie „aktualny `main`”. Jeśli po nim w `main` są inne commity, i tak tagujemy `mergeCommit`, żeby tag zawierał dokładnie to, co opisuje CHANGELOG.
   Sprawdź na nim: `git show <mergeCommit>:Directory.Build.props` ma `<Version><wersja></Version>`, a `git show <mergeCommit>:CHANGELOG.md` ma sekcję `[<wersja>]`.
3. Tag z adnotacją: `git tag -a v<wersja> <mergeCommit> -m "v<wersja>"`, potem `git push origin v<wersja>`. Wypychamy **tylko tag**, nigdy `main`.
4. Notatki wydania = sekcja `[<wersja>]` z `CHANGELOG.md` zapisana do pliku tymczasowego:
   `gh release create v<wersja> --title "v<wersja>" --notes-file <plik> --verify-tag`
   (dla 0.x dodaj `--prerelease`).
5. Pokaż link do wydania.

## Czego nie robić
- Nie przesuwaj ani nie usuwaj istniejącego tagu. Błąd w wydaniu naprawia się nową wersją PATCH.
- Nie wydawaj z brancha innego niż `main`.
- Nie dopisuj zmian do CHANGELOG, których nie ma w `main`.

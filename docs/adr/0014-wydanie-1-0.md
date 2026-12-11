# ADR-0014: Wydanie 1.0 i komenda /release

- **Data:** 2026-12-11
- **Status:** Zaakceptowana

## Kontekst
Cała aplikacja działa (kroki 1–7). Zostało wydanie wersji 1.0 i komenda `/release` (wymaganie projektu).

## Decyzja 19: co dokończyć przed 1.0
1. Automatyczne testy na GitHubie przy każdym PR.
2. „Opuść grupę”.
3. Limit prób logowania.
4. **Nic. Wydajemy, a braki opisujemy w README jako „Znane ograniczenia”.** ← **wybrane** (priorytet: szybkie wydanie)

## Decyzja 20: co robi `/release`
1. Tylko tag w gicie.
2. **Tag + `CHANGELOG.md` + strona wydania na GitHubie.** ← **wybrane**
3. Jak 2 + obraz Dockera w rejestrze GitHuba.

## Konsekwencje
- `.claude/skills/release/SKILL.md`, dwie fazy, bo `main` jest chroniony:
  - `/release <wersja>` robi branch, numer wersji w `Directory.Build.props`, wpis w `CHANGELOG.md` i PR;
  - po scaleniu `/release publish <wersja>` robi tag `v<wersja>` i `gh release create` z notatkami z CHANGELOG.
- Wersje według SemVer. Tagów się nie przesuwa; błąd naprawia nowa wersja PATCH.
- Opcje 19.1–19.3 i obraz Dockera (20.3) są kandydatami na wersje 1.x.

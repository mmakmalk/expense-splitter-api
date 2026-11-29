# ADR-0007: Błędy w formacie ProblemDetails (RFC 9457)

- **Data:** 2026-11-29
- **Status:** Zaakceptowana

## Kontekst
API zaczyna przyjmować dane od ludzi (rejestracja, logowanie). Każdy błąd (złe dane, zajęty e-mail, brak dostępu, awaria) musi mieć jeden, przewidywalny kształt.

## Opcje
1. **ProblemDetails (RFC 9457)**, czyli standard wbudowany w ASP.NET Core: `{ "type", "title", "status", "detail", "traceId" }`, a przy walidacji dodatkowo `errors`. Znany klientom i narzędziom.
2. **Własny format.** Pełna swoboda, ale każdy klient musi się go uczyć, a framework i tak zwraca własne błędy (np. 401), więc formaty by się mieszały.

## Decyzja
**ProblemDetails.**

## Konsekwencje
- `Program.cs`: `AddProblemDetails()`, `UseExceptionHandler()` (nieoczekiwany wyjątek → 500 bez szczegółów) i `UseStatusCodePages()` (puste 401/404 też dostają treść ProblemDetails).
- Endpointy zwracają błędy przez `TypedResults.Problem(detail, statusCode, title)`. `title` to krótka, stała nazwa błędu, a `detail` to zdanie dla człowieka.
- `compose.yaml` domyślnie ustawia `ASPNETCORE_ENVIRONMENT=Production`, bo w trybie Development błąd 500 pokazywałby szczegóły kodu.

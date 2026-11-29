# ADR-0009: Logowanie: krótki access token (JWT) + refresh token

- **Data:** 2026-11-29
- **Status:** Zaakceptowana (część 1 w PR „auth-jwt”, część 2, czyli refresh tokeny, w następnym PR)

## Kontekst
Użytkownicy muszą się logować, a API musi wiedzieć, kto pyta. Po zalogowaniu klient dostaje „bilet” (access token, JWT) i wysyła go w nagłówku `Authorization: Bearer ...`.

## Opcje
1. **Sam JWT na 60 min.** Najprościej, ale co godzinę trzeba się logować od nowa, a skradzionego tokenu nie da się unieważnić.
2. **JWT na 15 min + refresh token na 7 dni**, zapisany w bazie i wymieniany przy każdym użyciu (rotacja). Wygodne i bezpieczne: wylogowanie naprawdę odbiera dostęp. Kosztem jest więcej kodu.
3. **Gotowe endpointy ASP.NET Core Identity** (`MapIdentityApi`). Mało pisania, ale mało nauki i własny format tokenów zamiast JWT.

## Decyzja
**Opcja 2.**

## Konsekwencje
### Część 1 (ten PR)
- `POST /auth/register` → 201. Zajęty e-mail → 409.
- `POST /auth/login` → `{ accessToken, accessTokenExpiresAt }`. Zły e-mail i złe hasło dają **identyczne** 401, a nieznany e-mail i tak przechodzi przez sprawdzanie hasła (te same kroki, więc też podobny czas), żeby nie zdradzać, czyje konto istnieje.
- `GET /auth/me` wymaga tokenu (`RequireAuthorization()`).
- Hasła: PBKDF2 z solą (`PasswordHasher` z ASP.NET Core Identity). Przy logowaniu stary hash jest automatycznie zastępowany mocniejszym.
- JWT: HMAC-SHA256, klucz ≥ 32 znaki z konfiguracji (`Jwt:SigningKey`). W Dockerze pochodzi z `.env`, przy `dotnet run` z user-secrets, w testach jest losowy. Bez klucza aplikacja nie wystartuje.
- Akceptujemy tylko HS256 (blokada `alg: none`). Sprawdzamy issuer, audience i ważność, z tolerancją 30 s zamiast domyślnych 5 minut.
- Czas zawsze z `TimeProvider`, więc testy mogą „przesunąć zegar” i sprawdzić wygasanie.
### Część 2 (następny PR)
- Refresh token: losowy, 7 dni. W bazie trzymamy tylko jego hash. Każde użycie daje nowy token, a stary przestaje działać (rotacja). Użycie starego tokenu drugi raz oznacza kradzież i unieważnia całą „rodzinę” tokenów.
- `POST /auth/refresh`, `POST /auth/logout`.

### Świadomy kompromis: rejestracja zdradza, czy e-mail ma konto
`POST /auth/register` odpowiada 409 „Email already registered”, więc ktoś może sprawdzić, czy dany e-mail ma konto. Ukrycie tego wymagałoby odpowiadania „sprawdź skrzynkę” i wysyłania maili, a tego w projekcie nie ma. Przyjmujemy to, tak jak większość aplikacji. Logowanie tego nie zdradza.

### Czego (jeszcze) nie ma
- Limitu prób logowania (rate limiting): ktoś może zgadywać hasła bez ograniczeń. Do rozważenia przed wydaniem.

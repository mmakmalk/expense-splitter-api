# ADR-0009: Logowanie: krótki access token (JWT) + refresh token

- **Data:** 2026-11-29
- **Status:** Zaakceptowana. Wdrożona: część 1 w PR #5, część 2 (refresh tokeny) w PR „auth-refresh”.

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
### Część 2: refresh tokeny
- Login zwraca też `refreshToken` (32 losowe bajty) i jego datę ważności. W bazie (`refresh_tokens`) trzymamy tylko **SHA-256** tokenu: przy losowym tokenie to wystarczy, bo nie ma czego zgadywać.
- `POST /auth/refresh` → nowa para tokenów. Stary refresh token zostaje unieważniony (**rotacja**). Każda wymiana daje nowe 7 dni (okno przesuwne): kto korzysta z aplikacji co tydzień, nie musi się logować.
- **Wykrywanie kradzieży:** każdy login zaczyna „rodzinę” tokenów. Użycie już wymienionego tokenu unieważnia całą rodzinę, więc złodziej i prawdziwy użytkownik muszą się zalogować od nowa. Inne logowania (np. telefon i laptop) to osobne rodziny i nie są ruszane.
- **Zapytania w tej samej chwili:** refresh i logout najpierw blokują wszystkie wiersze rodziny (`SELECT ... FOR UPDATE` w transakcji). Operacje na jednej rodzinie wykonują się więc zawsze po kolei:
  - dwie wymiany tego samego tokenu naraz: pierwsza wygrywa, druga czeka, widzi token unieważniony i traktuje to jako kradzież, czyli unieważnia całą rodzinę, łącznie z tokenem przed chwilą wydanym zwycięzcy;
  - logout w trakcie refresh: logout czeka, a potem unieważnia także właśnie wydany token.
  - `xmin` (wersja wiersza) zostaje jako dodatkowe zabezpieczenie.
- **Świadomy kompromis:** klient, który zgubił odpowiedź (zerwane połączenie) i ponawia refresh tym samym tokenem, wygląda dokładnie jak złodziej, więc ta sesja zostaje wylogowana. Tak samo dwie karty przeglądarki odświeżające w tej samej chwili. Bezpieczniej wylogować za dużo niż zostawić złodzieja. Gdyby to przeszkadzało, można dodać kilkusekundowe „okno łaski”.
- `POST /auth/logout` unieważnia rodzinę tokenu i zawsze zwraca 204. **Access token działa jeszcze do wygaśnięcia (max 15 min).** To cena biletów bez stanu (JWT): serwer ich nie pamięta, więc nie może ich „odwołać”.
- Nieznany, przeterminowany i unieważniony token dają tę samą odpowiedź 401.
- Usunięcie użytkownika usuwa jego tokeny (kaskada).
- Stare, przeterminowane wiersze zostają w bazie (sprzątanie można dodać później).

### Świadomy kompromis: rejestracja zdradza, czy e-mail ma konto
`POST /auth/register` odpowiada 409 „Email already registered”, więc ktoś może sprawdzić, czy dany e-mail ma konto. Ukrycie tego wymagałoby odpowiadania „sprawdź skrzynkę” i wysyłania maili, a tego w projekcie nie ma. Przyjmujemy to, tak jak większość aplikacji. Logowanie tego nie zdradza.

### Czego (jeszcze) nie ma
- Limitu prób logowania (rate limiting): ktoś może zgadywać hasła bez ograniczeń. Do rozważenia przed wydaniem.

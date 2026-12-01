# Shop.Web

Front-end sklepu – Blazor Web App (render mode Interactive Server). Na razie: logowanie przez IdentityService
i panel administratora. Część dla klientów (katalog, koszyk, konto) jest do zrobienia.

## Uruchomienie

Przez Aspire z katalogu głównego (`dotnet run --project Aspire/Shop.AppHost`) – adresy IdentityService i Shop API
podaje service discovery. Bez Aspire uruchom oba serwisy (`https://localhost:7001`, `https://localhost:7002`), potem:

```bash
dotnet run --project Web/Shop.Web --launch-profile https
```

Aplikacja: `https://localhost:7100`, panel: `/admin` (konto `admin@shop.local` / `Admin123!`).

## Logowanie i tokeny

- Formularz logowania (statyczne SSR) wysyła dane do IdentityService po stronie serwera, razem z IP i User-Agentem
  przeglądarki (`X-Forwarded-For`), żeby rate limiting i lista sesji w IdentityService dotyczyły użytkownika, a nie Shop.Web.
  Obsługiwany jest drugi krok 2FA.
- Przeglądarka dostaje tylko cookie `shop.auth` (HttpOnly) z claimami z tokenu, w tym `sid`. Access i refresh token
  zostają na serwerze w `TokenStore`, kluczem jest `sid`.
- `AccessTokenProvider` odświeża access token na minutę przed wygaśnięciem, jeden refresh na sesję naraz – IdentityService
  traktuje ponowne użycie refresh tokenu jako kradzież i wylogowuje wszystkie sesje.
- Wylogowanie (`POST /account/logout`) unieważnia sesję w IdentityService.
- `TokenStore` trzyma dane w pamięci procesu: po restarcie Shop.Web trzeba zalogować się ponownie, a przy kilku
  instancjach potrzebny będzie wspólny magazyn (np. Redis).

## Panel administratora

Strony w `Components/Pages/Admin` – cały folder wymaga roli `Admin` (`_Imports.razor`); Shop API sprawdza rolę niezależnie.

| Adres | Co robi |
|---|---|
| `/admin` | pulpit: nowe i opłacone zamówienia, liczba produktów i kategorii, ostatnie zamówienia |
| `/admin/categories`, `/new`, `/{id}` | lista, dodawanie, edycja, usuwanie kategorii |
| `/admin/products`, `/new`, `/{id}` | wyszukiwanie, filtr kategorii, sortowanie, stronicowanie; dodawanie, edycja, ukrywanie, usuwanie |
| `/admin/orders?status=` | zamówienia z filtrem statusu |
| `/admin/orders/{id}` | szczegóły, adres dostawy, pozycje i zmiana statusu (tylko dozwolone przejścia) |

Walidacja formularzy: atrybuty DataAnnotations po stronie klienta (`Api/ShopApiModels.cs`) plus błędy pól zwrócone
przez Shop API, które `ServerValidation` pokazuje przy właściwych polach.

# Shop.Web

Front-end sklepu dla klientów – Blazor Web App (.NET 10, `https://localhost:7100`).
Panel administratora został wydzielony do osobnego projektu `Web/Shop.Admin` (`https://localhost:7200`).

## Uruchomienie

Przez Aspire z katalogu głównego (`dotnet run --project Aspire/Shop.AppHost`) – adresy IdentityService i Shop API
podaje service discovery. Bez Aspire uruchom oba serwisy (`https://localhost:7001`, `https://localhost:7002`), potem:

```bash
dotnet run --project Web/Shop.Web --launch-profile https
```

## Funkcje klienta

- Katalog (`/`, `/produkty`, `/kategoria/{slug}`, `/produkt/{id}`): statyczne SSR ze streamingiem, wyszukiwarka, filtry i sortowanie w URL.
- Ulubione (`/ulubione`) oraz koszyk (`/koszyk`) w `localStorage` (przechowują tylko ID produktów, ilości i kody; ceny i dostępność zawsze z API).
- Składanie zamówienia (`/zamowienie` z podpowiedzią adresu i `Idempotency-Key`) oraz potwierdzenie (`/zamowienie/potwierdzenie/{id}`).
- Konto i RODO: rejestracja, aktywacja e-mail, reset hasła, historia zamówień z anulowaniem (`/moje-zamowienia`), 2FA, sesje, zgody, eksport JSON i usunięcie konta (`/settings`).

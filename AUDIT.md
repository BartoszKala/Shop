# Audyt: bezpieczeństwo, DDD, SOLID

Stan na 2026-11-13, gałąź `feature/shop-service` (IdentityService, ShopService, Shop.Web – panel admina).
Audyt objął przegląd kodu; nic nie było uruchamiane ani testowane penetracyjnie.

Priorytety: **P1** – naprawić przed udostępnieniem części klienckiej, **P2** – przed produkcją, **P3** – warto.

## Podsumowanie

Fundament jest solidny: JWT RS256 z JWKS (bez współdzielonego sekretu), refresh tokeny z wykrywaniem ponownego
użycia, blokada konta po 5 próbach, wymagane potwierdzenie e-maila, sprawdzanie haseł w HIBP, tokeny trzymane po
stronie serwera (przeglądarka ma tylko cookie `HttpOnly` + `Secure`), outbox, idempotentne składanie zamówień,
token współbieżności na produkcie, testy architektury warstw. Kontrola dostępu do zamówień klienta
(`OrderService.GetMineAsync`) sprawdza właściciela – brak IDOR.

Najważniejsze problemy:

1. **Limit zapytań w IdentityService obejmuje odświeżanie tokenów wszystkich użytkowników jednym kubełkiem** (S1).
2. **Edycja produktu w panelu nadpisuje stan magazynowy** – zamówienia złożone w trakcie edycji „znikają” z magazynu,
   co prowadzi do sprzedaży towaru, którego nie ma (S2 / D3).
3. `TokenStore` rośnie bez końca, brak nagłówków bezpieczeństwa, brak limitów w Shop API (S3–S5).
4. W DDD: `Order` modyfikuje agregat `Product`, a `Product.Update` to jedna metoda „zmień wszystko” (D1–D3).

---

## Bezpieczeństwo

### S1. Odświeżanie tokenów dzieli jeden limit 10/min dla całego sklepu – **P1, naprawione**

> **Stan (2026-11-13):** `refresh` i `logout` mają osobną politykę `token` (domyślnie 60/min na IP,
> `RateLimiting:Token*`). Shop.Web zapamiętuje IP i User-Agent przeglądarki przy logowaniu i przekazuje je przy
> odświeżaniu i wylogowaniu; sam też obsługuje `X-Forwarded-For` od swojego reverse proxy. `KnownProxies` dopisane do
> listy kontrolnej IdentityService. **Do zrobienia:** limit logowania także po e-mailu (wymaga odczytu treści
> żądania – na razie chroni blokada konta po 5 próbach) i uwierzytelnienie Shop.Web wobec IdentityService.

`AuthController` ma `[EnableRateLimiting(Auth)]` na całej klasie, więc limit obejmuje też `refresh` i `logout`.
Partycja to `RemoteIpAddress` ([Program.cs:74](IdentityService/src/IdentityService.Api/Program.cs:74)). Shop.Web
przekazuje `X-Forwarded-For` tylko przy logowaniu – `RefreshAsync` i `LogoutAsync` wysyłają `client: null`
([IdentityApiClient.cs:24](Web/Shop.Web/Auth/IdentityApiClient.cs:24)). Wszystkie odświeżenia wszystkich
użytkowników trafiają więc do kubełka z adresem Shop.Web.

Skutek: przy ponad 10 aktywnych sesjach na minutę IdentityService zwraca 429, `AccessTokenProvider` rzuca
`HttpRequestException`, a użytkownicy widzą „Serwis chwilowo niedostępny”. Atakujący może też celowo wyczerpać limit
logowania dla wszystkich, jeśli w produkcji `ForwardedHeaders:KnownProxies` nie zawiera adresu Shop.Web (domyślnie
lista jest pusta – lokalnie działa tylko dlatego, że loopback jest zaufany).

Naprawa:
- osobna, łagodniejsza polityka dla `refresh`/`logout` (partycja po skrócie refresh tokenu lub `sid`, nie po IP);
- dla logowania partycja po IP **i** po e-mailu (blokada konta już jest, limit per IP chroni przed password sprayingiem);
- wpisać adres Shop.Web do `KnownProxies`/`KnownNetworks` w konfiguracji produkcyjnej i dodać to do listy kontrolnej
  wdrożenia; rozważyć uwierzytelnienie Shop.Web wobec IdentityService (np. nagłówek z sekretem albo mTLS), żeby nikt
  inny nie mógł podszywać się pod proxy.

### S2. Utracona aktualizacja stanu magazynowego – **P1, naprawione** (integralność danych)

> **Stan (2026-11-13):** `PUT /api/admin/products/{id}` nie przyjmuje już stanu magazynowego; stan zmienia
> `POST /api/admin/products/{id}/stock-adjustments` z różnicą (`{"delta": 10}`). W panelu edycja pokazuje stan
> tylko do odczytu, a obok jest formularz korekty. Zrezygnowałem z `If-Match` przy edycji danych: wersja `xmin`
> zmienia się przy każdym zamówieniu, więc administrator popularnego produktu dostawałby ciągłe konflikty. Ochrona
> przed nadpisaniem zmian innego administratora wymaga osobnego numeru wersji danych katalogowych (P3).

`ProductForm` zawiera stan magazynowy, a `Product.Update` ustawia go bezwzględnie
([Product.cs:75](ShopService/src/ShopService.Domain/Entities/Product.cs:75)). Token współbieżności (`xmin`) nie jest
przesyłany do przeglądarki, więc nie chroni przed tym scenariuszem:

1. admin otwiera edycję – stan 10,
2. klient kupuje 3 sztuki – stan 7,
3. admin poprawia literówkę w nazwie i zapisuje – stan znów 10.

Sklep sprzeda 3 sztuki, których nie ma. Naprawa w D3 (osobna operacja korekty stanu + `ETag`/`If-Match` dla edycji).

### S3. `TokenStore` bez wygasania – **P2**

[TokenStore.cs:13](Web/Shop.Web/Auth/TokenStore.cs:13) usuwa sesję tylko przy wylogowaniu albo odrzuconym refreshu.
Sesje porzucone (zamknięta karta, wygasły refresh token) zostają w pamięci na zawsze – powolny wyciek pamięci,
a każde logowanie zwiększa słownik. Naprawa: `IDistributedCache`/Redis z wygasaniem równym `RefreshTokenExpiresAt`
(jest już w ROADMAP), a do tego czasu okresowe sprzątanie wygasłych wpisów.

### S4. Brak nagłówków bezpieczeństwa w Shop.Web – **P2**

Brak `Content-Security-Policy`, `X-Frame-Options`/`frame-ancestors` (panel admina można osadzić w ramce –
clickjacking), `Referrer-Policy`, `X-Content-Type-Options`, `Permissions-Policy`. Proponowany zestaw startowy dla
Blazor Server: `default-src 'self'; img-src 'self' https: data:; style-src 'self'; script-src 'self';
connect-src 'self' wss:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'`. Inline `onclick` w
[NavMenu.razor](Web/Shop.Web/Components/Layout/NavMenu.razor) trzeba wtedy przenieść do pliku JS.

### S5. Shop API bez limitów i z kosztownym wyszukiwaniem – **P2**

- Publiczne `/api/products` wykonuje `ILIKE '%…%'` na nazwie i opisie – pełny skan tabeli przy każdym zapytaniu.
  Indeks na `Name` nie pomaga przy wzorcu z `%` na początku. Naprawa: `pg_trgm` + indeks GIN (albo full-text search
  z polskim słownikiem) i rate limiting na endpointach anonimowych.
- `PageRequest.Page` ma zakres do `int.MaxValue`, a `Skip = (Page - 1) * PageSize` przepełnia `int`
  ([CommonContracts.cs:15](ShopService/src/ShopService.Application/Contracts/CommonContracts.cs:15)) – ujemny OFFSET
  kończy się błędem 500. To samo jest w IdentityService. Naprawa: ograniczyć `Page` (np. do 10 000) albo liczyć w `long`.

### S6. Niezgodność z RODO po usunięciu konta – **P2**

IdentityService publikuje `user.deleted`, ale ShopService go nie konsumuje: imię, adres, telefon i e-mail zostają
w zamówieniach (jest w ROADMAP). Dodatkowo ShopService nie sprząta outboxu (IdentityService ma `RetentionCleanupService`)
– w `OutboxMessages.Payload` zostają na zawsze e-maile klientów.

### S7. Klucze Data Protection w pamięci – **P2**

Bez trwałego magazynu kluczy restart lub druga instancja unieważnia cookie i tokeny antiforgery (jest w ROADMAP).

### S8. Drobniejsze – **P3**

- **Wylogowanie z `returnUrl`** ([Program.cs:72](Web/Shop.Web/Program.cs:72)): `\evil.com` nie da open redirectu
  (`LocalRedirect` rzuci wyjątek), ale skończy się błędem 500. Użyć tej samej funkcji co `SafeReturnUrl` w logowaniu.
- **Role w cookie to kopia z chwili logowania** – odebranie roli Admin nie ukrywa panelu do czasu wygaśnięcia sesji.
  Shop API sprawdza rolę w tokenie, więc dane są chronione, ale warto odświeżać principal po refreshu tokenu.
- **`ImageUrl`** akceptuje `http://` i `ftp://` (atrybut `[Url]`) z dowolnego hosta – mieszana treść i ujawnianie IP
  klientów obcym serwerom. Wymagać `https` (docelowo upload, jest w ROADMAP). Walidacja schematu powinna być też w
  domenie, nie tylko w DTO.
- **`AllowedHosts: "*"`** w produkcyjnych `appsettings.json` – ustawić konkretne domeny.
- **Access token po wylogowaniu** działa jeszcze do 15 minut (Shop API nie sprawdza unieważnionej sesji). Akceptowalne
  przy krótkim czasie życia – warto to opisać jako świadomą decyzję.
- **Łańcuch dostaw:** obraz `axllent/mailpit:latest` bez wersji
  ([AppHost.cs:15](Aspire/Shop.AppHost/AppHost.cs:15)); akcje w CI bez przypięcia do SHA i bez bloku `permissions:`;
  brak Dependabota/CodeQL. Audyt pakietów NuGet jest włączony – dobrze.
- **Konta seed** (`admin@shop.local` / `Admin123!`) są tylko w `appsettings.Development.json` – w porządku, ale
  inicjalizator nie sprawdza środowiska; zabezpieczyć warunkiem `IsDevelopment()`, żeby przypadkowa konfiguracja nie
  założyła admina ze znanym hasłem w produkcji.

---

## DDD

Mocne strony: `Order` pilnuje swoich niezmienników (tabela dozwolonych przejść, limity pozycji, kopia ceny i nazwy
z chwili zakupu), zdarzenia domenowe rozsyłane w tej samej transakcji, `Money` jako value object, silnie typowane
identyfikatory, `Result` zamiast wyjątków dla błędów biznesowych, prywatne settery i fabryki.

### D1. `Order.Place` zmienia inny agregat – **P2**

[Order.cs:128](ShopService/src/ShopService.Domain/Entities/Order.cs:128) zdejmuje towar z `Product`, a
`OrderLine` niesie całą encję `Product`. Agregat `Order` zna więc wnętrze `Product` i zmienia jego stan. Do tego
mechanizm jest niesymetryczny: anulowanie zwraca towar przez zdarzenie `OrderCancelled`, a złożenie zamówienia –
bezpośrednio. Wynik `RemoveFromStock` jest ignorowany (bezpieczne tylko dzięki wcześniejszej pętli sprawdzającej).

Propozycja: `OrderLine` jako snapshot (`ProductId`, nazwa, cena) bez encji; rezerwacja towaru w serwisie domenowym
(`StockAllocator`) albo w handlerze `OrderPlaced` – tak samo jak zwrot przy anulowaniu. Jedna transakcja może zostać
(świadomy wybór dla spójności magazynu), ale granica agregatu będzie jawna.

### D2. Niespójne korzenie agregatów – **P3**

`Order` dziedziczy po `AggregateRoot`, `Product` i `Category` – nie. `UnitOfWork` zbiera zdarzenia tylko z
`AggregateRoot`, więc produkt nie może zgłosić np. `StockDepleted` (przydatne dla „brakujących produktów na
pulpicie” z ROADMAP) ani `PriceChanged`.

### D3. `Product.Update` – jedna metoda na wszystko – **P1, naprawione** (razem z S2)

> **Stan (2026-11-13):** `Product` ma `UpdateDetails`, `ChangePrice`, `MoveToCategory`, `Activate`/`Deactivate`
> i `AdjustStock(delta)`; `Create` przyjmuje stan początkowy. Powód korekty (dostawa, inwentaryzacja) nie jest
> jeszcze zapisywany – to dobry kandydat na zdarzenie domenowe `StockAdjusted` i historię zmian (razem z D2).

Osiem parametrów i brak intencji: zmiana ceny, korekta magazynu i ukrycie produktu to różne operacje biznesowe.
Propozycja: `Rename/Describe`, `ChangePrice`, `MoveToCategory`, `Activate/Deactivate`, `AdjustStock(delta, reason)`.
Edycja danych katalogowych nie dotyka stanu; korekta stanu to osobny endpoint z różnicą (np. `+5`, „dostawa”), a
pełna edycja przesyła `Version` w `If-Match`.

### D4. Prymitywy zamiast value objectów – **P3**

`CustomerEmail`, telefon i kod pocztowy to `string`; `ShippingAddress` ma stałe długości, ale walidacja jest tylko
w atrybutach DTO ([OrderContracts.cs:16](ShopService/src/ShopService.Application/Contracts/OrderContracts.cs:16)) –
domena przyjmie pusty adres. Propozycja: `ShippingAddress.Create(...)` zwracające `Result`, `Email` jako value object.

### D5. Domena wycieka do kontraktu API – **P3**

`OrderResponse` zwraca domenowy `ShippingAddress`
([OrderContracts.cs:70](ShopService/src/ShopService.Application/Contracts/OrderContracts.cs:70)), a enumy statusów
i identyfikatory są wspólne dla domeny i API. Zmiana nazwy pola w domenie zmieni publiczny JSON. Propozycja: DTO
`ShippingAddressResponse`.

### D6. `ErrorType.Unauthorized/Forbidden` w domenie – **P3**

To pojęcia HTTP/aplikacji; domena potrzebuje tylko Validation/NotFound/Conflict. Można przenieść do warstwy aplikacji.

---

## SOLID

### O1. Repozytoria zwracają modele odczytu (SRP/ISP) – **P3**

`ICategoryRepository.GetAllAsync` zwraca `CategoryResponse`, `IProductRepository.SearchAsync` – `PagedResponse<…>`
([Abstractions.cs:39](ShopService/src/ShopService.Application/Abstractions/Abstractions.cs:39)). Repozytorium
agregatu miesza zapis z projekcjami dla UI. Propozycja: lekki podział CQRS – `IProductRepository` (Find/Add/Remove)
i `IProductQueries`/`ICatalogReadModel` (Search/Get jako DTO). Zmiana jest mechaniczna i ułatwi część kliencką
(np. cache katalogu).

### O2. `OrderService` obsługuje klienta i administratora (SRP/ISP) – **P3**

Operacje admina zależą od `ICurrentUser`, którego nie używają, a serwis będzie rósł (anulowanie przez klienta,
historia statusów). Propozycja: `CustomerOrderService` i `OrderAdministrationService`.

### O3. `ShopApiClient` w Shop.Web stanie się klasą-bogiem (SRP/ISP) – **P2, przed częścią kliencką**

Obecnie ma metody admina; ROADMAP dodaje katalog publiczny, koszyk i zamówienia klienta. Propozycja przed rozpoczęciem
frontu: wspólny `ApiTransport` (token, błędy, JSON) + osobne klienty `CatalogApi`, `CustomerOrdersApi`,
`AdminCatalogApi`, `AdminOrdersApi`, `AccountApi`. Strony wstrzykują tylko to, czego potrzebują. Publiczny katalog nie
powinien wymagać tokenu – dziś `SendRawAsync` zwraca „sesja wygasła”, gdy użytkownik nie jest zalogowany.

### O4. Mapowanie akcji statusu w kliencie (OCP) – **P3**

`ChangeOrderStatusAsync` mapuje status na URL `switch`em; dodanie statusu wymaga zmian w kilku miejscach. Można
zwracać z API listę dozwolonych akcji (`AllowedNextStatuses` już jest) razem z ich nazwami.

### Co jest w porządku

Zależności skierowane do domeny (DIP) i sprawdzane testami architektury; `TimeProvider` zamiast `DateTime.Now`;
handlery zdarzeń jako małe klasy (OCP – nowa reakcja na zdarzenie nie zmienia `Order`); `IIntegrationEventSender`
z dwiema implementacjami (RabbitMQ / logowanie).

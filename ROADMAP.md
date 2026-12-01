# Co jeszcze wypada dodać

Stan na 2026-11-13. Gotowe: IdentityService, wstępna wersja ShopService (Shop API), panel administratora w Shop.Web.
Wyniki przeglądu bezpieczeństwa, DDD i SOLID: [AUDIT.md](AUDIT.md) – oznaczenia S1, D3, O3 itd. odnoszą się do niego.

## 1. Najpierw – weryfikacja i porządki

- [ ] Uruchomić całość przez Aspire (wymaga Docker Desktop) i przejść scenariusz: logowanie admina → dodanie
      kategorii i produktu → złożenie zamówienia → zmiana statusu
- [ ] Sprawdzić, czy Shop API akceptuje tokeny z IdentityService (`Jwt:Authority` = `Jwt:Issuer`)
- [ ] Zacommitować ShopService i Shop.Web
- [ ] Zaufać certyfikatowi deweloperskiemu (`dotnet dev-certs https --trust`) – bez tego przeglądarka blokuje HTTPS

## 2. Poprawki z audytu – przed częścią kliencką

- [x] **S1** Osobny limit dla `refresh`/`logout` w IdentityService; Shop.Web przekazuje IP przeglądarki także przy
      odświeżaniu i wylogowaniu; `KnownProxies` na liście kontrolnej
- [ ] **S1 (dalej)** Limit logowania także po e-mailu; uwierzytelnienie Shop.Web wobec IdentityService
- [x] **S2 + D3** `Product.Update` rozbite na operacje (dane katalogowe, cena, aktywność, kategoria); stan zmienia
      tylko korekta o różnicę (`POST /api/admin/products/{id}/stock-adjustments`)
- [ ] **O3** Podzielić `ShopApiClient` na wspólny transport i klienty per obszar; zapytania do publicznego katalogu
      bez tokenu
- [ ] **S5** Ograniczyć `Page` w `PageRequest` (przepełnienie `Skip` → 500) w obu serwisach
- [ ] **S8** Wylogowanie: ta sama walidacja `returnUrl` co przy logowaniu; seed użytkowników tylko w Development

## 3. Shop.Web – część dla klientów

Założenia dla całego frontu:

- katalog (strona główna, kategoria, produkt, wyszukiwarka) jako **statyczny SSR ze streamingiem** – szybkie pierwsze
  wyświetlenie, działające linki i SEO, bez obwodu SignalR dla każdego oglądającego;
- interaktywność (`InteractiveServer`) tylko tam, gdzie jest potrzebna: koszyk, składanie zamówienia, konto;
- stan listy (filtr, sortowanie, strona, fraza) zawsze w adresie URL – odświeżenie i „wstecz” wracają w to samo miejsce;
- osobny layout sklepu (nagłówek z wyszukiwarką, licznikiem koszyka i menu konta) i osobny layout panelu admina.

### Etap 3.1 – fundament

- [ ] `ShopLayout` i `AdminLayout`; nawigacja kategorii z `/api/categories` (cache w pamięci na kilka minut)
- [ ] Wspólne komponenty: `ProductCard`, `Price`, `StockBadge`, `ProductImage` (lazy loading, zastępczy obrazek),
      `EmptyState`, `LoadingPlaceholder`, `Breadcrumbs`
- [ ] Klienty API po podziale z etapu 2 (`CatalogApi`, `CustomerOrdersApi`, `AccountApi`)
- [ ] Strony błędów w stylu sklepu (404 produktu/kategorii, 503 przy niedostępnym API)

### Etap 3.2 – katalog

- [ ] Strona główna: kategorie, nowości, produkty polecane
- [ ] Lista produktów `/kategoria/{slug}` i `/szukaj?q=…`: filtr kategorii, sortowanie, stronicowanie, liczba wyników
- [ ] Strona produktu `/produkt/{id}/{slug}`: zdjęcie, opis, cena, dostępność, wybór ilości, „dodaj do koszyka”
- [ ] SEO: `<PageTitle>`, `meta description`, kanoniczny adres, dane strukturalne `Product` (JSON-LD), `sitemap.xml`
- [ ] Shop API: wyszukiwanie po `pg_trgm` lub full-text (S5) i filtr kategorii po slugu

### Etap 3.3 – koszyk

- [ ] `CartState` (zakres obwodu) z zapisem w `ProtectedLocalStorage`: dodawanie, zmiana ilości, usuwanie, licznik
      w nagłówku
- [ ] Koszyk trzyma tylko `ProductId` i ilość – nazwy, ceny i dostępność zawsze z API; przy wejściu do koszyka
      komunikat o zmianie ceny, braku towaru lub wycofanym produkcie
- [ ] Limity zgodne z API (najwyżej 50 pozycji, 1–99 sztuk)
- [ ] Koszyk gościa przenoszony po zalogowaniu

### Etap 3.4 – składanie zamówienia

- [ ] Wymagane logowanie z powrotem do koszyka (`returnUrl`)
- [ ] Formularz adresu z walidacją jak w API (kod `00-000`, telefon), podpowiedź z ostatniego zamówienia
- [ ] Podsumowanie z cenami z serwera; `Idempotency-Key` generowany przy otwarciu podsumowania i używany przy
      ponowieniu (podwójne kliknięcie, zerwane połączenie)
- [ ] Obsługa 409 (brak towaru, produkt niedostępny) – wskazanie pozycji i powrót do koszyka
- [ ] Strona potwierdzenia z numerem zamówienia; wyczyszczenie koszyka dopiero po sukcesie

### Etap 3.5 – konto klienta

- [ ] Rejestracja z akceptacją regulaminu i polityki prywatności, potwierdzenie e-maila, ponowna wysyłka linku
- [ ] Reset hasła (ścieżki zgodne z `Frontend:*Path` w IdentityService)
- [ ] Historia zamówień i szczegóły zamówienia; anulowanie zamówienia w statusie `New` (po dodaniu w API)
- [ ] Profil, zmiana e-maila i hasła
- [ ] 2FA: włączenie z kodem QR, kody zapasowe, logowanie kodem zapasowym
- [ ] RODO: podgląd i zmiana zgód, eksport danych, usunięcie konta
- [ ] Wszystkie wywołania IdentityService z formularzy przekazują IP i User-Agent (jak logowanie – S1)

### Etap 3.6 – jakość interfejsu

- [ ] Dostępność (WCAG 2.1 AA): etykiety, kontrast, obsługa klawiaturą, komunikaty błędów powiązane z polami
- [ ] Widok mobilny: menu, karta produktu, koszyk i formularz adresu
- [ ] Testy komponentów (bUnit): koszyk, formularz adresu, obsługa błędów API
- [ ] Testy end-to-end (Playwright): przeglądanie → koszyk → zamówienie → historia; logowanie z 2FA; panel admina
- [ ] Lighthouse w CI (wydajność, dostępność, SEO) dla strony głównej i produktu

## 4. Panel administratora – rozszerzenia

- [ ] Zarządzanie użytkownikami (role, blokada, wymuszenie resetu hasła) – API jest w IdentityService
      (`/api/admin/users`), brakuje stron
- [ ] Wyszukiwanie zamówień po e-mailu klienta lub numerze
- [ ] Szybka korekta stanu magazynowego z listy produktów (endpoint już jest, formularz na razie tylko w edycji produktu)
- [ ] Powód korekty stanu i historia zmian (zdarzenie `StockAdjusted`)
- [ ] Lista produktów z brakami w magazynie na pulpicie
- [ ] Zachowanie filtrów i strony w adresie URL (powrót do listy w tym samym miejscu)
- [ ] Ostrzeżenie przy edycji produktu zmienionego w międzyczasie przez innego administratora (osobna wersja danych
      katalogowych – `xmin` zmienia się przy każdym zamówieniu, więc nie nadaje się do `If-Match`)

## 5. ShopService (Shop API)

- [ ] Testy integracyjne na PostgreSQL w Testcontainers (wzorem IdentityService)
- [ ] Konsument zdarzeń z RabbitMQ (`identity.events`):
  - `user.deleted` → anonimizacja danych osobowych w zamówieniach (wymóg RODO – S6)
  - `user.email_changed` → aktualizacja e-maila w otwartych zamówieniach
- [ ] Sprzątanie przetworzonych wiadomości outboxu (jak `RetentionCleanupService` w IdentityService – S6)
- [ ] Anulowanie własnego zamówienia przez klienta (status `New`)
- [ ] Zdjęcia produktów – upload plików zamiast samego adresu URL; do tego czasu tylko `https` (S8)
- [ ] Historia zmian statusu zamówienia (kto i kiedy zmienił) – kolejny handler zdarzenia `OrderStatusChanged`
- [ ] Wyszukiwanie zamówień po e-mailu w `/api/admin/orders`
- [ ] Porządki DDD: `OrderLine` jako snapshot bez encji `Product` (D1), `Product`/`Category` jako `AggregateRoot` (D2),
      `ShippingAddress.Create` z walidacją w domenie (D4), osobne DTO adresu w odpowiedzi (D5)
- [ ] Porządki SOLID: repozytoria tylko dla agregatów, zapytania do odczytu osobno (O1); podział `OrderService` na
      klienta i administratora (O2)

## 6. Bezpieczeństwo i produkcja

- [ ] `TokenStore` w Shop.Web we wspólnym magazynie (Redis) z wygasaniem sesji – teraz restart wylogowuje
      wszystkich, kilka instancji nie współdzieli sesji, a porzucone sesje nigdy nie są usuwane (S3)
- [ ] Klucze Data Protection Shop.Web w trwałym magazynie (inaczej cookie przestaje działać po wdrożeniu – S7)
- [ ] Rate limiting na publicznych endpointach Shop API (S5)
- [ ] Nagłówki bezpieczeństwa w Shop.Web: CSP, `frame-ancestors 'none'`, HSTS, `Referrer-Policy`,
      `X-Content-Type-Options` (S4)
- [ ] `AllowedHosts` z konkretnymi domenami w konfiguracji produkcyjnej
- [ ] Łańcuch dostaw: przypięta wersja obrazu Mailpit, akcje CI przypięte do SHA, `permissions: contents: read`,
      Dependabot i CodeQL
- [ ] Lista kontrolna wdrożenia dla ShopService i Shop.Web (jak w README IdentityService), w tym `KnownProxies`

## 7. Opcjonalnie – poza założeniami

- [ ] Płatności online (teraz status `Paid` ustawia ręcznie administrator)
- [ ] E-mail z potwierdzeniem zamówienia i zmianą statusu (przez outbox, jak w IdentityService)
- [ ] Rezerwacja towaru w koszyku na określony czas
- [ ] Koszty dostawy i metody dostawy
- [ ] Kody rabatowe
- [ ] Lista życzeń i powiadomienie o ponownej dostępności produktu
- [ ] Opinie i oceny produktów (tylko od klientów, którzy kupili produkt)

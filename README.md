# SmartGarage

Informacioni sistem za digitalizaciju zakazivanja i upravljanja servisnim uslugama za motorna vozila.

**Student:** Salih Nurković, **IB220014**
**Predmet:** Razvoj softvera II — Fakultet informacijskih tehnologija, Univerzitet „Džemal Bijedić" u Mostaru

> **Status:** završeno. Gotovi buildovi i šifrovana konfiguracija nalaze se u GitHub Release-u, vidi [Gotovi buildovi](#gotovi-buildovi).

---

## Sadržaj

- [Arhitektura](#arhitektura)
- [Preduslovi](#preduslovi)
- [Konfiguracija](#konfiguracija)
- [Pokretanje kroz Docker](#pokretanje-kroz-docker)
- [Pokretanje iz Visual Studia](#pokretanje-iz-visual-studia)
- [Baza podataka](#baza-podataka)
- [Mobilna aplikacija](#mobilna-aplikacija)
- [Desktop aplikacija](#desktop-aplikacija)
- [Gotovi buildovi](#gotovi-buildovi)
- [Test korisnici](#test-korisnici)
- [Uloge](#uloge)
- [Stripe](#stripe)

---

## Arhitektura

Sistem čine četiri komponente: REST API, zaseban Worker mikroservis, mobilna i desktop Flutter aplikacija.

```
   Flutter Mobile (klijenti)          Flutter Windows (admin / zaposlenici)
              │                                      │
              └──────────── HTTP + SignalR ──────────┘
                                 │
                        SmartGarage.API
            Controller → Service → DbContext
                     │                    │
              RabbitMQ                SQL Server
                     │                    │
                SmartGarage.Worker ───────┘
            (e-mail, notifikacije, zakazani poslovi)
```

**Worker je zaseban projekat, zaseban Dockerfile, zaseban kontejner i zaseban proces.**
Nije `BackgroundService` unutar API-ja, što upute (sekcija 3.2) izričito ne priznaju kao mikroservis.

### Struktura rješenja

| Projekat | Uloga |
|---|---|
| `SmartGarage.Domain` | Entiteti, enumi, konstante, state machine, domenski izuzeci. Bez ijedne vanjske zavisnosti. |
| `SmartGarage.Contracts` | Poruke koje dijele API i Worker. Leaf projekat — ne referencira ništa. |
| `SmartGarage.Application` | Servisni sloj, DTO objekti, validatori, sistem preporuka. |
| `SmartGarage.Infrastructure` | `DbContext`, EF konfiguracije, migracije, seeder, Stripe, SMTP, RabbitMQ, PDF. |
| `SmartGarage.API` | Kontroleri, middleware, SignalR hub, DI kompozicija. |
| `SmartGarage.Worker` | RabbitMQ consumeri i Quartz zakazani poslovi. |
| `SmartGarage.UnitTests` | State machine, slobodni termini i kapacitet, radno vrijeme, preporuke, validatori. |
| `SmartGarage.IntegrationTests` | Autentifikacija, CRUD, konkurentnost rezervacija, idempotentnost plaćanja, izvještaji, broj SQL upita po listi. |

Kontroleri referenciraju **isključivo** interfejse iz `Application` sloja. `DbContext` im nije ni u vidnom polju, pa pravilo „kontroler → servis → DbContext" nije stvar discipline nego strukture.

---

## Preduslovi

| Alat | Verzija |
|---|---|
| .NET SDK | 9.0 |
| Visual Studio 2026 ili VS Code | — |
| Flutter SDK | posljednja stabilna |
| Docker Desktop | posljednja stabilna |
| SQL Server | dolazi kroz Docker |

---

## Konfiguracija

Sve konfiguracijske vrijednosti žive u **jednoj** `.env` datoteci u korijenu repozitorija.
`appsettings.json` ne sadrži nijednu tajnu niti vrijednost specifičnu za okruženje.

```bash
cp .env.example .env
```

Zatim u `.env` popuni:

| Ključ | Napomena |
|---|---|
| `JWT_KEY` | Minimalno 32 bajta. Generiši novi. |
| `STRIPE_SECRET_KEY` | `sk_test_...` sa Stripe Sandbox-a |
| `STRIPE_PUBLISHABLE_KEY` | `pk_test_...` |
| `STRIPE_WEBHOOK_SECRET` | `whsec_...`, vidi [Stripe](#stripe) |
| `MSSQL_SA_PASSWORD` | Lozinka za SQL Server kontejner |

`.env` je u `.gitignore` i **ne postavlja se u GitHub Release**. Umjesto njega je u repozitoriju `.env-tajne.zip` zaštićen šifrom, a šifra se predaje na DL sistem.

### Valuta

Cijene se čuvaju, prikazuju i naplaćuju u **EUR**, pa je iznos koji kupac vidi tačno iznos koji Stripe naplati. Mockup-i u prijavi prikazuju KM, ali Stripe ne naplaćuje u BAM. Oznaka valute uz cijene dolazi iz `DISPLAY_CURRENCY`.

Naziv, adresa i telefon servisa (`GARAGE_NAME`, `GARAGE_ADDRESS`, `GARAGE_PHONE`) prikazuju se u detaljima rezervacije.

### Zašto nema HTTPS-a

API namjerno radi preko običnog HTTP-a. Upute (sekcija 9.2) to preporučuju jer self-signed certifikati mogu isteći ili biti nevalidni u trenutku pregleda rada. `UseHttpsRedirection()` se nigdje ne poziva.

### Pristup bez prijave

`[AllowAnonymous]` imaju samo endpointi koje korisnik zove prije nego što ima token:

| Endpoint | Zaštita |
|---|---|
| `POST /api/auth/register`, `POST /api/auth/login` | Ograničenje broja zahtjeva po IP adresi (`AUTH_RATE_LIMIT_PER_MINUTE`, odgovor 429) i zaključavanje naloga nakon `LOCKOUT_MAX_FAILED_ATTEMPTS` pogrešnih lozinki |
| `POST /api/auth/forgot-password`, `POST /api/auth/reset-password` | Isto ograničenje; kod je hashiran, ističe i ima ograničen broj pokušaja. Korisnik koji je zaboravio lozinku ne može imati token. |
| `GET /health` | Vraća samo `Healthy`; zove ga Docker healthcheck iz kontejnera |

Ostala dva endpointa bez običnog JWT-a ipak traže dokaz identiteta:

- `POST /api/auth/refresh` traži access token iste sesije (potpis, izdavač i publika se provjeravaju, istek ne), pa ukradeni refresh token sam po sebi ne vrijedi ništa.
- `POST /api/webhooks/stripe` se autentifikuje HMAC potpisom (`Stripe-Signature`); zahtjev bez ispravnog potpisa dobije 401 prije kontrolera.

Spisak čuva test `EndpointAuthorizationTests`: svaki novi anonimni endpoint ruši test dok se svjesno ne doda.

---

## Pokretanje kroz Docker

Jedna komanda diže kompletan sistem:

```bash
cp .env.example .env      # pa popuni ključeve iz tabele iznad
docker compose up -d --build
```

| Servis | Image | Adresa na računaru |
|---|---|---|
| `sqlserver` | `mcr.microsoft.com/mssql/server:2022-CU16-ubuntu-22.04` | `localhost,${SQLSERVER_HOST_PORT}` (SSMS, korisnik `sa`) |
| `rabbitmq` | `rabbitmq:3.13.7-management-alpine` | upravljanje na http://localhost:15672 |
| `mailhog` | `mailhog/mailhog:v1.0.1` | poslani e-mailovi na http://localhost:8025 |
| `api` | `smartgarage-api:1.0.0` (gradi se iz `backend/src/SmartGarage.API/Dockerfile`) | http://localhost:5000, Swagger na `/swagger` |
| `worker` | `smartgarage-worker:1.0.0` (gradi se iz `backend/src/SmartGarage.Worker/Dockerfile`) | nema HTTP pristupa |

- Svi servisi su na mreži `smartgarage-net` i imaju healthcheck. Nijedan image nema tag `:latest`.
- Redoslijed pokretanja čuvaju healthcheck-ovi:
  1. SQL Server i RabbitMQ;
  2. API, koji primijeni migracije i seed podatke;
  3. Worker, tek kad je API zdrav.

  Zato migracije pokreće samo API i nikad ne idu paralelno.
- **Prvo pokretanje traje nekoliko minuta**, jer seed upisuje oko 650 rezervacija sa historijom. API se dotad prikazuje kao `starting`; `docker compose ps` pokazuje kad postane `healthy`.
- Unutar mreže servisi se nalaze po imenu. Compose zato nadjačava adrese iz `.env` (`DB_HOST`, `RABBITMQ_HOST`, `SMTP_HOST` i portove), pa isti `.env` radi i u Dockeru i lokalno.
- Podaci preživljavaju restart u volumenima:
  - `sqlserver-data`: baza;
  - `rabbitmq-data`: poruke;
  - `uploads`: slike usluga i profilne slike.

  Kompletan reset: `docker compose down -v`.
- API i Worker rade kao neprivilegovani korisnik. API image ima instalirane fontove (DejaVu), jer bez njih PDF izvještaji ne mogu prikazati č, ć, š, đ i ž.
- Worker nema HTTP port. Dok je spojen na RabbitMQ, svakih 15 s obnavlja fajl u `/tmp`, a healthcheck provjerava da fajl nije stariji od minute.

SQL Server kontejner traži najmanje 2 GB memorije. Na Windowsu to znači da Docker Desktop (WSL) mora imati dodijeljeno barem toliko.

---

## Pokretanje iz Visual Studia

API i Worker mogu raditi i izvan Dockera. Iz Dockera tada trebaju samo infrastrukturni servisi:

```bash
docker compose up -d sqlserver rabbitmq mailhog
dotnet restore
dotnet build
```

Sa `.env.example` vrijednostima (`DB_HOST=localhost`, `DB_TRUSTED_CONNECTION=false`) API se spaja na SQL Server iz kontejnera. Za lokalni SQL Server sa Windows prijavom postavi `DB_TRUSTED_CONNECTION=true`; tada se `sqlserver` ne mora dizati.

Zatim postavi **oba** projekta kao startup (desni klik na rješenje → *Configure Startup Projects* → *Multiple startup projects*):

| Projekat | Akcija |
|---|---|
| `SmartGarage.API` | Start |
| `SmartGarage.Worker` | Start |

API sluša na `http://localhost:5000`, Swagger na `http://localhost:5000/swagger`.

Provjera da host radi:

```bash
curl http://localhost:5000/health
```

---

## Baza podataka

Baza se zove **`220014`** — broj indeksa bez prefiksa `IB`, kako traže upute (sekcija 3.1).

Pristup je Code First. Migracije se primjenjuju automatski pri pokretanju API-ja; Worker čeka da API postane zdrav, pa migracije nikada ne idu paralelno.

```bash
# Ručno, ako zatreba:
dotnet ef database update --project backend/src/SmartGarage.Infrastructure --startup-project backend/src/SmartGarage.API
```

### Testovi

```bash
dotnet test
```

- **Unit testovi** ne trebaju ništa osim .NET SDK-a.
- **Integracioni testovi** pokreću pravi API nad pravim SQL Serverom iz `.env`, ali u zasebnoj bazi `220014_tests`. Ta baza se briše i pravi iz migracija pri svakom pokretanju, a razvojna baza `220014` se ne dira.
- RabbitMQ, SMTP i Stripe su zamijenjeni lažnim implementacijama, pa testovi rade bez Dockera i bez mreže.

InMemory provider se namjerno ne koristi: ne provjerava transakcije ni unique indekse, a na njima počivaju zakazivanje i idempotentnost plaćanja.

---

## Mobilna aplikacija

Flutter aplikacija za kupce (Android), u folderu `mobile/smartgarage_mobile`. Prijava nalogom `mobile` / `test`.

Adresa API-ja čita se preko `String.fromEnvironment('API_BASE_URL')`. Podrazumijevana vrijednost je `http://10.0.2.2:5000`, adresa računara viđena iz Android emulatora, pa APK radi i bez dodatnih parametara:

```bash
cd mobile/smartgarage_mobile
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5000
```

Release build:

```bash
flutter clean
flutter build apk --release
```

### Šta aplikacija pokriva

| Dio | Ekrani |
|---|---|
| Nalog | Prijava, registracija (uvijek kao kupac), reset lozinke kodom iz e-maila, profil sa slikom, promjena lozinke, odjava (sesija se poništava i na serveru) |
| Vozila | Lista sa kilometražom, zadnjim i sljedećim servisom; historija po vozilu (rezervacije, završeni servisi, uplate); dodavanje i uređivanje (marka → model iz baze, samo aktivne vrijednosti); vozilu sa historijom se ne mijenjaju VIN, marka, model, motor ni godište; brisanje vozila bez rezervacija |
| Usluge | Katalog sa pretragom, filterima (kategorija, raspon cijene, tip motora, trajanje) i sortiranjem; detalji usluge sa ocjenama |
| Zakazivanje | Četiri koraka kao u prijavi: vozilo → usluge (cijeli katalog, sa pretragom) → datum i termin (puni sati 08:00–16:00, nude se samo termini u kojima neki mehaničar radi cijelo vrijeme posla) → potvrda |
| Rezervacije | **Master-detail forma**: historija sa brojačima i filterom statusa → detalji (usluge, termin, mehaničar, plaćanje, historija statusa); otkazivanje sa razlogom i promjena termina |
| Plaćanje | Stripe PaymentSheet unutar aplikacije, nakon završenog servisa; status „Plaćeno" postavlja isključivo server; pregled plaćanja i povrata |
| Recenzije | Prosjek i raspodjela 5★–1★, nova recenzija za završen servis, brisanje vlastite |
| Obavijesti | Stižu uživo preko SignalR-a (uz periodičnu provjeru kad veza nije dostupna); pretraga po naslovu i tekstu; označi pročitano, označi sve, obriši |
| Preporuke | Po vozilu, sa hitnošću i objašnjenjem; „Zakaži" i „Obavljeno" (datum i kilometraža tog servisa) |

### Odstupanje od mockup-a

Mockup `mobile-11` prikazuje vlastitu formu za broj kartice. Upute (7.1) traže in-app Stripe SDK / PaymentSheet, a vlastita forma bi aplikaciju uvela u PCI opseg, pa se koristi Stripe PaymentSheet. Donja navigacija ima pet tabova (Početna · Servisi · Zakaži · Historija · Profil), a plaćanja i recenzije se otvaraju iz detalja rezervacije i profila.

### Testovi

```bash
flutter analyze
flutter test
```

Ugovorni test poziva pokrenut API sa seed podacima kroz iste repozitorije koje koristi aplikacija. Mijenja podatke (kreira i otkazuje rezervaciju, dodaje i briše vozilo), pa se pokreće samo izričito:

```bash
flutter test test/e2e --dart-define=E2E=true --dart-define=API_BASE_URL=http://localhost:5000
```

---

## Desktop aplikacija

Flutter Windows aplikacija za osoblje, u folderu `desktop/smartgarage_desktop`. Prijava nalogom `desktop` / `test` (ili `admin`, odnosno `employee` za zaposlenika). Kupci se ne mogu prijaviti.

Podrazumijevana adresa API-ja je `http://localhost:5000`:

```bash
cd desktop/smartgarage_desktop
flutter run -d windows --dart-define=API_BASE_URL=http://localhost:5000
```

Release build:

```bash
flutter clean
flutter build windows --release
```

Za build sa pluginima Windows traži uključen **Developer Mode** (Postavke → Za programere).

| Ekran | Administrator | Zaposlenik |
|---|---|---|
| Dashboard: KPI sa promjenom u odnosu na prošli mjesec, prihod po mjesecima, raspodjela usluga, nadolazeće rezervacije, aktivnost korisnika | ✓ | ✓ bez prihoda i uplata |
| Rezervacije: brojači, pretraga, filter statusa i perioda, detalji sa potvrdom, dodjelom mehaničara (koji radi cijelo vrijeme posla), pomjeranjem, početkom (uz razlog kad još nije moguć), završetkom i otkazivanjem uz razlog | ✓ | ✓ bez dodjele |
| Usluge: kartice, pretraga, filter kategorije, raspona cijene i statusa, dodavanje i uređivanje sa slikom, oznakama i tipovima motora | ✓ | |
| Zaposlenici: kartice, pregled dodijeljenih poslova i aktivnosti, dodavanje, uređivanje, radno vrijeme (ne može ostaviti dodijeljeni posao bez mehaničara), deaktivacija | ✓ | |
| Korisnici: pretraga, pregled (vozila, rezervacije, plaćanja, aktivnost), uloge, aktivacija i deaktivacija uz razlog, nova lozinka bez stare | ✓ | |
| Plaćanja: prihod, transakcije, povrat novca do stvarno naplaćenog iznosa; povrat se računa izvršenim tek kad ga Stripe potvrdi | ✓ | |
| Recenzije: sakrivanje i ponovno prikazivanje | ✓ | |
| Izvještaji: period, KPI sa promjenom prema prethodnom periodu iste dužine, prihodi i rezervacije po periodu, distribucija usluga, tabele; izvoz u PDF i ispis | ✓ | |
| Šifarnici: kategorije, oznake, marke, modeli, tipovi motora | ✓ | |
| Log grešaka sa stack traceom | ✓ | |
| Obavijesti uživo sa pretragom, moj profil i promjena lozinke | ✓ | ✓ |

Nedostupne akcije ostaju vidljive, ali onemogućene, uz objašnjenje zašto (npr. brisanje usluge koja je na rezervacijama). Rezervacije i plaćanja prikazuju broj (`APP-…`, `PAY-…`), nikad ID iz baze.

### Izvještaji

Dva izvještaja, samo za administratora. Ekran i PDF koriste iste brojke sa servera:

| Izvještaj | Podaci (`GET`) | PDF (`GET`) | Sadržaj |
|---|---|---|---|
| Prihodi | `/api/reports/revenue?from=&to=` | `/api/reports/revenue/pdf` | bruto, povrati, neto, broj uplata, prosječna uplata; po danu ili mjesecu; po kategoriji sa udjelom; 15 najprofitabilnijih usluga; povrati sa razlogom i ko ih je zatražio |
| Rezervacije | `/api/reports/appointments?from=&to=&status=&employeeId=` | `/api/reports/appointments/pdf` | ukupno, završeno, otkazano, stopa završenosti, prosječno trajanje, cijena i ocjena; po statusu, zaposleniku i kategoriji; razlozi otkazivanja; spisak rezervacija (najnovijih 500) |

- Prihod je ono što je Stripe naplatio, po datumu plaćanja, minus izvršeni povrati po datumu povrata. Isto pravilo koriste dashboard i plaćanja.
- Bez datuma izvještaj obuhvata tekući mjesec. Raspon je najviše dvije godine; do 62 dana grupiše se po danu, duže po mjesecu.
- Svaka brojka se poredi sa prethodnim periodom iste dužine.
- PDF je A4 (izvještaj o rezervacijama položen) i ima zaglavlje sa periodom, vremenom izrade i autorom, ukupne zbirove i numerisane stranice.
- Na desktopu „Izvezi izvještaj" čuva PDF, a „Ispiši" otvara sistemski dijalog za štampu.

Testovi su isti kao kod mobilne aplikacije: `flutter analyze`, `flutter test` i ugovorni test uz `--dart-define=E2E=true`.

---

## Gotovi buildovi

GitHub Release sadrži jednu ZIP arhivu, `fit-build-2026-12-08.zip`, sa buildovima na istim putanjama kao u projektu:

| Putanja u arhivi | Sadržaj |
|---|---|
| `mobile/smartgarage_mobile/build/app/outputs/flutter-apk/app-release.apk` | Android aplikacija |
| `desktop/smartgarage_desktop/build/windows/x64/runner/Release/` | Windows aplikacija, pokreće se `smartgarage_desktop.exe` |

`.env` nije dio repozitorija ni Release-a. Umjesto njega je u korijenu repozitorija `.env-tajne.zip`, zaštićen šifrom koja je predata na DL sistem.

Pokretanje:

1. Raspakuj `.env-tajne.zip` u korijen repozitorija, tako da `.env` stoji pored `docker-compose.yml`.
2. Pokreni `docker compose up -d --build` i sačekaj da `docker compose ps` pokaže sve servise kao `healthy`. Prvo pokretanje traje nekoliko minuta zbog seeda.
3. **Android:** prevuci `app-release.apk` na prozor emulatora. Aplikacija API traži na `http://10.0.2.2:5000`, a to je adresa računara viđena iz emulatora. Prijava: `mobile` / `test`.
4. **Windows:** pokreni `smartgarage_desktop.exe` iz `Release` foldera. Aplikacija API traži na `http://localhost:5000`. Prijava: `desktop` / `test`.

Buildovi su napravljeni nakon `flutter clean` (`flutter build apk --release`, `flutter build windows --release`). Build fajlovi nisu dio git historije.

---

## Test korisnici

> Nalozi se kreiraju seederom pri prvom pokretanju API-ja. Prijava ide **korisničkim imenom**, ne e-mailom.

| Kontekst | Korisničko ime | Lozinka |
|---|---|---|
| Desktop verzija | `desktop` | `test` |
| Mobilna verzija | `mobile` | `test` |
| Administrator | `admin` | `test` |
| Zaposlenik | `employee` | `test` |
| Klijent | `customer` | `test` |

Dodatni nalozi za demonstraciju sistema preporuka:

| Korisničko ime | Lozinka | Scenarij |
|---|---|---|
| `amar` | `test` | Bogata historija servisa — dizel 2018, 182 000 km |
| `lejla` | `test` | Bez historije — benzin 2023, 12 000 km (cold start) |
| `nedim` | `test` | Staro vozilo sa velikom kilometražom — dizel 2012, 310 000 km |
| `ivana` | `test` | Ima završen neplaćen servis (demonstracija plaćanja) |
| `neaktivan` | `test` | Deaktiviran nalog — prijava je onemogućena |

---

## Uloge

| Uloga | Pristup |
|---|---|
| **Administrator** | Sve: korisnici, zaposlenici, usluge, referentni podaci, rezervacije, povrati sredstava, izvještaji, log grešaka |
| **Employee** | Desktop: rezervacije (potvrda, pokretanje, završetak, otkazivanje), vlastiti profil. Bez upravljanja korisnicima, bez povrata, bez finansijskih izvještaja |
| **Customer** | Mobilna: vlastita vozila, zakazivanje, plaćanje, recenzije, notifikacije, preporuke |

Uloga se **nikada** ne prima sa klijenta — `RegisterRequest` nema polje za ulogu, pa je ni zlonamjeran klijent ne može postaviti. Zaposlenike i administratore kreira administrator kroz desktop aplikaciju.

---

## Stripe

Plaćanje koristi **stvarni Stripe Sandbox**, ništa nije simulirano. Iznos određuje server iz snimljenih cijena stavki; klijent šalje samo `appointmentId`.

Stripe ne može dosegnuti `localhost`, pa webhook-e na API prosljeđuje [Stripe CLI](https://docs.stripe.com/stripe-cli). Prijava u Stripe nije potrebna, jer CLI koristi testni ključ iz `.env`:

```bash
stripe listen --api-key <STRIPE_SECRET_KEY iz .env> --forward-to http://localhost:5000/api/webhooks/stripe
```

`STRIPE_WEBHOOK_SECRET` u `.env` je već postavljen. To je `whsec_...` vrijednost koju ova komanda ispisuje, a za isti ključ uvijek je ista. Dok CLI radi, plaćanje se potvrđuje u trenutku kad Stripe pošalje `payment_intent.succeeded`. Svaki webhook ima provjeren HMAC potpis, a isti događaj se nikad ne obrađuje dvaput.

Ako CLI nije pokrenut, plaćanje i dalje radi ispravno: mobilna aplikacija nakon PaymentSheet-a poziva `GET /api/payments/{id}`, koji status provjerava direktno kod Stripe-a, a `PaymentReconciliationJob` u Worker-u svakih 15 minuta provjerava zaglavljena plaćanja. Potvrda plaćanja je u svakom slučaju serverska.

Test kartice:

| Broj | Ishod |
|---|---|
| `4242 4242 4242 4242` | Uspješno |
| `4000 0000 0000 0002` | Odbijeno |
| `4000 0025 0000 3155` | Zahtijeva 3D Secure |

---

## Dokumentacija

| Datoteka | Sadržaj |
|---|---|
| `recommender-dokumentacija.md` | Sistem preporuka: ulazni signali, vektori, bodovanje, objašnjenja, konfiguracija |

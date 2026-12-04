# CLAUDE.md — ScooterShare kodlama kuralları

Bu dosya, bu repoda çalışan Claude'un (ve her katkıcının) uyması gereken kuralları içerir.
Mimarinin tamamı için **[ARCHITECTURE.md](ARCHITECTURE.md)** okunmalıdır; o doküman tek doğruluk kaynağıdır.

## Proje özeti
Elektrikli scooter paylaşımı için açık kaynak backend. .NET 10, modüler monolit (`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications`) + ayrı `Telemetry` servisi (MQTT) + `Simulator`. PostgreSQL/PostGIS, Redis, RabbitMQ (MassTransit 8.x), Mosquitto (MQTTnet), OpenTelemetry, Testcontainers.

## Komutlar
```bash
docker compose -f deploy/docker-compose.yml up -d          # altyapı
docker compose -f deploy/docker-compose.yml --profile demo up   # her şey + simülatör
dotnet build                                               # uyarısız geçmeli
dotnet test                                                # Docker gerekir (Testcontainers)
dotnet test --filter "Category!=EndToEnd"                  # hızlı döngü
dotnet tool restore                                        # dotnet-ef yerel araç olarak sabitlenmiş (dotnet-tools.json)
dotnet ef migrations add <Name> -p src/Modules/<M>/ScooterShare.Modules.<M> -c <M>DbContext -o Infrastructure/Migrations
```
EF üretilen migration sınıfını `public` bırakır; mimari test ("modülde tek public tip") bunu reddeder, o yüzden sınıfı `internal` yap.
Arayüzler: Swagger `:8080/swagger`, Aspire Dashboard `:18888`, RabbitMQ `:15672`, Mailpit `:8025`.

## Çalışma şekli (Claude için)
1. ARCHITECTURE.md'deki **yol haritasını sırayla** uygula. Şu anki hedef **M1 (Temel sürüm)**; M1 bitince proje sahibi kodu anlayana kadar M2'ye başlama. Her adım tek PR; bir adımı bitirmeden diğerine başlama, adım bitince dur ve özetle.
2. Mimariden sapman gerekiyorsa önce sor; onaylanırsa **aynı PR'da** ARCHITECTURE.md'yi güncelle (özellikle "Kararlar" tablosu).
3. Proje sahibi MQTT, PostGIS, OpenTelemetry, Testcontainers, k6, Kubernetes ve Terraform'da yeni ve kodu tamamen anlamak istiyor. Her adımın sonunda kısa bir "ne yapıldı / neden / hangi dosyalara bakmalı" özeti yaz; bu teknolojileri ilk kullandığın yerde koda kısa bir açıklayıcı yorum ekle.
4. Projenin ikinci amacı proje sahibinin yetkinlik eksiklerini kapatmak (ARCHITECTURE.md §1 "Yetkinlik hedefleri", K18). Her adımın özetine bir **"Yetkinlik"** satırı ekle: hangi satırı ilerletti, kanıtı hangi test/dosya. Adım birleşince tablodaki "Durum" sütununu aynı PR'da güncelle. Bir alanı "kanıtlandı" saymak için kod + test + doküman gerekir; sadece paket eklemek sayılmaz.
5. Bir adım "bitti" sayılmadan önce: `dotnet build` uyarısız, ilgili testler yeşil, mimari testler yeşil.
6. Yeni NuGet paketi (veya Helm chart, Terraform provider) eklemeden önce gerekçesini PR açıklamasına yaz; lisansını kontrol et (aşağıya bak).
7. Emin olmadığın bir domain kuralında (MDS geçişi, GBFS alanı) uydurma; spesifikasyona bak veya sor.

## Mimari kurallar (ihlal = CI kırılır)
- Bir modül yalnızca `BuildingBlocks.*` ve **diğer modüllerin `.Contracts` projelerine** referans verebilir. Başka bir modülün implementasyon projesine referans **yasak**.
- `ScooterShare.Telemetry` monolitin hiçbir projesine referans vermez; sadece `BuildingBlocks` ve `Telemetry.Contracts`.
- Modül içindeki her tip `internal`. Public olanlar: `.Contracts` içerikleri ve modül kayıt sınıfı (`FleetModule`).
- Her modülün kendi `DbContext`'i ve kendi şeması var. Başka modülün şemasına **SQL ile bile** erişme. Şemalar arası FK yok, sadece ID.
- Durum değiştiren modüller arası iletişim yalnızca integration event ile. Public arayüzler (`I<Module>ModuleApi`) sadece okuma içindir.
- Event yayını **yalnızca Outbox** üzerinden. Handler/endpoint içinde `IPublishEndpoint.Publish`/`Send` çağırmak yasak.
- Her integration event tüketicisi Inbox ile idempotenttir. Yeni tüketici yazarken "bu mesaj iki kez gelirse ne olur?" sorusunu testle cevapla.
- Monolit MQTT'ye bağlanmaz. Cihaza komut = `DeviceCommandRequested` eventi.
- Redis'teki veri türetilmiştir; tek doğruluk kaynağı olarak kullanılmaz. Doğruluk garantisi (ör. çift kiralama) veritabanı kısıtıyla sağlanır.

## C# stili
- `Nullable` açık, `TreatWarningsAsErrors` açık, `AnalysisLevel` = `latest-recommended`. Uyarıyı `#pragma` ile susturma; gerekiyorsa gerekçeli `[SuppressMessage]`.
- File-scoped namespace. Namespace = klasör yolu.
- Sınıflar varsayılan olarak `sealed` ve `internal`.
- DTO, event, komut ve değer nesneleri için `record` (eventler için `sealed record`, sadece `init`).
- Aggregate ID'leri strongly-typed: `readonly record struct VehicleId(Guid Value)`. Yeni ID'ler `Guid.CreateVersion7()`.
- Zaman: `DateTime.Now/UtcNow` **yasak**; `TimeProvider` enjekte et, tip olarak `DateTimeOffset` (UTC) kullan. Testlerde `FakeTimeProvider`.
- Para: `Money(long Minor, string Currency)`. `double`/`float` ile para hesabı yasak.
- Koordinat: domain'de `GeoPoint(double Lat, double Lon)`; NetTopologySuite tipleri sadece Infrastructure'da. Unutma: NTS'de `X = Lon`, `Y = Lat`, SRID 4326.
- Her async metot `CancellationToken` alır ve aşağı iletir. `async void` yasak, `.Result`/`.Wait()` yasak.
- `var` tip açıkça görünüyorsa kullanılır.
- Primary constructor sadece DI için; alan doğrulaması gerekiyorsa normal constructor.
- `#region` yok. Yorumlar "ne"yi değil "neden"i anlatır.
- Magic number yok: eşikler (`UnlockTimeout`, `GpsMaxAccuracyM`, `DeadbandM`...) `Options` sınıflarında, `appsettings.json`'dan gelir ve `ValidateOnStart` ile doğrulanır.

## Domain ve hata yönetimi
- İş kuralı ihlalleri exception değil `Result`/`Result<T>` ile döner (`Error` kodlu: `rentals.vehicle_already_rented`).
- Exception yalnızca gerçekten beklenmeyen durumlar için.
- Durum makineleri (MDS, kiralama) aggregate içinde; geçersiz geçiş `Result.Failure` döner. Durum alanına dışarıdan `set` yok.
- Aggregate'ler domain event biriktirir; outbox'a çeviri `SaveChanges` interceptor'ında olur.

## HTTP API
- Minimal API, feature başına bir endpoint sınıfı (`Features/<FeatureName>/`). MediatR yok; endpoint → handler sınıfı doğrudan.
- Hatalar RFC 9457 `ProblemDetails`; `type` alanında hata kodu. İş kuralı → 409/422, doğrulama → 400, yok → 404.
- Durum değiştiren `POST`'larda `Idempotency-Key` başlığı (en az `POST /rentals` için zorunlu).
- Rotalar çoğul ve küçük harf: `/rentals/{id}/end`. JSON `camelCase`, enum'lar `snake_case` string (MDS/GBFS ile uyumlu).
- Her endpoint OpenAPI'de özet, olası yanıt kodları ve örnekle belgelenir.

## EF Core / PostgreSQL
- Modül başına `DbContext`, `HasDefaultSchema("<module>")`, migration geçmişi o şemada.
- İsimlendirme `EFCore.NamingConventions` ile `snake_case`.
- Konfigürasyon `IEntityTypeConfiguration<T>` sınıflarında; attribute ile eşleme yok.
- Okuma sorgularında `AsNoTracking()`. Lazy loading yok.
- Concurrency gerekiyorsa PostgreSQL `xmin` (`IsRowVersion()`).
- Unique/exclusion gibi kritik kısıtlar migration'da açıkça yazılır ve bir testle doğrulanır.
- Ham SQL gerekiyorsa (`FOR UPDATE SKIP LOCKED`, PostGIS fonksiyonları) parametreli `FromSql`/`SqlQuery` kullan; string birleştirme yasak.
- Migration'lar elle düzenlenebilir ama her zaman ileri yönlüdür; uygulanmış migration değiştirilmez.

## Mesajlaşma (RabbitMQ / MassTransit)
- MassTransit **8.x**'te kal (v9 ticari lisanslı). Sürümü `Directory.Packages.props`'ta sabitle.
- Integration event isimleri geçmiş zaman (`TripStarted`), `.Contracts` içinde, `IIntegrationEvent` uygular, `EventId`/`OccurredAt`/`Version` taşır.
- Event şeması geriye uyumsuz değişmez: alan eklenebilir; kaldırma/yeniden adlandırma için yeni sürüm (`TripEndedV2`).
- Tüketici sınıfı adı `<Event>Consumer`, modülün `IntegrationEventHandlers/` klasöründe.

## MQTT / Telemetri
- Topic'ler ve payload'lar ARCHITECTURE.md §11'de; değişiklik önce orada.
- Payload DTO'ları `Telemetry.Contracts` içinde, `v` alanı zorunlu. Her gelen mesaj doğrulanır; geçersiz mesaj loglanır + metrik, hattı durdurmaz.
- Cihaz mesajlarının sırası **her zaman** `(epoch, seq)` ile belirlenir, cihaz saatiyle değil.
- Alım hattında hiçbir adım tek bir mesaj yüzünden exception fırlatıp aboneliği düşürmez.
- MQTTnet 5'te managed client yok; yeniden bağlanma mantığı `Mqtt/` klasöründe tek yerde.

## Gözlemlenebilirlik
- Her modül/servis bir `ActivitySource` ve bir `Meter` tanımlar: isim `ScooterShare.<Module>`.
- Metrik adları `<module>.<nesne>.<ölçüm>` (`rentals.unlock_ack_latency`), birimler UCUM (`ms`, `{message}`).
- Loglama yapılandırılmış: `logger.LogInformation("Rental {RentalId} started", id)`. Şablonda string interpolation yasak. Sıcak yollar için `[LoggerMessage]` source generator.
- PII loglanmaz: e-posta maskelenir, şifre/token asla.

## Test
- xUnit; assertion için **Shouldly** (FluentAssertions v8 ticari lisanslı).
- Test adı: `Metot_Durum_BeklenenSonuç` (`Start_WhenVehicleAlreadyRented_ReturnsConflict`). Gövde Arrange / Act / Assert.
- Veritabanı, Redis, RabbitMQ, Mosquitto **mock'lanmaz**: entegrasyon testleri Testcontainers ile gerçek konteyner kullanır. Konteynerler koleksiyon başına bir kez, testler arası temizlik Respawn ile.
- Mock sadece sistem sınırında (ödeme sağlayıcısı, e-posta gönderici) ve tercihen elle yazılmış fake ile.
- Zaman bağımlı testler `FakeTimeProvider` ile; `Task.Delay` ile bekleyen test yazma. Asenkron sonuç beklerken zaman aşımlı polling yardımcısı kullan.
- ARCHITECTURE.md §15'teki "zor problem" testleri silinmez, atlanmaz (`Skip`), zayıflatılmaz.
- Testler kategorize edilir: `[Trait("Category", "Unit" | "Integration" | "EndToEnd")]`.

## Paketler ve lisans
- Sürümler sadece `Directory.Packages.props`'ta (Central Package Management).
- Kullanılmayacaklar: MediatR, AutoMapper, FluentAssertions ≥ 8, MassTransit ≥ 9 (ticari lisans). Repo MIT; bağımlılıklar MIT/Apache/BSD uyumlu olmalı.

## Git
- Conventional Commits: `feat(rentals): add unlock timeout sweeper`, `fix(telemetry): ...`, `test`, `docs`, `chore`, `refactor`. Scope = modül adı.
- Branch: `feat/<roadmap-no>-<kısa-ad>` (ör. `feat/4.3-unlock-timeout`).
- Bir PR = yol haritasında bir adım. PR açıklamasında: ne yapıldı, nasıl test edildi, ARCHITECTURE.md'de değişen bir şey var mı.
- Kod, yorumlar, commit mesajları ve README İngilizce; ARCHITECTURE.md ve CLAUDE.md Türkçe.
- Sır (şifre, token, sertifika) commit edilmez; geliştirme değerleri `.env.example`'da, gerçek `.env` `.gitignore`'da.

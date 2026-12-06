# ScooterShare — Mimari Doküman

> Elektrikli scooter paylaşımı için açık kaynak bir backend. Modüler monolit + ayrı bir telemetri servisi + scooter simülatörü.
> Bu doküman projenin **tek doğruluk kaynağıdır**: bir karar değişirse önce burası güncellenir, sonra kod.

**Durum:** Onaylandı. Şu anki hedef: M1 (Temel sürüm)
**Kök namespace:** `ScooterShare` (değiştirilebilir)

---

## İçindekiler

1. [Hedefler ve kapsam](#1-hedefler-ve-kapsam)
2. [Yeni teknolojilere kısa giriş](#2-yeni-teknolojilere-kısa-giriş)
3. [Sistem genel görünümü](#3-sistem-genel-görünümü)
4. [Modül sınırları](#4-modül-sınırları)
5. [Araç durumları (MDS)](#5-araç-durumları-mds)
6. [Bölge kuralları (GBFS geofencing_zones)](#6-bölge-kuralları-gbfs-geofencing_zones)
7. [Modüller arası eventler ve public arayüzler](#7-modüller-arası-eventler-ve-public-arayüzler)
8. [Kiralama akışı](#8-kiralama-akışı)
9. [Zor problemler ve çözümleri](#9-zor-problemler-ve-çözümleri)
10. [Veri modeli](#10-veri-modeli)
11. [MQTT topic'leri ve mesaj formatı](#11-mqtt-topicleri-ve-mesaj-formatı)
12. [Redis kullanımı](#12-redis-kullanımı)
13. [Outbox / Inbox](#13-outbox--inbox)
14. [Gözlemlenebilirlik (OpenTelemetry)](#14-gözlemlenebilirlik-opentelemetry)
15. [Test stratejisi (Testcontainers)](#15-test-stratejisi-testcontainers)
16. [Klasör yapısı](#16-klasör-yapısı)
17. [Docker Compose](#17-docker-compose)
18. [Yol haritası](#18-yol-haritası)
19. [Kararlar ve ödünleşimler](#19-kararlar-ve-ödünleşimler)

---

## 1. Hedefler ve kapsam

### Hedefler
- Sektördeki standartlara yakın bir domain: araç durumları **MDS**'ye, bölge kuralları **GBFS `geofencing_zones`**'a göre.
- Gerçek dünyadaki zor dağıtık sistem problemlerini (yarış durumları, kayıp/tekrar eden/sırasız mesajlar, bağlantı kopması) **açıkça** ve **test edilerek** çözmek.
- Modül sınırları derleyici ve mimari testlerle korunan, temiz bir modüler monolit.
- `docker compose up` ile tek komutla ayağa kalkan, simülatörle canlı demo yapılabilen bir sistem.
- Proje sahibinin backend yetkinliklerini **kanıtlanabilir** biçimde tamamlamak: aşağıdaki her alan çalışan kod, test ve dokümanla gösterilir (bkz. [Yetkinlik hedefleri](#yetkinlik-hedefleri), [Karar K18](#19-kararlar-ve-ödünleşimler)).

### Yetkinlik hedefleri

Bu tablo projenin ikinci pusulasıdır: bir adım, tablodaki en az bir satırı ilerletmelidir. Bir satır ancak **kod + test + bu dokümanda bir açıklama** varsa "kanıtlandı" sayılır. Durum sütunu her adım birleştiğinde güncellenir.

| Alan | Projede nasıl kanıtlanır | Adımlar | Kanıt (test / dosya) | Durum |
|---|---|---|---|---|
| **Test** — xUnit, entegrasyon testi, Testcontainers | Birim testleri saf domain üzerinde; entegrasyon testleri gerçek PostgreSQL/RabbitMQ/Redis/Mosquitto konteynerleriyle; Respawn, `FakeTimeProvider`, kasıtlı ihlal testleri; CI'da kapsama raporu | 0.4, 0.5, 0.6, 1.4, 2.1, 2.2, 2.3, her adım, 6.5 | `OutboxInboxTests`, `FleetSeedTests`, `RuleSelfTests`, `NearbyVehiclesTests` (gerçek Redis konteyneri), `MqttAclTests` (gerçek Mosquitto konteyneri, repodaki `mosquitto.conf` ile), `SimulatorMessagesTests` (retained status, LWT, `FakeTimeProvider` ile periyodik rapor), `TelemetryIngestionTests` (dört gerçek konteyner birlikte: Mosquitto → PostgreSQL + Redis + RabbitMQ; kalıcı oturumdan yeniden teslim) | Kısmen |
| **Mesajlaşma** — Outbox/Inbox, idempotency, yarış durumları | Kendi Outbox/Inbox'ımız (K4); `Idempotency-Key`; çift kiralama yarışı (K6); tekrar/sırasız MQTT; çok replikada `SKIP LOCKED` | 0.5, 2.4, 2.7, 4.1, 4.2, 7.5 | `OutboxInboxTests`, `PaymentAuthorizationTests` (aynı `RentalRequested` iki kez / farklı EventId ile → tek provizyon, sağlayıcıya idempotency anahtarı; eşzamanlı bırakmalarda `xmin` + anahtar → tek serbest bırakma), `DeviceCommandGatewayTests` (aynı komut iki kez gelir → bir kez teslim; kayıp ack → yeniden gönderme, cihazda tek çalışma; cevapsız komut → `DeviceCommandExpired`; `FOR UPDATE SKIP LOCKED` dispatcher), `DoubleRentalRaceTests`, `MqttDuplicateAndOrderingTests` | Kısmen |
| **Güvenlik** — JWT ve refresh token | JWT + refresh token rotasyonu ve yeniden kullanım tespiti (K12, K14); rol tabanlı yetki (sürücü/operatör), rate limiting; MQTT ACL; Kubernetes Secret | 1.1, 2.1, 5.3, 7.2 | Identity entegrasyon testleri, `MqttAclTests` (cihaz başka cihazın topic'ine yazınca `NotAuthorized`), `AuthorizationTests` | Kısmen |
| **Veritabanı ve izleme** — performans, PostGIS, OpenTelemetry, yük testi | PostGIS bölge sorguları + GiST indeksi; partition'lı telemetri tablosu; `EXPLAIN ANALYZE` ile sorgu analizi; OTel trace/metrik (HTTP→RabbitMQ→MQTT); k6 yük testi ve önce/sonra ölçümleri; kümede Prometheus/Grafana/Loki/Tempo ile kalıcı izleme, dashboard ve alarmlar | 0.3, 1.4, 2.3, 3.1, 3.2, 5.2, 6.4, 7.6 | `NearbyVehiclesTests.GetNearby_WhenRedisIsUnreachable_FallsBackToPostGis` (PostGIS sorgusu + GiST indeksi), `ZoneEvaluationTests` (`geography` ile metre cinsinden tolerans çemberi `ST_Buffer`, `ST_Intersects`/`ST_Covers`/`ST_Intersection`; sınır ve çakışma durumları), `ZoneImportTests` (GBFS bölgeleri `geometry(MultiPolygon,4326)`'e; `ST_Covers` ile boylam/enlem sırası kontrolü; `EXPLAIN` planında GiST indeksi `ix_zones_geom`), `TelemetryIngestionTests` (günlük partition'lı `telemetry_points`, satırın gün partition'ına düştüğü `tableoid` ile doğrulanır; `telemetry.*` metrikleri), `docs/performance.md`, k6 betikleri, `deploy/observability/` (dashboard + alarm kuralları) | Kısmen |
| **Mimari** — DDD | Modül = bounded context; aggregate, değer nesnesi, strongly-typed ID, domain event, durum makinesi aggregate içinde; `Result` ile iş kuralı | 0.4, 1.2, 1.3, 4.2–4.4 | `Vehicle`, `Rental`, `VehicleStateMachineTests` | Kısmen |
| **Altyapı** — Docker, CI/CD, Terraform, Kubernetes | Docker Compose ile yerel ortam; GitHub Actions CI; üretim imajları + imaj taraması; Helm chart; Terraform ile küme ve altyapı; CI'dan Kubernetes'e otomatik dağıtım | 0.2, 0.6, Faz 7 | `deploy/`, `.github/workflows/`, `infra/terraform/`, `deploy/helm/` | Kısmen |

### Kapsam dışı
- Admin paneli, mobil uygulama (yalnızca HTTP API + OpenAPI).
- Gerçek ödeme. Yerine `FakePaymentProvider` (gecikme ve hata oranı ayarlanabilir).
- Gerçek push bildirimi. E-posta Mailpit'e gider, push sadece loglanır.
- Çoklu şehir / çoklu operatör (tek operatör, tek şehir; veri modeli genişlemeye engel olmayacak şekilde).

### Teknoloji yığını

"Durum" sütunu: **Kullanımda** = kodda ve testlerde var; **Planlı (adım)** = yol haritasında, o adımda gelecek. Bir adım birleşince ilgili satır aynı PR'da güncellenir.

| Alan | Seçim | Durum |
|---|---|---|
| Runtime | **.NET 10 (LTS)** — bkz. [Karar K1](#19-kararlar-ve-ödünleşimler) | Kullanımda |
| HTTP API | ASP.NET Core Minimal API, OpenAPI + Swagger UI, RFC 9457 `ProblemDetails` | Kullanımda |
| Kimlik doğrulama | JWT Bearer (HS256, K12) + refresh token rotasyonu (K14) | Kullanımda |
| Yetkilendirme | Rol/policy tabanlı yetki (`rider`/`operator`), ASP.NET Core rate limiting | Planlı (5.3) |
| Veritabanı | PostgreSQL 17, EF Core 10 (Npgsql), EFCore.NamingConventions (`snake_case`) | Kullanımda |
| Coğrafi veri | PostGIS + NetTopologySuite | Kullanımda (1.4: araç konumu `geometry(Point,4326)`, GiST indeksi, yedek yakın araç sorgusu); bölge sorguları planlı (3.1, 3.2) |
| Önbellek / yakındaki araçlar | Redis 7 (GEO komutları), StackExchange.Redis | Kullanımda (1.4) |
| Mesajlaşma (servisler arası) | RabbitMQ + MassTransit **8.x** | Kullanımda |
| Güvenilir yayın | Outbox + Inbox (modül başına, kendi şemasında) | Kullanımda |
| Cihaz iletişimi | MQTT 5 — Mosquitto **2.1** (broker, Dynamic Security eklentisi, K21) + MQTTnet 5 (istemci) | Kullanımda (2.1: kimlik doğrulama, ACL, cihaz kullanıcısı üretimi; 2.2: simülatör; 2.3: alım hattı — shared subscription, kalıcı oturum, manuel ack K24; 2.7: komut geçidi — yeniden gönderme, süre dolumu, user property ile trace) |
| Sektör standartları | MDS 2.0 (araç durumları), GBFS v3 (bölgeler, `vehicle_status`) | MDS kullanımda (1.3); GBFS planlı (3.1, 6.1) |
| E-posta (geliştirme) | Mailpit | Konteyner kullanımda; gönderim planlı (5.1) |
| Gözlemlenebilirlik | OpenTelemetry (trace, metrik, log) → .NET Aspire Dashboard (geliştirme) | Kullanımda; MQTT üzerinden trace planlı (5.2) |
| İzleme (küme) | OTel Collector, Prometheus, Grafana, Loki, Tempo; alarm kuralları — bkz. [Karar K19](#19-kararlar-ve-ödünleşimler) | Planlı (7.6) |
| Test | xUnit v3, Shouldly, Testcontainers, Respawn, NetArchTest, `FakeTimeProvider` | Kullanımda |
| Test kapsamı | coverlet + ReportGenerator | Planlı (6.5) |
| Yük testi | k6 | Planlı (6.4) |
| Ortam | Docker Compose (geliştirme) | Kullanımda |
| CI | GitHub Actions, Dependabot | Kullanımda |
| İmaj ve güvenlik taraması | GitHub Container Registry, Trivy | Planlı (7.1) |
| Dağıtım | Kubernetes (yerelde kind) + Helm — bkz. [Karar K18](#19-kararlar-ve-ödünleşimler) | Planlı (7.2, 7.5) |
| Altyapı kodu (IaC) | Terraform | Planlı (7.3) |
| CD | GitHub Actions → kind kümesine otomatik dağıtım | Planlı (7.4) |

---

## 2. Yeni teknolojilere kısa giriş

Bu dört teknoloji dokümanın ilerleyen bölümlerinde sık geçiyor. Kısa özet:

**MQTT.** IoT cihazları için tasarlanmış, TCP üzerinde çalışan hafif bir publish/subscribe protokolü. RabbitMQ'ya benzer şekilde bir **broker** (bizde Mosquitto) vardır, ama farklar önemli:
- Cihazlar broker'a **doğrudan** bağlanır; zayıf mobil bağlantı ve az bant genişliği için optimize edilmiştir (başlık birkaç byte).
- Exchange/queue yoktur; sadece hiyerarşik **topic**'ler vardır: `v1/scooters/abc/telemetry`. Abonelikte joker karakter kullanılır: `+` tek seviye, `#` kalan tüm seviyeler.
- **QoS** seviyeleri: `0` en fazla bir kez (kaybolabilir), `1` en az bir kez (**tekrar edebilir**), `2` tam bir kez (pahalı, cihazlarda nadiren kullanılır).
- **Retained message:** Broker topic'teki son mesajı saklar, yeni abone hemen alır (ör. "cihaz çevrimiçi mi?").
- **Last Will and Testament (LWT):** Cihaz bağlanırken "bağlantım beklenmedik şekilde koparsa şu mesajı yayınla" der. Broker, keep-alive süresi dolunca bu mesajı yayınlar.
- **Persistent session:** `CleanStart=false` ile bağlanan cihaz koptuğunda, broker ona gelen QoS 1 mesajları saklar ve cihaz geri gelince teslim eder.
- **Shared subscription** (`$share/grup/topic`): Aynı gruptaki aboneler mesajları paylaşır (RabbitMQ'daki competing consumers gibi). Telemetri servisini yatayda ölçeklemek için kullanılır.

**PostGIS.** PostgreSQL'e coğrafi veri tipleri (`geometry`, `geography`), uzamsal indeksler (GiST) ve fonksiyonlar (`ST_Contains`, `ST_DWithin`, `ST_Intersects`...) ekleyen bir eklenti. Bölge poligonlarını saklamak ve "bu nokta hangi bölgelerin içinde?" sorusunu indeksli ve doğru şekilde cevaplamak için kullanıyoruz. .NET tarafında **NetTopologySuite** tipleri (`Point`, `MultiPolygon`) EF Core ile doğrudan eşlenir.

**OpenTelemetry (OTel).** Trace, metrik ve log toplamak için üreticiden bağımsız bir standart ve SDK. Kod bir kez enstrümante edilir, veri **OTLP** protokolüyle istenen araca (Jaeger, Prometheus, Grafana, Aspire Dashboard...) gönderilir. .NET'te `ActivitySource` (trace) ve `Meter` (metrik) zaten OTel ile uyumludur. Bize en çok faydası: bir HTTP isteğinin RabbitMQ'dan ve MQTT'den geçip cihaza ulaşmasını **tek bir trace** olarak görmek.

**Testcontainers.** Testlerin içinden gerçek Docker konteynerleri (PostgreSQL+PostGIS, Redis, RabbitMQ, Mosquitto) başlatıp test bitince temizleyen bir kütüphane. In-memory sahte veritabanı yerine **gerçek** bağımlılıklarla entegrasyon testi yazarız; örneğin "50 kişi aynı anda aynı scooter'ı kiralarsa sadece biri başarılı olur" testi gerçek PostgreSQL üzerinde koşar.

---

## 3. Sistem genel görünümü

```mermaid
flowchart LR
    Client[İstemci / Swagger / k6] -->|HTTP + JWT| Api

    subgraph Monolith[ScooterShare.Api — modüler monolit]
        Api[HTTP uç noktaları]
        Identity
        Fleet
        Zones
        Rentals
        Billing
        Notifications
    end

    subgraph Telemetry[ScooterShare.Telemetry — ayrı servis]
        Ingest[MQTT alım hattı]
        Gateway[Komut geçidi]
    end

    Sim[ScooterShare.Simulator<br/>N sahte scooter] <-->|MQTT 5| Mosquitto[(Mosquitto)]
    Mosquitto <--> Ingest
    Gateway --> Mosquitto

    Monolith <-->|integration events| RabbitMQ[(RabbitMQ)]
    Telemetry <-->|integration events| RabbitMQ

    Monolith --> Postgres[(PostgreSQL + PostGIS<br/>modül başına şema)]
    Telemetry --> PgTel[(PostgreSQL<br/>telemetry veritabanı)]
    Monolith --> Redis[(Redis)]
    Telemetry --> Redis

    Notifications --> Mailpit[(Mailpit)]
    Monolith -.OTLP.-> Aspire[Aspire Dashboard]
    Telemetry -.OTLP.-> Aspire
```

### Neden telemetri ayrı bir servis?
- **Yük profili farklı:** Her scooter birkaç saniyede bir mesaj gönderir; bu trafik HTTP API'den bağımsız ölçeklenmeli.
- **Arıza izolasyonu:** MQTT alım hattındaki bir sorun kiralama API'sini durdurmamalı (ve tersi).
- **Tek MQTT kapısı:** Cihazlarla konuşan tek bileşen budur. Monolit hiçbir zaman MQTT'ye doğrudan bağlanmaz; cihaza komut göndermek için RabbitMQ üzerinden `DeviceCommandRequested` yayınlar.

Telemetri servisi kendi veritabanını (`telemetry`) kullanır. Aynı PostgreSQL sunucusunda ayrı bir veritabanıdır; monolitin şemalarına erişemez.

---

## 4. Modül sınırları

### Genel kurallar
1. Her modülün **kendi PostgreSQL şeması** ve **kendi `DbContext`'i** vardır. Şemalar arası foreign key yoktur; başka modülün varlığına sadece ID ile referans verilir.
2. Bir modül diğer modüllerin yalnızca **`.Contracts`** projesine referans verebilir. Contracts projesinde iki şey vardır:
   - **Integration event**'ler (geçmiş zaman, değişmez `record`'lar)
   - **Public arayüz** (`IFleetModuleApi` gibi), sadece senkron **okuma** veya küçük, idempotent işlemler için
3. Modül içindeki her şey `internal`'dır. Dışarıya açılan tek giriş noktası `AddFleetModule()` / `MapFleetEndpoints()` gibi kayıt metodlarıdır.
4. Durum değiştiren modüller arası etkileşim **event** ile olur ve **Outbox** üzerinden yayınlanır.
5. Bu kurallar `ScooterShare.ArchitectureTests` içinde NetArchTest ile test edilir; ihlal CI'ı kırar.

### Modüller

| Modül | Kod adı | Sorumluluk | Sahip olduğu veri | Sahip OLMADIĞI şey |
|---|---|---|---|---|
| Kimlik | `Identity` | Kayıt, giriş, JWT + refresh token, kullanıcı profili | Kullanıcılar, refresh token'lar | Ödeme yöntemi (Billing) |
| Araç | `Fleet` | Araç kaydı, araç tipleri, **MDS durum makinesi**, "yakındaki müsait araçlar" sorgusu | Araçlar, durum geçmişi, Redis GEO okuma modeli | Ham konum geçmişi (Telemetry), kiralama (Rentals) |
| Bölgeler | `Zones` | GBFS uyumlu bölge ve kural yönetimi, "bu noktada hangi kurallar geçerli?" değerlendirmesi, yolculuk sırasında bölge giriş/çıkış tespiti | Bölge poligonları, kurallar | Aracın durumu |
| Kiralama | `Rentals` | Rezervasyon, kiralama yaşam döngüsü, kilit açma/kapatma orkestrasyonu, yarış durumlarının çözümü | Kiralamalar, komut takibi | Fiyat hesaplama, ödeme |
| Fiyatlandırma/Ödeme | `Billing` | Fiyat planları, ön provizyon (pre-auth), tahsilat, iade, fatura | Fiyat planları, ödeme yöntemleri (sahte token), ödeme işlemleri, faturalar | Kiralamanın süresi (event'ten gelir) |
| Bildirim | `Notifications` | E-posta / push bildirimleri, şablonlar | Bildirim kayıtları | Hiçbir iş kuralı; saf tüketici |
| Telemetri (servis) | `Telemetry` | MQTT alımı, tekrar/sıra kontrolü, GPS filtreleme, bağlantı takibi, cihaz komut geçidi | Ham telemetri noktaları, cihaz komutları, cihaz kimlik bilgileri | MDS durumu (Fleet'e event gönderir) |

### Kiralama neden durumun "kilidini" tutuyor?
Bir scooter'ın **kimde olduğu** sorusunun tek sahibi `Rentals`'tır. Kural `Rental` aggregate'inde yaşar; yarış durumunu `Rentals` şemasındaki bir unique indeks son güvenlik ağı olarak kapatır (bkz. [9.1](#91-aynı-scooterı-iki-kişinin-aynı-anda-kiralaması)). `Fleet` ise aracın **MDS durumunun** sahibidir ve bu durumu `Rentals`/`Telemetry` eventlerinden türetir. Böylece "kim kiraladı" ve "araç hangi durumda" ayrı sorumluluklar olarak kalır.

---

## 5. Araç durumları (MDS)

MDS (Mobility Data Specification), şehirlerin paylaşımlı mobilite operatörlerinden veri almak için kullandığı açık standarttır. MDS 2.0'ın araç durumlarından ve olay tiplerinden (event types) bir alt küme kullanıyoruz. Durum `Fleet` modülünde bir durum makinesi olarak modellenir; her geçiş bir **olay tipiyle** birlikte kaydedilir (`vehicle_state_history`).

| MDS durumu (`vehicle_state`) | Anlamı |
|---|---|
| `available` | Kiralanabilir |
| `reserved` | Bir kullanıcı için ayrıldı (rezervasyon veya kilit açma bekleniyor) |
| `on_trip` | Yolculukta |
| `non_operational` | Sahada ama kiralanamaz (düşük batarya, bakım, mesai dışı) |
| `non_contactable` | Cihazla iletişim kurulamıyor |
| `removed` | Sahadan kaldırıldı (depo, şarj) |
| `unknown` | Durum bilinmiyor (ilk kayıt) |

```mermaid
stateDiagram-v2
    [*] --> unknown
    unknown --> available: located / provider_drop_off
    removed --> available: provider_drop_off
    available --> reserved: reservation_start
    reserved --> available: reservation_cancel
    reserved --> on_trip: trip_start
    on_trip --> available: trip_end
    available --> non_operational: battery_low / maintenance / off_hours
    non_operational --> available: battery_charged / on_hours
    available --> removed: maintenance_pick_up / rebalance_pick_up
    non_operational --> removed: maintenance_pick_up
    available --> non_contactable: comms_lost
    reserved --> non_contactable: comms_lost
    non_operational --> non_contactable: comms_lost
    non_contactable --> available: comms_restored (önceki durum)
    non_contactable --> non_operational: comms_restored (önceki durum)
    non_contactable --> reserved: comms_restored (önceki durum)
```

**Önemli kural:** `on_trip` iken bağlantı koparsa araç `on_trip`'te **kalır** (yolculuk iptal edilmez), sadece `is_contactable=false` işaretlenir. MDS'de de yolculuk sırasında iletişim kaybı yolculuğu bitirmez. Ayrıntı: [9.4](#94-bağlantısı-kopan-scooter).

Bu nedenle `Fleet`'te iki alan tutulur:
- `vehicle_state` — MDS durumu
- `is_contactable` + `last_seen_at` — iletişim durumu (yolculuk sırasında da güncellenir)

`non_contactable` durumuna geçerken bir önceki durum `state_before_comms_lost` alanında saklanır ki `comms_restored` doğru duruma dönebilsin.

Geçiş tablosu kodda `Fleet/Domain/VehicleStateMachine.cs` içindedir; diyagramla satır satır aynıdır. Tabloda olmayan her (durum, olay) çifti `fleet.invalid_state_transition` (409) ile reddedilir ve hiçbir şeyi değiştirmez. `unknown` MDS'nin değil bizim durumumuzdur (cihaz henüz bildirim yapmadı). MDS'deki `missing`/`elsewhere` durumları ve `unspecified` olayı kapsam dışıdır (bkz. [K17](#19-kararlar-ve-ödünleşimler)).

---

## 6. Bölge kuralları (GBFS geofencing_zones)

GBFS (General Bikeshare Feed Specification), paylaşımlı araç operatörlerinin herkese açık veri yayınladığı standarttır. `geofencing_zones.json` dosyası GeoJSON `FeatureCollection` biçimindedir ve her bölgenin kuralları şunlardır:

| GBFS alanı | Anlamı | Bizdeki karşılığı |
|---|---|---|
| `ride_start_allowed` | Bu bölgede sürüş başlatılabilir mi? | Kiralama başlarken kontrol |
| `ride_end_allowed` | Bu bölgede sürüş bitirilebilir mi? | Kiralama biterken kontrol |
| `ride_through_allowed` | Bu bölgeden geçilebilir mi? | Yolculuk sırasında; ihlalde hız 0'a / uyarı |
| `maximum_speed_kph` | Azami hız | Yolculuk sırasında cihaza `set_speed_limit` komutu |
| `station_parking` | Sadece istasyonda park | Kapsam dışı, alan modelde var ama kullanılmıyor |
| `vehicle_type_ids` | Kuralın geçerli olduğu araç tipleri | Kural filtresi |

Ek olarak GBFS v3'teki `global_rules` (hiçbir bölgeye düşmeyen noktalar için varsayılan kurallar) desteklenir; tipik ayar "hizmet alanı dışında sürüş bitemez" olur.

**Çakışma kuralı:** GBFS'e göre bölgeler çakışırsa **listede önce gelen bölgenin kuralı** geçerlidir. Bunu `priority` sütunuyla modelliyoruz (küçük sayı = önce gelir). Değerlendirme algoritması:

```
kurallar = noktayı içeren bölgeler (ST_Covers, GiST indeksli)
           → şu an geçerli olanlar (valid_from ≤ şimdi < valid_to)
           → priority'ye göre sırala
           → her bölgede araç tipine uyan ilk kural (position sırası)
ilk eşleşen kural geçerlidir; hiçbiri yoksa global_rules'ta tipe uyan ilk kural
```
Tipe uyan kuralı olmayan bölge o tip için yok sayılır, sıradaki bölgeye geçilir. Hiç içe aktarma yapılmamışsa (kural yok) her şey serbesttir, sonuç `source = not_configured` olur ve uyarı loglanır (K27). Uygulama: `ZoneRuleResolver` (saf, birim testli) + `ZoneEvaluator` (PostGIS sorgusu ve bitiş toleransı). Elle denemek için `GET /zones/evaluate?lat=&lon=&accuracyM=&vehicleTypeId=` (giriş gerekli, Postman "Zones" klasörü).

**İçe aktarma (3.1, K26):** Bölgeler bir GBFS v3.0 `geofencing_zones.json` dosyasından yüklenir (`ZoneImporter`). Dosyada geçerli olan şeyler:
- **Sıra anlamlıdır.** Bölgenin dosyadaki sırası `priority` olur (0'dan başlar). Bölge içindeki `rules` dizisinin sırası `position` olarak saklanır: aynı bölgede bir araç tipine birden çok kural uyarsa **dizide önce gelen** geçerlidir (GBFS). `global_rules` da aynı şekilde sıralıdır.
- **`name`** GBFS v3'te çeviri dizisidir (`[{text, language}]`); ilk çeviri `name` + `name_language` olarak saklanır. `name` yoksa `zone-<sıra>` ve `und` yazılır.
- **`start` / `end`** → `valid_from` / `valid_to`. Süresi dışındaki bölge değerlendirmeye katılmaz (GBFS).
- **Doğrulama:** Geometri yalnızca `MultiPolygon`; halkalar kapalı, en az 4 nokta, koordinatlar `[boylam, enlem]` aralığında, poligon geçerli (kendini kesen reddedilir). Üç `ride_*_allowed` alanı zorunlu, `maximum_speed_kph ≥ 0`, `vehicle_type_ids` bizim araç tipi UUID'lerimiz. `global_rules` zorunlu ve en az bir kuralı **tüm araç tiplerine** uygulanmalı (`vehicle_type_ids` yok). GBFS "global_rules tüm tipleri kapsamalı" der; Zones araç tiplerini bilmediği için bunun denetlenebilir hali budur.
- Tek hata bütün dosyayı reddeder (`zones.invalid_feed`, `zones.invalid_geometry`), mevcut bölgelere dokunulmaz.
- Örnek dosya `Seeding/kadikoy-geofencing-zones.json` (Rıhtım yaya bölgesi, Moda yavaş bölge, Yoğurtçu Parkı, Kadıköy hizmet alanı; temsili dikdörtgenler). `Zones:Seed:Enabled` açıksa (yalnız Development) açılışta yüklenir.

Ayrıca yol haritasının sonunda `GET /gbfs/v3/geofencing_zones.json` ve `GET /gbfs/v3/vehicle_status.json` uç noktalarını yayınlayacağız: verimizin standartla uyumlu olduğunu dışarıya göstermenin en net yolu.

---

## 7. Modüller arası eventler ve public arayüzler

### 7.1 Integration eventler

Tüm eventler ilgili modülün `.Contracts` projesindedir, `IIntegrationEvent`'ten türer ve şu alanları taşır: `EventId` (UUIDv7), `OccurredAt` (UTC), `Version`. İsimler geçmiş zamandadır.

| Yayınlayan | Event | Önemli alanlar | Tüketenler |
|---|---|---|---|
| Identity | `UserRegistered` | UserId, Email, DisplayName | Billing (müşteri kaydı), Notifications (hoş geldin) |
| Fleet | `VehicleRegistered` | VehicleId, VehicleTypeId | Telemetry (cihaz kimlik bilgisi), Rentals (okuma modeli) |
| Fleet | `VehicleStateChanged` | VehicleId, From, To, EventType (MDS), At | Rentals (müsaitlik okuma modeli) |
| Zones | `ZoneRulesPublished` | Version, ZoneCount | (ileride önbellek temizleme) |
| Zones | `VehicleZoneRulesChanged` | VehicleId, RentalId, MaxSpeedKph, RideThroughAllowed, ZoneIds | Rentals, Notifications |
| Rentals | `RentalRequested` | RentalId, UserId, VehicleId, PricingPlanId | Billing (ön provizyon) |
| Rentals | `VehicleReserved` | RentalId, VehicleId, ExpiresAt | Fleet (→ `reserved`) |
| Rentals | `ReservationReleased` | RentalId, VehicleId, Reason | Fleet (→ `available`), Billing (provizyonu bırak) |
| Rentals | `TripStarted` | RentalId, VehicleId, UserId, StartedAt, StartLocation | Fleet (→ `on_trip`), Notifications |
| Rentals | `TripEnded` | RentalId, VehicleId, UserId, StartedAt, EndedAt, EndLocation, EndedOffline | Fleet (→ `available`), Billing (tahsilat), Notifications |
| Rentals | `RentalUnlockFailed` | RentalId, VehicleId, Reason (`timeout`/`rejected`) | Fleet (→ `available`), Billing (provizyonu bırak), Notifications |
| Billing | `PaymentAuthorized` | RentalId, AuthorizationId, AmountMinor, Currency | Rentals (kilit açmaya devam) |
| Billing | `PaymentAuthorizationFailed` | RentalId, Reason (`no_payment_method` / `pricing_plan_not_found` / `declined`) | Rentals (kiralamayı iptal et) |
| Billing | `RentalCharged` | RentalId, InvoiceId, Total | Notifications (fatura e-postası) |
| Telemetry | `VehiclePositionChanged` | VehicleId, Location, AccuracyM, SpeedKph, BatteryPct, DeviceTs, IsOnTrip | Fleet (GEO), Zones (yolculuk sırasında değerlendirme) |
| Telemetry | `VehicleBatteryChanged` | VehicleId, BatteryPct | Fleet (eşik altı → `non_operational`) |
| Telemetry | `VehicleCommunicationLost` | VehicleId, LastSeenAt, Source (`lwt`/`heartbeat`) | Fleet, Rentals, Notifications |
| Telemetry | `VehicleCommunicationRestored` | VehicleId, At, BackfilledPoints | Fleet, Rentals |
| Telemetry | `DeviceCommandAcknowledged` | CommandId, VehicleId, Type, Result (`ok`/`rejected`), Reason, DeviceTs, AfterExpiry, CorrelationId | Rentals |
| Telemetry | `DeviceCommandExpired` | CommandId, VehicleId, Type, Attempts, CorrelationId | Rentals |
| *Her modül* → Telemetry | `DeviceCommandRequested` | CommandId, VehicleId, Type (`unlock`/`lock`/`set_speed_limit`/`beep`), MaxKph (yalnızca `set_speed_limit`), ExpiresAt, CorrelationId | Telemetry (komut geçidi) |

> **Not:** `DeviceCommandRequested` bir komuttur (emir kipinde olması beklenir) ama RabbitMQ üzerinde tek alıcıya giden bir mesaj olarak `Telemetry.Contracts`'ta tanımlıdır. Göndereni `Rentals` (unlock/lock) ve `Zones` (set_speed_limit) olabilir. 2.7'de genel `Payload` yerine tipli `MaxKph` alanı seçildi (tek argümanlı tek komut var; yeni argüman alan olarak eklenir). `AfterExpiry`, ack'in `DeviceCommandExpired`'dan sonra geldiğini söyler (Rentals 9.2.6'daki telafiyi buna göre yapar); `CorrelationId` gönderenin iş kimliğini (kiralama) geri taşır.

Telemetri servisi monolite **ham** telemetri göndermez. `VehiclePositionChanged` sadece filtrelenmiş konum için ve kısıtlanarak (throttle) gönderilir: yolculukta en fazla 5 saniyede bir, park halindeyken sadece anlamlı bir hareket (>25 m) olduğunda. Ayrıca aracın ilk konumu ve kilit durumu değiştiğinde (`locked` ↔ yolculuk) hemen gönderilir. Eşikler `Telemetry:Ingestion` ayarlarında (`TripPublishInterval`, `ParkedMoveThresholdM`); karar `Device.RecordTelemetry` içinde (`DeviceTests`). `BatteryPct` 2.3'te eklendi: Fleet `ReportLocation` konum ve bataryayı birlikte ister; eşik mantıklı `VehicleBatteryChanged` M2'de. Fleet tarafında `VehiclePositionChangedConsumer` aracın satırını günceller (eski `DeviceTs` yok sayılır) ve GEO setini yeniden yansıtır.

### 7.2 Public arayüzler (senkron, in-process)

Sadece kullanıcı isteği sırasında anında cevap gereken **okuma** işlemleri için:

```csharp
// ScooterShare.Modules.Fleet.Contracts
public interface IFleetModuleApi
{
    Task<VehicleSnapshot?> GetVehicleAsync(VehicleId id, CancellationToken ct);
}

// ScooterShare.Modules.Zones.Contracts
public interface IZonesModuleApi
{
    Task<ZoneRuleEvaluation> EvaluateAsync(GeoPoint point, double accuracyM,
                                           VehicleTypeId type, CancellationToken ct);
}
// ZoneRuleEvaluation (3.2): RideStartAllowed, RideEndAllowed (GPS toleranslı), RideThroughAllowed,
// MaximumSpeedKph?, StationParking, Source (zone | global | not_configured), ZoneId?, ZoneName?, EndToleranceM.
// Negatif/NaN accuracyM çağıranın hatasıdır → ArgumentOutOfRangeException (HTTP ucu önce 400 döner).

// ScooterShare.Modules.Billing.Contracts
public interface IBillingModuleApi
{
    Task<PriceQuote?> GetQuoteAsync(VehicleTypeId type, CancellationToken ct);   // null = plan yok, kiralanamaz
    Task<bool> HasValidPaymentMethodAsync(UserId userId, CancellationToken ct);
}
// PriceQuote (4.1): PricingPlanId, UnlockFee, PerMinute, PreAuthorization (Money).
// Rentals.Contracts'taki RentalRequested / RentalUnlockFailed / ReservationReleased 4.1'de açıldı (Billing dinliyor);
// onları yayınlayan Rentals modülü 4.2 ile gelir.
```

Public arayüzler başka modülün verisini **değiştirmez**. Durum değişikliği her zaman event ile olur.

---

## 8. Kiralama akışı

`Rentals` modülü kiralamayı bir **process manager** olarak yönetir: `Rental` aggregate'i kendi durum makinesini taşır ve gelen eventlere göre ilerler. (MassTransit'in saga state machine'i bir alternatifti; bkz. [K5](#19-kararlar-ve-ödünleşimler).)

### 8.1 Kiralama durumları

```mermaid
stateDiagram-v2
    [*] --> PaymentPending: POST /rentals
    PaymentPending --> Reserved: PaymentAuthorized (rezervasyon modu)
    PaymentPending --> UnlockPending: PaymentAuthorized (hemen başla)
    PaymentPending --> Cancelled: PaymentAuthorizationFailed
    Reserved --> UnlockPending: POST /rentals/{id}/start
    Reserved --> Cancelled: süre doldu / kullanıcı iptali
    UnlockPending --> Active: unlock ack (ok)
    UnlockPending --> UnlockFailed: timeout / ack (rejected) / expired
    Active --> Ending: POST /rentals/{id}/end
    Ending --> Completed: lock ack
    Ending --> Completed: lock timeout (EndedOffline)
    Completed --> [*]
    Cancelled --> [*]
    UnlockFailed --> [*]
```

"Açık" durumlar: `PaymentPending`, `Reserved`, `UnlockPending`, `Active`, `Ending`. Bir araç ve bir kullanıcı aynı anda en fazla bir açık kiralamada bulunabilir.

### 8.2 Mutlu yol

```mermaid
sequenceDiagram
    autonumber
    actor U as Kullanıcı
    participant R as Rentals
    participant B as Billing
    participant F as Fleet
    participant Z as Zones
    participant T as Telemetry
    participant S as Scooter (MQTT)

    U->>R: POST /rentals {vehicleId} (Idempotency-Key)
    R->>F: IFleetModuleApi.GetVehicleAsync (müsait mi? son konum?)
    R->>Z: IZonesModuleApi.EvaluateAsync (ride_start_allowed mı?)
    R->>R: Rental.Start (domain kuralı) + INSERT (PaymentPending) — unique indeks yarışı çözer
    R-->>U: 202 Accepted {rentalId}
    R--)B: RentalRequested (outbox)
    B->>B: FakePaymentProvider.Authorize
    B--)R: PaymentAuthorized
    R->>R: UnlockPending, unlock_deadline = now + 15 sn
    R--)T: DeviceCommandRequested(unlock, commandId)
    R--)F: VehicleReserved → reserved
    T->>S: v1/scooters/{id}/commands (QoS 1)
    S->>T: v1/scooters/{id}/commands/ack {commandId, ok}
    T--)R: DeviceCommandAcknowledged
    R->>R: Active
    R--)F: TripStarted → on_trip
    U->>R: GET /rentals/{id} (polling) → Active
```

Bölge izni yoksa (`ride_start_allowed = false`) kiralama hiç kaydedilmez ve `422` döner (K15). Aracın son konumu `IFleetModuleApi`'den gelir (Fleet'in Redis GEO okuma modeli).

İstemci `202 Accepted` alır ve kiralamanın durumunu `GET /rentals/{id}` ile sorgular (ileride SSE eklenebilir). Bu, gerçek uygulamalardaki "Kilit açılıyor..." ekranının karşılığıdır.

### 8.3 Sürüşü bitirme
1. `POST /rentals/{id}/end` → son filtrelenmiş konum Redis'ten okunur.
2. `IZonesModuleApi.EvaluateAsync` ile `ride_end_allowed` kontrol edilir (GPS toleransıyla, bkz. [9.3](#93-gps-sapması)). İzin yoksa `422` + neden + en yakın izinli bölge.
3. Kiralama `Ending` olur, **bitiş zamanı bu an olarak sabitlenir** (kullanıcı, kilit onayının gecikmesi için ücret ödemez).
4. `lock` komutu gönderilir. Ack gelince `Completed` + `TripEnded`.
5. Ack gelmezse bkz. [9.4](#94-bağlantısı-kopan-scooter).

---

## 9. Zor problemler ve çözümleri

### 9.1 Aynı scooter'ı iki kişinin aynı anda kiralaması

**Problem:** İki kullanıcı aynı anda "Kirala"ya basar. İki istek de "araç müsait mi?" kontrolünden geçer, ikisi de kiralama oluşturur. Klasik check-then-act yarışı.

**Çözüm: kural domain'de, zorlama atomik; veritabanı kısıtı son güvenlik ağı (K6).**

`Rental.Start` geçersiz durumu `Result.Failure` ile reddeder; kuralın nerede yaşadığı budur. Ama "kontrol et, sonra yaz" iki adımdır ve yarışa açıktır. Aracın durum satırı `Fleet`'in şemasındadır ve `Rentals` ona SQL ile dokunamaz; bu yüzden atomik hakem `rentals` tablosundaki kısmi unique indekstir. Kod hatalı olsa bile garanti bozulmaz.

```sql
-- Bir araç aynı anda tek bir açık kiralamada olabilir
CREATE UNIQUE INDEX ux_rentals_open_vehicle
    ON rentals.rentals (vehicle_id)
    WHERE status IN ('payment_pending','reserved','unlock_pending','active','ending');

-- Bir kullanıcı aynı anda tek bir açık kiralamada olabilir
CREATE UNIQUE INDEX ux_rentals_open_user
    ON rentals.rentals (user_id)
    WHERE status IN ('payment_pending','reserved','unlock_pending','active','ending');
```

- İki `INSERT` yarışırsa PostgreSQL birini `23505 unique_violation` ile reddeder. Uygulama bunu yakalayıp `409 Conflict` (`vehicle_already_rented`) döner. Kilit yok, kuyruk yok, ek altyapı yok.
- `Fleet`'e yapılan "müsait mi?" kontrolü (public arayüz) sadece **kullanıcı deneyimi** içindir: bakımdaki bir aracı erkenden reddetmek. Doğruluk garantisi değildir.
- **Neden Redis kilidi değil?** Dağıtık kilitler (Redlock vb.) süre aşımı ve GC duraklamalarında iki sahibe izin verebilir. Redis'i doğruluk için değil, hız için kullanıyoruz. Veritabanı kısıtı ise transaction ile atomik ve kesindir.
- **Aynı kullanıcının çift tıklaması:** `Idempotency-Key` başlığı zorunludur. `rentals.idempotency_keys` tablosunda (user_id, key) unique'dir; aynı anahtarla gelen ikinci istek ilk isteğin cevabını döner.
- **Bakım ile kiralamanın çakışması:** Kiralama oluşturulduktan milisaniyeler sonra Fleet aracı `non_operational` yaparsa: Fleet, `VehicleReserved` eventini işlerken aracın kiralanabilir olmadığını görür ve durumu değiştirmez; kilit açma komutu cihaz tarafından reddedilir veya operasyon ekibine uyarı düşer. Bu dar pencere bilinçli olarak kabul edilmiştir ve dokümante edilir.

**Test:** `RentalRaceTests` — Testcontainers PostgreSQL üzerinde 50 paralel `POST /rentals` aynı araç için → tam olarak 1 adet `202`, 49 adet `409`.

### 9.2 Kilit açma komutuna cihazdan onay gelmemesi

**Problem:** Komut gönderildi ama ack gelmedi. Üç olasılık var: komut cihaza hiç ulaşmadı, cihaz açtı ama ack kayboldu, ack sadece gecikti. Kullanıcı kapıda bekliyor ve hangisi olduğunu bilmiyoruz.

**Çözüm: son tarih (deadline) + idempotent komut + geç gelen ack için telafi.**

1. **Her komutun bir kimliği ve son kullanma zamanı var.** `commandId` (UUIDv7) ve `expiresAt` (şimdi + 15 sn) MQTT payload'ında gider.
2. **Cihaz komutları idempotent işler:** Aynı `commandId` ikinci kez gelirse tekrar çalıştırmaz, önceki sonucu tekrar ack'ler. `expiresAt` geçmiş bir komutu çalıştırmaz, `rejected: expired` ack'i döner. (Simülatör bu davranışı uygular; gerçek cihaz firmware'i için sözleşme budur.)
3. **Telemetry yeniden gönderir:** Ack gelmezse komut geçidi aynı `commandId` ile 3 sn arayla en fazla 3 kez tekrar yayınlar (cihaz tarafı idempotent olduğu için güvenli). `expiresAt` dolunca `DeviceCommandExpired` yayınlar. (2.7: `CommandDispatcher`, K25; aralık ve sayı `Telemetry:Commands` ayarlarında; `DeviceCommandTests`, `DeviceCommandGatewayTests`.)
4. **Rentals zaman aşımının sahibidir:** `rentals.rentals.unlock_deadline` sütunu. `UnlockTimeoutSweeper` (hosted service) her saniye şunu çalıştırır:
   ```sql
   SELECT id FROM rentals.rentals
   WHERE status = 'unlock_pending' AND unlock_deadline < now()
   FOR UPDATE SKIP LOCKED LIMIT 50;
   ```
   Süresi geçenler `UnlockFailed` olur → `RentalUnlockFailed` (Fleet aracı `available`'a döndürür, Billing provizyonu bırakır, kullanıcıya bildirim gider). Veritabanı tabanlı zaman aşımı, RabbitMQ'nun delayed-message eklentisine ya da ayrı bir scheduler'a gerek bırakmaz ve uygulama yeniden başlasa bile kaybolmaz.
5. **Ack ile timeout aynı anda gelirse:** Ack tüketicisi ve sweeper aynı satırı güncellemeye çalışır. `Rental` aggregate'i PostgreSQL `xmin` sütunu ile **optimistic concurrency** kullanır; kaybeden taraf `DbUpdateConcurrencyException` alır, satırı yeniden okur ve yeni duruma göre karar verir. Kural: durum makinesi sadece `UnlockPending`'den çıkışa izin verir, ikinci geçiş no-op'tur.
6. **Geç gelen ack (cihaz aslında açtı):** Kiralama `UnlockFailed` iken `DeviceCommandAcknowledged(unlock, ok)` gelirse araç açık ve sahipsiz demektir. Rentals hemen telafi olarak `lock` komutu gönderir ve olayı `rental_events` tablosuna yazar. Ücret alınmaz.

```mermaid
sequenceDiagram
    participant R as Rentals
    participant T as Telemetry
    participant S as Scooter
    R--)T: DeviceCommandRequested(unlock, cmd-1, expiresAt=T+15s)
    T->>S: unlock cmd-1
    Note over S: ack kayboldu
    T->>S: unlock cmd-1 (tekrar, 3 sn sonra)
    Note over S: cmd-1 zaten işlendi → tekrar açmaz, sadece ack
    Note over R: T+15s: sweeper → UnlockFailed
    S->>T: ack cmd-1 ok (geç)
    T--)R: DeviceCommandAcknowledged(cmd-1, ok)
    R--)T: DeviceCommandRequested(lock, cmd-2) — telafi
```

**Not:** Cihaz saatinin NTP ile senkron olduğu varsayılır. Saat kayması riskine karşı cihaz, `expiresAt` yerine kendi alış zamanına göre de en fazla `ttlSeconds` (15) uygular.

### 9.3 GPS sapması

**Problem:** GPS konumu park halindeyken bile 5-30 m (binalar arasında 100 m+) zıplar. Sonuçları: haritada titreyen araçlar, park halindeki aracın "hareket ettiği" sanılması, bölge sınırında yanlış hız sınırı ya da "burada bitiremezsiniz" hatası.

**Çözüm: Telemetry'de katmanlı bir filtre hattı + Zones'ta tolerans ve histerezis.**

Telemetry filtre hattı (her konum için, sırayla):

| Adım | Kural | Sonuç |
|---|---|---|
| 1. Doğruluk kapısı | `accuracyM > 50` | Nokta saklanır ama `rejected_accuracy` işaretlenir, durumu güncellemez |
| 2. Hız kapısı | Son kabul edilen noktaya göre hız > 45 km/s (scooter fiziksel olarak yapamaz) | `rejected_jump` |
| 3. Ölü bölge (deadband) | Araç kilitliyken ve son kabul edilen konuma < 25 m | Konum değişmiş sayılmaz (titreme yok) |
| 4. Yumuşatma | Yolculuk sırasında basit üstel yumuşatma (accuracy ile ağırlıklı) | `filtered_location` |

Her ret bir metrik olarak sayılır (`telemetry.gps.fixes_rejected{reason}`).

Zones tarafında:
- **Bitiş kontrolünde tolerans:** `ride_end_allowed` için nokta, doğruluk yarıçapı (en fazla `Zones:Evaluation:EndToleranceMaxM` = 15 m) kadar genişletilir. Yani izinli bölgeye 10 m mesafede, 12 m doğrulukla görünen bir kullanıcı sürüşü bitirebilir. Yasak bölgeler için tersi uygulanır: nokta yasak bölgenin içinde ve kenardan toleranstan daha uzaksa reddedilir.
  Uygulama (3.2, K27): PostGIS noktanın etrafına `t = min(accuracy, 15)` metrelik gerçek bir çember çizer (`ST_Buffer(point::geography, t)::geometry`) ve çembere değen bölgeleri çembere kırpılmış halde döndürür (`ST_Intersects` GiST indeksini kullanır, `ST_Intersection`). Çember içinde bölgeler öncelik sırasıyla "boyanır": her bölge çemberin henüz boyanmamış kısmını alır, kalan kısım global kurala düşer. Bitişe izin veren bir parça varsa bitiş serbesttir. Başlatma, geçiş ve hız toleranssız, noktanın kendisiyle değerlendirilir.
- **Histerezis:** Yolculuk sırasında bölge değişikliği (ör. hız sınırı 25 → 10 km/s), **art arda 3 filtrelenmiş noktada** aynı sonuç çıkınca uygulanır. Son değerlendirme durumu Redis'te tutulur (`zones:vehicle:{id}:pending`). Bu, sınırda yürürken hız sınırının açılıp kapanmasını önler.

### 9.4 Bağlantısı kopan scooter

**Problem:** Mobil ağ kopar, cihaz kapanır ya da bodruma girilir. "Cihaz bağlantısı koptu" bilgisini güvenilir biçimde nasıl alırız ve yolculuk ne olur?

**Tespit: iki bağımsız sinyal.**
1. **MQTT LWT:** Cihaz bağlanırken `v1/scooters/{id}/status` topic'ine retained `{"online":false}` LWT'si kaydeder, bağlanınca da retained `{"online":true}` yayınlar. Broker keep-alive'ın 1,5 katı (60 sn × 1,5 = 90 sn) boyunca bir şey duymazsa LWT'yi yayınlar.
2. **Heartbeat zaman aşımı:** Telemetry, her araç için `last_seen_at`'i Redis'te tutar. `CommsWatchdog` her 15 sn'de sorted set'ten (`telemetry:last_seen`, score = timestamp) 120 sn'den eski araçları bulur. Bu, broker yeniden başlaması gibi LWT'nin hiç yayınlanmadığı durumları yakalar.

İkisinden hangisi önce tetiklenirse `VehicleCommunicationLost` yayınlanır (araç başına tek sefer; Redis'te `comms:{id}` bayrağı ile idempotent). Cihazdan herhangi bir mesaj gelince `VehicleCommunicationRestored`.

**Etkiler:**

| Aracın durumu | Davranış |
|---|---|
| `available` / `reserved` / `non_operational` | Fleet → `non_contactable` (önceki durum saklanır). Yakındaki araçlar listesinden çıkar. `reserved` ise rezervasyon iptal edilir. |
| `on_trip` | Yolculuk **devam eder**. Fleet sadece `is_contactable=false` yapar. Ücret süreye göre işlemeye devam eder. 30 dk'dan uzun kopukluk → kullanıcıya bildirim + operasyon uyarısı. |
| `UnlockPending` | Normal kilit açma zaman aşımı akışı (9.2). |
| `Ending` (kullanıcı bitirdi, araç çevrimdışı) | Bitiş zamanı kullanıcının bastığı an olarak zaten sabit. `lock` komutu **persistent session** sayesinde broker'da bekler; cihaz geri gelince teslim edilir. Rentals, 60 sn içinde ack gelmezse kiralamayı `Completed` + `EndedOffline=true` yapar; ücret kesilir, araç cihaz geri gelene kadar `non_contactable` kalır. |

**Geri gelince (backfill):** Cihaz çevrimdışıyken konumları yerel tamponunda tutar ve bağlantı gelince `v1/scooters/{id}/telemetry/batch` ile orijinal zaman damgaları ve sıra numaralarıyla gönderir. Telemetry bunları geçmişe yazar ama "son durum"u yalnızca daha yeniyse günceller (9.5'teki kural). Böylece yolculuk rotası boşluksuz olur.

### 9.5 Tekrar eden ve sırasız gelen MQTT mesajları

**Problem:**
- **Tekrar:** QoS 1 "en az bir kez" demektir; PUBACK kaybolursa cihaz aynı mesajı tekrar gönderir. Cihazın kendi yeniden deneme mantığı da tekrar üretir.
- **Sırasızlık:** MQTT sıralamayı sadece tek bir oturum içinde ve tek topic için garanti eder. Yeniden bağlanmalar, backfill tamponu ve shared subscription ile birden fazla Telemetry instance'ı çalışınca sıra bozulur.

**Çözüm: her mesaja kimlik ve sıra numarası + üç katmanlı kontrol.**

Her cihaz mesajı şunları taşır:
- `epoch` — cihazın her açılışta 1 artırıp kalıcı belleğe yazdığı boot sayacı
- `seq` — o açılış içinde monoton artan sayaç
- `ts` — cihaz zaman damgası (UTC)

`(epoch, seq)` ikilisi araç başına **sözlük sırasıyla** (lexicographic) karşılaştırılabilir: cihaz yeniden başlasa da sıra bozulmaz. Saat yerine sayaç kullanmamızın nedeni cihaz saatinin geri gidebilmesi.

| Katman | Mekanizma | Ne çözer |
|---|---|---|
| **1. Hızlı tekrar filtresi** | Redis `SET dedupe:{vehicleId}:{epoch}:{seq} 1 NX EX 600` → `nil` dönerse mesaj atılır | Kısa süreli tekrarlar, ucuz |
| **2. Kalıcı tekrar filtresi** | `telemetry_points` birincil anahtarı `(vehicle_id, epoch, seq)`, `INSERT ... ON CONFLICT DO NOTHING` | Redis'in kaçırdığı her şey; geçmiş tablosu asla çift kayıt içermez |
| **3. Son durum için last-writer-wins** | Redis'teki `vehicle:{id}:state` hash'i bir Lua script ile **sadece gelen `(epoch, seq)` mevcut olandan büyükse** güncellenir (atomik compare-and-set) | Sırasız gelen eski bir konum, yeni konumu ezemez |

Event tipindeki mesajlar (ör. `lock_state_changed`) da aynı `(epoch, seq)` kuralıyla değerlendirilir. Komut ack'leri ise `commandId` ile idempotenttir: Telemetry `device_commands` tablosunda ack'i yalnızca bir kez işler, `DeviceCommandAcknowledged`'ı yalnızca bir kez yayınlar.

Ayrıca: `ts` sunucu saatinden 30 sn'den fazla ileride olan mesajlar `clock_skew` olarak işaretlenir ve `received_at` kullanılır.

Metrikler: `telemetry.mqtt.duplicates_total`, `telemetry.mqtt.out_of_order_total`, `telemetry.mqtt.backfilled_total`.

**M1'de (2.3) uygulanan kısım:** Katman 2 (`ON CONFLICT DO NOTHING`, metrik `telemetry.mqtt.duplicates`) ve sıra kontrolü veritabanında: `devices.last_epoch/last_seq` yalnızca daha yeni `(epoch, seq)` ile ilerler (`Device.RecordTelemetry`, `xmin` ile iyimser eşzamanlılık); Redis state hash'i yalnızca bu kontrolden geçen son rapor için yazılır. Katman 1 (Redis `SET NX`) ve katman 3 (Lua compare-and-set) 2.4'te gelir. `clock_skew` işaretlemesi de 2.4'te.

**RabbitMQ tarafı:** Outbox "en az bir kez" yayınlar, dolayısıyla modül tüketicileri de tekrar görebilir. Her modülün **Inbox** tablosu `(message_id, consumer)` ile tekrarı engeller (bkz. [13](#13-outbox--inbox)).

---

## 10. Veri modeli

Ortak kurallar: tablo/sütun adları `snake_case`; ID'ler `uuid` (UUIDv7, zamana göre sıralı → iyi indeks yerleşimi); zamanlar `timestamptz` (UTC); para `bigint` kuruş + `char(3)` para birimi; her şemada `outbox_messages`, `inbox_messages` ve `__ef_migrations_history` tabloları vardır.

### `identity`
```
users            (id PK, email UNIQUE (citext), password_hash, display_name, created_at)
refresh_tokens   (id PK, user_id, token_hash UNIQUE, expires_at, revoked_at, replaced_by_id)
```
Şifre hash'i için ASP.NET Core Identity'nin `PasswordHasher<T>`'ı kullanılır; JWT'yi kendimiz üretiriz (tam Identity UI gerekmiyor).

### `fleet`
```
vehicle_types           (id PK, code UNIQUE, form_factor 'scooter_standing', propulsion 'electric', max_range_m)
vehicles                (id PK, code UNIQUE, vehicle_type_id, vehicle_state, last_event_type,
                         state_before_comms_lost NULL, is_contactable, last_seen_at,
                         battery_pct, last_location geometry(Point,4326), current_rental_id NULL,
                         registered_at, xmin [concurrency])
vehicle_state_history   (id PK, vehicle_id, from_state, to_state, event_type, occurred_at, source, correlation_id)
```
1.2 kayıt kolonlarını (id, code, vehicle_type_id, vehicle_state, registered_at, xmin), 1.3 durum makinesi kolonlarını (last_event_type, state_before_comms_lost, is_contactable, last_seen_at) ve `vehicle_state_history` tablosunu oluşturur. 1.4 `battery_pct` (CHECK 0–100) ve `last_location` kolonlarını, `postgis` extension'ını ve müsait araçlar için kısmi GiST indeksini (`ix_vehicles_available_location`, `last_location::geography` üzerinde) ekler. `current_rental_id` Rentals ile (4.2) gelir.

### `zones`
```
zones        (id PK, name, name_language, priority int, geom geometry(MultiPolygon,4326) [GiST: ix_zones_geom],
              valid_from NULL, valid_to NULL)
zone_rules   (id PK, zone_id FK → zones ON DELETE CASCADE, position int, UNIQUE(zone_id, position),
              vehicle_type_ids uuid[] ('{}' = hepsi), ride_start_allowed, ride_end_allowed,
              ride_through_allowed, maximum_speed_kph NULL, station_parking)
global_rules (id PK, position int UNIQUE, vehicle_type_ids uuid[] ('{}' = hepsi), ride_start_allowed,
              ride_end_allowed, ride_through_allowed, maximum_speed_kph NULL, station_parking)
zone_imports (id PK, sha256 char(64), imported_at, zone_count)
```
3.1 ile gelir. `is_active` yerine geçerlilik `valid_from`/`valid_to` ile ifade edilir (GBFS `start`/`end`). `position` kural sırasını korur (§6). "Tüm tipler" `NULL` yerine boş dizi: EF Core listeyi boş dizi olarak eşler ve "NULL mı, boş mu?" ikiliği ortadan kalkar. `zone_imports` en son yüklenen dosyanın SHA-256'sını tutar, aynı dosya ikinci kez yüklenmez (K26). Poligon domain sınıfında yoktur; EF shadow property olarak yalnız Infrastructure'da eşlenir (K26).
`geometry(…, 4326)` + GiST indeks "içinde mi?" sorguları için; metre cinsinden mesafe gerektiğinde `::geography`'ye dönüştürülür.

### `rentals`
```
rentals            (id PK, user_id, vehicle_id, status, mode 'reserve'|'instant',
                    pricing_plan_id, quoted_unlock_fee, quoted_per_minute, currency,
                    requested_at, reserved_until NULL, unlock_requested_at NULL, unlock_deadline NULL,
                    started_at NULL, end_requested_at NULL, ended_at NULL, ended_offline bool,
                    start_location geometry(Point,4326) NULL, end_location geometry(Point,4326) NULL,
                    failure_reason NULL, xmin [concurrency])
                   + ux_rentals_open_vehicle, ux_rentals_open_user (kısmi unique indeksler)
                   + ix_rentals_unlock_deadline (status='unlock_pending' kısmi indeks)
rental_commands    (command_id PK, rental_id, type, status 'sent'|'acked'|'rejected'|'expired',
                    sent_at, acked_at NULL)
rental_events      (id PK, rental_id, type, payload jsonb, occurred_at)      -- denetim izi
idempotency_keys   (user_id, key, request_hash, response_status, response_body jsonb, created_at,
                    PK(user_id, key))
vehicle_availability (vehicle_id PK, vehicle_state, updated_at)  -- Fleet eventlerinden okuma modeli
```
Fiyat, kiralama başlarken **kopyalanır** (`quoted_*`): kullanıcıya gösterilen fiyat sonradan plan değişse bile geçerlidir.

### `billing`
```
pricing_plans    (id PK, vehicle_type_id NULL (NULL = varsayılan plan), unlock_fee_minor, per_minute_minor,
                  preauth_minor, currency, valid_from, valid_to NULL)
customers        (user_id PK, created_at)
payment_methods  (id PK, user_id, provider_token, brand, last4, is_default, created_at,
                  UNIQUE(user_id, provider_token), UNIQUE(user_id) WHERE is_default)
payments         (id PK, rental_id UNIQUE, user_id, status 'authorized'|'captured'|'released'|'failed',
                  authorized_minor NULL, captured_minor NULL, currency NULL, provider_ref NULL,
                  failure_reason NULL, idempotency_key UNIQUE, created_at, updated_at, xmin)
invoices         (id PK, rental_id UNIQUE, user_id, lines jsonb, total_minor, currency, issued_at)
```
4.1 `pricing_plans`, `customers`, `payment_methods`, `payments` tablolarını getirir (`captured_minor` ve `invoices` 4.6 ile). Plan seçimi: aracın tipine ait geçerli plan, yoksa varsayılan plan (`vehicle_type_id` NULL); birden çok geçerliyse en son başlayan (K28). Varsayılan plan `Billing:Seed` ayarından gelir (yalnız Development). Ödeme sağlayıcısı `FakePaymentProvider`: test token'ları `tok_visa`, `tok_mastercard`, `tok_decline`; gecikme ve hata oranı `Billing:FakeProvider`'da. Kart uçları: `POST /payment-methods {token}` (ilk kart varsayılan; aynı token tekrar gelirse mevcut kayıt 200 ile döner), `GET /payment-methods`.
Tahsilat tutarı: `unlock_fee + ceil(dakika) × per_minute`. Tutar provizyondan büyükse fark ayrı bir tahsilat olarak çekilir. Sağlayıcıya giden her çağrıda `idempotency_key = rental_id + işlem` gönderilir.

### `notifications`
```
notifications (id PK, user_id, channel 'email'|'push', template, payload jsonb,
               status 'pending'|'sent'|'failed', attempts, created_at, sent_at NULL)
```

### `telemetry` (ayrı veritabanı)
```
devices            (vehicle_id PK, mqtt_username UNIQUE, registered_at, provisioned_at,
                    last_epoch, last_seq)
telemetry_points   (vehicle_id, epoch, seq, device_ts, received_at,
                    location geometry(Point,4326), accuracy_m, speed_kph, heading,
                    battery_pct, locked bool, flags smallint,
                    PRIMARY KEY (vehicle_id, epoch, seq, device_ts))
                   PARTITION BY RANGE (device_ts) — günlük partition
device_commands    (command_id PK, vehicle_id, type, max_kph NULL,
                    status 'pending'|'sent'|'acknowledged'|'expired', attempts,
                    created_at, expires_at, next_attempt_at, last_sent_at NULL,
                    acked_at NULL, result NULL, reason NULL, correlation_id NULL,
                    trace_parent NULL, xmin)
```
`devices` 2.1 ile gelir; 2.3 `last_epoch`/`last_seq` (2.4'ten öne çekildi), throttle için son yayınlanan konum (`last_reported_lat/lon/at/locked`) ve `xmin` ekler. `telemetry_points` EF varlığı değildir: migration'da elle SQL ile yazılır, toplu ekleme tek `INSERT ... SELECT FROM unnest(@diziler)` ile yapılır. Partition'ları `telemetry.ensure_daily_partition(day)` fonksiyonu açar (DDL parametre alamadığı için ad `format('%I')` ile güvenle kurulur); `TelemetryPartitionMaintenance` açılışta (alım başlamadan önce) ve saatte bir dünden 7 gün sonrasına kadar çağırır. Partition'ı olmayan günün satırı `telemetry_points_default`'a düşer, ekleme hata vermez. `device_commands` 2.7 ile gelir: komut geçidinin hafızasıdır; `next_attempt_at` üzerinde yalnızca açık (`pending`/`sent`) komutları içeren kısmi indeks, dispatcher sorgusunu küçük tutar. Şifre ya da şifre hash'i tutulmaz: şifre araç ID'sinden türetilir, hash'i broker kendi Dynamic Security dosyasında saklar (K21). `telemetry_points` için günlük partition, eski verinin `DROP PARTITION` ile ucuzca silinmesini sağlar. (PostgreSQL'de partition'lı tabloda birincil anahtar partition anahtarını içermek zorundadır; bu yüzden `device_ts` anahtarda.)

---

## 11. MQTT topic'leri ve mesaj formatı

Topic'ler `v1/` ile versiyonlanır. `{id}` = vehicle ID (UUID).

| Topic | Yön | QoS | Retained | İçerik |
|---|---|---|---|---|
| `v1/scooters/{id}/telemetry` | cihaz → bulut | 1 | hayır | Periyodik konum, hız, batarya, kilit (yolculukta 2 sn, parkta 30 sn) |
| `v1/scooters/{id}/telemetry/batch` | cihaz → bulut | 1 | hayır | Çevrimdışı tampondan backfill (dizi) |
| `v1/scooters/{id}/events` | cihaz → bulut | 1 | hayır | `boot`, `lock_state_changed`, `battery_low`, `tamper_alarm` |
| `v1/scooters/{id}/status` | cihaz → bulut | 1 | **evet** | `{"online":true}`; LWT: `{"online":false}` |
| `v1/scooters/{id}/commands` | bulut → cihaz | 1 | hayır | `unlock`, `lock`, `set_speed_limit`, `beep` |
| `v1/scooters/{id}/commands/ack` | cihaz → bulut | 1 | hayır | Komut sonucu |

Telemetry aboneliği (yatay ölçeklenebilir):
```
$share/telemetry/v1/scooters/+/telemetry
$share/telemetry/v1/scooters/+/telemetry/batch
$share/telemetry/v1/scooters/+/events
$share/telemetry/v1/scooters/+/status
$share/telemetry/v1/scooters/+/commands/ack
```

**Neden telemetri için QoS 0 değil de 1?** Gerçek filolarda yüksek frekanslı konum genelde QoS 0'dır. Burada QoS 1 seçiyoruz çünkü (a) filo küçük, (b) backfill ve yolculuk rotası için kayıp istemiyoruz, (c) tekrar eden mesajı **bilerek** üretip çözmek projenin amaçlarından biri.

**Güvenlik (2.1, K21):** Anonim bağlantı kapalıdır. Kullanıcılar, roller ve ACL'ler Mosquitto'nun **Dynamic Security** eklentisiyle broker çalışırken yönetilir; dosya yazıp broker'ı yeniden başlatmak gerekmez. Eklenti MQTT üzerinden yönetilir: admin kullanıcısı `$CONTROL/dynamic-security/v1` topic'ine JSON komut yazar, cevap `.../response`'tan gelir.

- **Cihaz:** `username = vehicleId`, `password = Base64Url(HMACSHA256(ProvisioningSecret, vehicleId))`. Telemetry, `VehicleRegistered` eventini alınca cihazı broker'a ekler ve `devices` satırını yazar. Simülatör aynı sırla şifreyi kendisi hesaplar (`Telemetry.Contracts/Devices/DeviceCredentials`).
- **`device` rolü:** `%u` deseniyle yalnızca `v1/scooters/{kendi id}/{telemetry, telemetry/batch, events, status, commands/ack}` topic'lerine yazabilir; yalnızca kendi `commands` topic'ine abone olabilir. Joker (`+`, `#`) abonelik kapalıdır. Kendi `commands` topic'ine **yazamaz**: kilidi yalnızca bulut açar. Yasak bir yayın MQTT 5 PUBACK'te `NotAuthorized` (135) kodu alır ve düşürülür.
- **`telemetry-service` rolü:** Telemetry'nin kendi kullanıcısı (`telemetry`). Cihaz topic'lerine yalnızca `$share/telemetry/...` paylaşımlı abonelikle abone olabilir (Dynamic Security paylaşımlı aboneliği `$share/<grup>/` önekiyle birlikte eşleştirir), tüm `commands` topic'lerine yazabilir.
- **Admin:** Broker boş volume ile ilk açıldığında `MOSQUITTO_DYNSEC_PASSWORD` ile oluşturulur (en az 12 karakter). Rolleri ve servis kullanıcısını Telemetry açılışta "oluştur, varsa üzerine yaz" mantığıyla kurar (`BrokerBootstrapService`).

Mosquitto **2.1** gerekir: `%u` deseni Dynamic Security'de 2.1 ile geldi; `eclipse-mosquitto:2` etiketi hâlâ 2.0.x'tir. (Üretim notu: mTLS ile cihaz sertifikası; burada kapsam dışı.)

**Trace yayılımı:** MQTT 5'in **user properties** özelliğiyle komutlara `traceparent` eklenir, cihaz ack'te aynısını geri döner. Böylece "HTTP isteği → RabbitMQ → MQTT → cihaz → ack" tek bir trace olur. Uygulama (2.7): `DeviceCommandRequestedConsumer` MassTransit'in tüketim aktivitesinin kimliğini `device_commands.trace_parent`'a yazar; `CommandGateway` her yayında bu bağlamdan bir `command publish` (Producer) aktivitesi açıp onun `traceparent`'ını user property olarak ekler; simülatör aynı property'yi ack'e kopyalar; `CommandAckListener` ondan `command ack` (Consumer) aktivitesini başlatır.

**Komut geçidi (2.7):** Komutlar `v1/scooters/{id}/commands`'a QoS 1 ile gider; cevaplar `$share/telemetry/v1/scooters/+/commands/ack` aboneliğinden gelir. Ayrı bir bağlantı (`Telemetry:Commands:ClientId`) ve kalıcı oturum kullanılır; cihaz da kendi `commands` aboneliğini kalıcı oturumla açar, böylece kısa bir kopukluk sırasında yayınlanan komut yeniden bağlanınca teslim edilir. Ack, `commandId` ile eşleşir **ve** topic'teki araç komutun aracı olmalıdır; değilse reddedilir (`telemetry.commands.acks{outcome=VehicleMismatch}`).

### Örnek payload'lar

```jsonc
// v1/scooters/{id}/telemetry
{
  "v": 1,
  "epoch": 42, "seq": 18734,
  "ts": "2026-11-25T13:44:09.120Z",
  "lat": 40.99012, "lon": 29.02841, "accM": 6.5,
  "speedKph": 17.2, "heading": 184,
  "batteryPct": 63, "locked": false
}

// v1/scooters/{id}/commands
{
  "v": 1,
  "commandId": "0193a8f2-…",
  "type": "unlock",              // unlock | lock | set_speed_limit | beep
  "args": {},                     // set_speed_limit: { "maxKph": 10 }
  "issuedAt": "2026-11-25T13:44:10.000Z",
  "expiresAt": "2026-11-25T13:44:25.000Z",
  "ttlSeconds": 15
}

// v1/scooters/{id}/commands/ack
{
  "v": 1,
  "epoch": 42, "seq": 18735,
  "commandId": "0193a8f2-…",
  "result": "ok",                 // ok | rejected
  "reason": null,                 // expired | battery_empty | already_in_state | ...
  "ts": "2026-11-25T13:44:10.840Z"
}
```

Payload tipleri `Telemetry.Contracts/Mqtt/Payloads` içindedir (simülatör ve Telemetry aynı tipleri kullanır, alan adları `MqttPayloadsTests` ile korunur). Tüm payload'lar Telemetry'de şema doğrulamasından geçer; geçemeyen mesaj `telemetry.mqtt.invalid_total` metriğini artırır ve loglanır, hattı durdurmaz.

---

## 12. Redis kullanımı

Redis'teki her veri **türetilmiş** veridir ve PostgreSQL'den yeniden kurulabilir. Redis kaybolursa sistem yavaşlar ama veri kaybetmez.

| Anahtar | Tip | Sahibi | Amaç |
|---|---|---|---|
| `fleet:geo:available:{vehicleTypeId}` | GEO (sorted set) | Fleet | `GEOSEARCH ... FROMLONLAT lon lat BYRADIUS 500 m ASC` → yakındaki müsait araçlar |
| `fleet:vehicle:{id}` | Hash | Fleet | Listeleme için batarya, kod gibi özet bilgi |
| `fleet:geo:type_ids` | Set | Fleet | GEO seti olan araç tipleri; tip verilmeyen aramada hangi setlerin okunacağını söyler |
| `telemetry:vehicle:{id}:state` | Hash | Telemetry | Son konum, batarya, kilit, `(epoch, seq)`, `ts`. 2.3: commit'ten sonra `HSET`, sırayı veritabanı belirler; Lua ile last-writer-wins 2.4'te |
| `telemetry:last_seen` | Sorted set | Telemetry | Heartbeat watchdog |
| `telemetry:dedupe:{id}:{epoch}:{seq}` | String (TTL 10 dk) | Telemetry | Hızlı tekrar filtresi |
| `zones:vehicle:{id}:pending` | Hash | Zones | Bölge histerezis sayacı |

**GEO setinin güncellenmesi (K20):** Fleet kendi `VehicleStateChanged` eventini tüketir (`VehicleStateChangedConsumer`, Outbox → RabbitMQ → Inbox). Tüketici event içeriğine güvenmez; aracın satırını PostgreSQL'den yeniden okur: `available` ve konumu varsa `GEOADD` + hash (tek `MULTI/EXEC`), yoksa `ZREM` + `DEL`. Bu yüzden tekrar eden veya sırasız gelen eventler de Redis'i veritabanıyla aynı yere getirir. 2.3'ten beri konum değişikliği de `VehiclePositionChanged` ile gelir (`VehiclePositionChangedConsumer`: satırı günceller, aynı projeksiyonu çalıştırır). Park halindeki araçlar nadiren hareket ettiğinden yazma yükü çok düşüktür.

**Yeniden kurma:** Uygulama açılışında (migration ve seed'den sonra) `GeoIndexRebuildService` seti PostgreSQL'den baştan kurar. Her set geçici anahtara yazılır ve `RENAME` ile atomik olarak değiştirilir; arama hiçbir zaman yarım veya boş set görmez. Redis o anda yoksa uyarı loglanır, uygulama yine açılır. Bedeli: yeniden kurma sırasında işlenen bir durum değişikliği biraz eski anlık görüntüyle ezilebilir; aracın bir sonraki değişikliği veya bir sonraki açılış bunu düzeltir.

**Redis yoksa (K20):** `GET /vehicles/nearby` aynı soruyu PostGIS'e sorar (`ST_DWithin` + `ST_Distance`, `geography` üzerinde metre ile; kısmi GiST indeksi kullanılır). Bağlantı kopukken komutlar beklemeden hata verir (`BacklogPolicy.FailFast`), böylece yedeğe hemen geçilir. Her geçiş `fleet.nearby.fallbacks` metriğini artırır.

**Neden hem PostGIS hem Redis GEO?** PostGIS doğruluk ve karmaşık geometri (poligon, kural) için; Redis GEO ise saniyede çok kez sorulan basit "yarıçap içindeki noktalar" sorusu için. İkisi farklı problemleri çözüyor.

---

## 13. Outbox / Inbox

**Problem:** "Veritabanına yaz, sonra RabbitMQ'ya yayınla" iki ayrı sistemdir; arada uygulama çökerse event kaybolur (veya tersi sırada, olmamış bir şey için event gider).

**Outbox:** Event, iş verisiyle **aynı transaction'da** modülün `outbox_messages` tablosuna yazılır. Arka planda çalışan `OutboxProcessor<TDbContext>` tabloyu okur (`FOR UPDATE SKIP LOCKED`), MassTransit ile RabbitMQ'ya yayınlar ve `processed_at` işaretler. Sonuç: en az bir kez teslim.

```
outbox_messages (id PK, type, payload jsonb, occurred_at, trace_parent,
                 processed_at NULL, attempts, last_error NULL)
inbox_messages  (message_id, consumer, processed_at, PRIMARY KEY (message_id, consumer))
```

**Inbox:** Her tüketici, mesajı işlerken `inbox_messages`'a `(message_id, consumer)` ekler, aynı transaction'da iş verisini günceller. Unique ihlali = zaten işlenmiş → atla. Sonuç: tüketici tarafında etkili olarak tam bir kez işleme.

**Aggregate'ten outbox'a:** Aggregate'ler domain event biriktirir. `SaveChanges` sırasında bir EF Core interceptor bu eventleri integration event'e çevirip outbox'a ekler. Handler'lar hiçbir zaman doğrudan `IPublishEndpoint.Publish` çağırmaz.

**MassTransit topolojisi:** Her modülün tüketicileri kendi kuyruğuna bağlanır (`rentals.device-command-acknowledged`, `fleet.trip-started` ...). Retry: 3 kez artan aralıkla, sonra `_error` kuyruğu.

Neden MassTransit'in hazır EF outbox'ı değil: bkz. [K4](#19-kararlar-ve-ödünleşimler).

---

## 14. Gözlemlenebilirlik (OpenTelemetry)

- **Trace:** ASP.NET Core, HttpClient, EF Core/Npgsql, MassTransit, StackExchange.Redis için hazır enstrümantasyon. MQTT için kendi `ActivitySource`'umuz (`ScooterShare.Telemetry.Mqtt`); `traceparent` MQTT 5 user property ile taşınır. Outbox mesajı `trace_parent` saklar, böylece trace transaction sınırını aşar.
- **Metrik** (`Meter` başına modül):
  - `rentals.started`, `rentals.unlock_failed{reason}`, `rentals.unlock_ack_latency` (histogram)
  - `telemetry.mqtt.messages{topic}`, `duplicates_total`, `out_of_order_total`, `invalid_total`, `backfilled_total`
  - `telemetry.gps.fixes_rejected{reason}`, `telemetry.vehicles.online` (gauge)
  - `outbox.pending` (gauge), `outbox.publish_latency`
- **Log:** `ILogger` → OTel log exporter; yapılandırılmış, trace ID'li. PII (e-posta) maskelenir.
- **Geliştirme ortamı:** Tek konteyner **.NET Aspire Dashboard** OTLP alır; trace, metrik ve logları tek arayüzde gösterir. Üretimde aynı OTLP çıkışı Grafana/Tempo/Prometheus'a yönlendirilebilir, kod değişmez.

---

## 15. Test stratejisi (Testcontainers)

| Seviye | Ne | Araç |
|---|---|---|
| Birim | Domain mantığı: MDS durum makinesi, kiralama durum makinesi, fiyat hesabı, GPS filtreleri, `(epoch, seq)` karşılaştırma | xUnit, saf C#, `FakeTimeProvider` |
| Mimari | Modül sınırları: modüller birbirinin iç tiplerine erişmiyor, sadece Contracts; Telemetry monolite referans vermiyor | NetArchTest |
| Modül entegrasyon | Tek modül + gerçek PostgreSQL/PostGIS/Redis/RabbitMQ | Testcontainers, `WebApplicationFactory` |
| Telemetri entegrasyon | Gerçek Mosquitto'ya MQTTnet ile mesaj bas → Redis/DB'yi doğrula (tekrar, sırasızlık, LWT) | Testcontainers |
| Uçtan uca | Tüm sistem + simülatör kütüphanesi; senaryolar: mutlu yol, ack kaybı, geç ack, çevrimdışı bitirme, çift kiralama | Testcontainers, simülatör `ScooterDevice` sınıfı |

Testcontainers konteynerleri **test koleksiyonu başına bir kez** başlatılır (xUnit `ICollectionFixture`), testler arası izolasyon Respawn ile tabloları temizleyerek sağlanır. CI'da (GitHub Actions) Docker hazır olduğundan aynı testler çalışır.

**Zor problemler için zorunlu testler** (her biri ayrı test sınıfı, README'den link verilecek):
- `DoubleRentalRaceTests` — 50 paralel istek → 1 başarı
- `UnlockTimeoutTests` — ack hiç gelmez / tam deadline'da gelir / geç gelir → telafi kilidi
- `GpsDriftTests` — gürültülü nokta dizisi → reddedilen ve kabul edilen noktalar, sınırda histerezis
- `CommsLostTests` — LWT ile, heartbeat ile, yolculuk sırasında, çevrimdışı bitirme
- `MqttDuplicateAndOrderingTests` — aynı mesaj 3 kez, ters sıralı backfill → tek kayıt, doğru son durum

---

## 16. Klasör yapısı

```
E-scooter-sharing/
├── ARCHITECTURE.md
├── CLAUDE.md
├── README.md                      # İngilizce; demo, diyagramlar, zor problemlere linkler
├── LICENSE                        # MIT
├── ScooterShare.slnx
├── global.json                    # SDK sürümü sabit
├── Directory.Build.props          # nullable, warnings-as-errors, analyzers
├── Directory.Packages.props       # merkezi paket sürümleri
├── .editorconfig
├── .github/workflows/ci.yml
│
├── deploy/
│   ├── docker-compose.yml
│   ├── docker-compose.override.yml   # geliştirme portları
│   ├── mosquitto/
│   │   └── mosquitto.conf             # anonim kapalı + Dynamic Security; kullanıcılar volume'deki JSON'da (K21)
│   └── postgres/
│       └── init.sql                   # CREATE EXTENSION postgis; telemetry veritabanı
│
├── src/
│   ├── Bootstrapper/
│   │   └── ScooterShare.Api/          # Program.cs: modülleri kaydeder, host
│   │
│   ├── BuildingBlocks/
│   │   ├── ScooterShare.BuildingBlocks.Domain/          # Entity, AggregateRoot, DomainEvent, Result, strongly-typed ID
│   │   ├── ScooterShare.BuildingBlocks.Contracts/       # IIntegrationEvent, ortak değer tipleri (GeoPoint, Money)
│   │   └── ScooterShare.BuildingBlocks.Infrastructure/  # Outbox, Inbox, MassTransit, EF konvansiyonları, OTel, auth
│   │
│   ├── Modules/
│   │   ├── Identity/
│   │   │   ├── ScooterShare.Modules.Identity.Contracts/
│   │   │   └── ScooterShare.Modules.Identity/
│   │   ├── Fleet/
│   │   │   ├── ScooterShare.Modules.Fleet.Contracts/
│   │   │   └── ScooterShare.Modules.Fleet/
│   │   │       ├── Domain/            # Vehicle, VehicleState (MDS), durum makinesi
│   │   │       ├── Features/          # dikey dilimler: RegisterVehicle/, GetNearbyVehicles/ ...
│   │   │       │   └── GetNearbyVehicles/
│   │   │       │       ├── GetNearbyVehiclesEndpoint.cs
│   │   │       │       ├── GetNearbyVehiclesHandler.cs
│   │   │       │       └── GetNearbyVehiclesResponse.cs
│   │   │       ├── IntegrationEventHandlers/
│   │   │       ├── Infrastructure/    # FleetDbContext, konfigürasyonlar, Migrations/, Redis
│   │   │       ├── FleetModuleApi.cs  # IFleetModuleApi implementasyonu (internal)
│   │   │       └── FleetModule.cs     # AddFleetModule / MapFleetEndpoints (tek public tip)
│   │   ├── Zones/
│   │   │   ├── ScooterShare.Modules.Zones.Contracts/  # IZonesModuleApi, ZoneRuleEvaluation
│   │   │   └── ScooterShare.Modules.Zones/
│   │   │       ├── Domain/        # Zone, ZoneRule, GlobalRule, GeofencingRule, ZoneRuleResolver (NTS tipi yok)
│   │   │       ├── Evaluation/    # ZoneEvaluator (IZonesModuleApi), ZonesEvaluationOptions
│   │   │       ├── Features/EvaluateZone/  # GET /zones/evaluate
│   │   │       ├── Import/        # GBFS DTO'ları, GbfsGeofencingParser, ZoneImporter
│   │   │       ├── Infrastructure/ # ZonesDbContext, konfigürasyonlar (geom shadow property), Migrations/
│   │   │       ├── Seeding/       # kadikoy-geofencing-zones.json (gömülü kaynak), ZonesSeedService
│   │   │       └── ZonesModule.cs
│   │   ├── Rentals/
│   │   │   └── ScooterShare.Modules.Rentals.Contracts/  # 4.1'de açıldı: Billing'in dinlediği eventler; modül 4.2'de
│   │   ├── Billing/
│   │   │   ├── ScooterShare.Modules.Billing.Contracts/  # IBillingModuleApi, PriceQuote, PaymentAuthorized(/Failed)
│   │   │   └── ScooterShare.Modules.Billing/
│   │   │       ├── Domain/        # PricingPlan, Customer, PaymentMethod, Payment (durum makinesi)
│   │   │       ├── Payments/      # IPaymentProvider, FakePaymentProvider (sistem sınırı)
│   │   │       ├── IntegrationEventHandlers/  # UserRegistered, RentalRequested, RentalUnlockFailed, ReservationReleased
│   │   │       ├── Features/      # AddPaymentMethod, ListPaymentMethods
│   │   │       ├── Infrastructure/ Seeding/
│   │   │       └── BillingModule.cs, BillingModuleApi.cs
│   │   └── Notifications/ (aynı yapı)
│   │
│   ├── Services/
│   │   ├── ScooterShare.Telemetry/              # Worker + küçük HTTP API (rota sorgusu, sağlık)
│   │   │   ├── Features/                        # küçük HTTP API: ListDevices/ (simülatör için, K23)
│   │   │   ├── Mqtt/                            # bağlantı, abonelik, yeniden bağlanma, Dynamic Security istemcisi
│   │   │   ├── Provisioning/                    # broker rolleri (ACL), cihaz kullanıcısı üretimi
│   │   │   ├── IntegrationEventHandlers/        # VehicleRegisteredConsumer; Contracts/ altında monolit eventlerinin kopyaları (K22)
│   │   │   ├── Ingestion/                       # 2.3: $share abonelik → doğrulama → sınırlı kuyruk → toplu yazıcı (PG + Outbox) → Redis → MQTT ack (K24)
│   │   │   ├── Commands/                        # 2.7: DeviceCommand, CommandDispatcher (SKIP LOCKED, yeniden gönderme, süre dolumu), CommandGateway, CommandAckListener
│   │   │   ├── Connectivity/                    # LWT + heartbeat watchdog
│   │   │   └── Infrastructure/                  # TelemetryDbContext, Migrations/, TelemetryPartitionMaintenance; (2.4) Redis Lua script'leri
│   │   └── ScooterShare.Telemetry.Contracts/    # Telemetry eventleri + DeviceCommandRequested + MQTT payload DTO'ları
│   │
│   └── Tools/
│       └── ScooterShare.Simulator/              # Küçük host (yalnızca /health); sadece Telemetry.Contracts'a referans verir
│           ├── Devices/ScooterDevice.cs         # Tek sanal cihaz: bağlanma, LWT, retained status, telemetri, komutlar + yolculuk (testlerde de kullanılır)
│           ├── Devices/CommandProcessor.cs      # 2.7: komut kuralları — aynı commandId bir kez çalışır, süresi geçmişse `rejected: expired`
│           ├── Simulation/                      # Cihaz keşfi (GET /devices), cihaz başına kalıcı durum (epoch, konum)
│           ├── Behaviors/                       # (2.4+) GPS gürültüsü, kaos (kopma, tekrar, sırasızlık)
│           └── appsettings.json                 # cihaz sayısı, başlangıç alanı, aralıklar, kaos oranları
│
└── tests/
    ├── ScooterShare.ArchitectureTests/
    ├── ScooterShare.TestInfrastructure/         # Testcontainers fixture'ları, ortak yardımcılar
    ├── ScooterShare.Modules.Fleet.Tests/        # birim
    ├── ScooterShare.Modules.Fleet.IntegrationTests/
    ├── ... (her modül için aynı ikili)
    ├── ScooterShare.Telemetry.Tests/
    ├── ScooterShare.Telemetry.IntegrationTests/ # gerçek Mosquitto; simülatörün ScooterDevice'ı "cihaz" olarak kullanılır
    ├── ScooterShare.Simulator.Tests/
    └── ScooterShare.EndToEndTests/
```

**Neden modül başına iki proje (Contracts + implementasyon)?** Domain/Application/Infrastructure şeklinde dörde bölmek her modülü 4 projeye, toplamı 25+ projeye çıkarır ve sınır korumasına katkısı azdır. Asıl sınır **modüller arasındadır**; bunu `internal` + ayrı Contracts projesi + mimari testler zaten sağlar. Modül içi katmanlar klasörle ayrılır.

### Simülatör davranışları
- Hangi scooter'ları oynayacağını Telemetry'nin `GET /devices` ucundan öğrenir (30 sn'de bir, en fazla `MaxDevices`; K23). Her cihaz şifresini provisioning sırrından kendisi türetir (K21).
- Yeni bir scooter'ı başlangıç alanında (varsayılan: Kadıköy merkezli 1,5 km'lik daire) rastgele bir konuma park eder.
- Cihaz başına durum (`epoch` sayacı, konum, batarya) bir JSON dosyasında kalıcıdır (compose'da `simstate` volume'ü); her açılışta `epoch` 1 artar, böylece yeniden başlatma sonrası mesajlar eski sayılmaz (9.5).
- Bağlanırken `status` topic'ine retained `{"online":false}` LWT'si bırakır, bağlanınca retained `{"online":true}` ve bir `boot` olayı yayınlar, parkta 30 sn'de bir telemetri gönderir. Kapanırken kendisi `online:false` yayınlar (temiz DISCONNECT LWT'yi tetiklemez).
- `unlock` gelince yolculuk moduna geçer, rastgele bir rota boyunca 10-20 km/s hızla hareket eder ve 2 sn'de bir telemetri gönderir (kilit değişince raporu hemen gönderir); `set_speed_limit`'e uyar; `lock` ile durur. Komutları idempotent işler: son `RememberedCommands` (100) komutun cevabını durum dosyasında tutar, tekrar geleni çalıştırmadan aynı cevapla ack'ler (2.7).
- Kaos ayarları (`appsettings.json` ya da komut satırı): `AckDropRate`, `AckDelay` (2.7'de var), `DuplicateRate`, `ReorderRate`, `DisconnectRate`, `GpsNoiseM`, `GpsSpikeRate`. Böylece her zor problem demo sırasında canlı tetiklenebilir.
- `ScooterDevice` sınıfı uçtan uca testlerde de kullanılır: test kodu sanal cihazı doğrudan kontrol eder ("bu ack'i düşür": `DropNextAcks(n)`).

---

## 17. Docker Compose

| Servis | İmaj | Port (geliştirme) | Not |
|---|---|---|---|
| `postgres` | `postgis/postgis:17-3.5` | 5432 | `init.sql`: postgis eklentisi, `scootershare` ve `telemetry` veritabanları |
| `redis` | `redis:7-alpine` | 6379 | |
| `rabbitmq` | `rabbitmq:4-management` | 5672, 15672 | Yönetim arayüzü |
| `mosquitto` | `eclipse-mosquitto:2.1.4-alpine` | 1883 | `allow_anonymous false`, Dynamic Security; admin şifresi `MQTT_ADMIN_PASSWORD`, kullanıcılar `mosqdata` volume'ünde |
| `aspire-dashboard` | `mcr.microsoft.com/dotnet/aspire-dashboard` | 18888 (UI), 4317 (OTLP) | |
| `mailpit` | `axllent/mailpit` | 8025 (UI), 1025 (SMTP) | Bildirim e-postaları |
| `api` | (build) | 8080 | Modüler monolit |
| `telemetry` | (build) | 8081 | `profiles: [app, demo]`; cihaz kullanıcılarını üretir (2.1) |
| `simulator` | (build) | — | `profiles: [demo]`; cihazları Telemetry'den bulur (K23), durumu `simstate` volume'ünde |

`docker compose --profile demo up` → tüm sistem + kayıtlı her scooter için bir sanal cihaz (en fazla 50).

---

## 18. Yol haritası

Her adım **tek bir PR** boyutundadır, kendi testleriyle gelir ve "bitti" kriteri vardır. Bir adım bitmeden diğerine geçilmez.

### Kilometre taşları

| Kilometre taşı | Adımlar | Sonuç |
|---|---|---|
| **M1 — Temel sürüm** (şu anki hedef) | Faz 0 (0.1–0.6), Faz 1 (1.1–1.4), 2.1, 2.2, 2.3, 2.7, 3.1, 3.2, 4.1, 4.2, 4.3, 4.4, 4.6 | Kayıt ol → yakındaki scooter'ları gör → kirala → kilit açılsın → sür → bölge kontrolüyle bitir → ücret kesilsin. Simülatörle uçtan uca çalışır. Zor problemlerden **çift kiralama (9.1)** ve **onaysız kilit açma (9.2)** çözülmüş olur. |
| **M2 — Sağlamlaştırma** | 2.4, 2.5, 2.6, 2.8, 3.3, 4.5, Faz 5, Faz 6 | Tekrar/sırasız MQTT (9.5), GPS sapması (9.3), bağlantı kopması (9.4), rezervasyon, hız sınırı, bildirimler, gözlemlenebilirlik, rol tabanlı yetki, GBFS, kaos testleri, yük testi ve performans raporu, test kapsamı |
| **M3 — Dağıtım** | Faz 7 | Terraform tek komutla Kubernetes kümesini ve altyapıyı kurar; uygulama Helm ile dağıtılır; CI her birleşmede imajı üretir, tarar ve kümeye dağıtıp duman testini çalıştırır; çok replikada yarış/Outbox garantileri yük altında kanıtlanır; sistem Grafana dashboard'ları ve alarmlarla izlenir |

**M1 sonrası duraklama:** M1 tamamlandıktan sonra proje sahibi kodu baştan sona inceleyip anlayana kadar M2'ye başlanmaz. Bu yüzden M1'deki her adım, sonunda "bu adımda ne yapıldı, neden, nereye bakmalı" özetiyle teslim edilir.

M1'de bilinçli olarak eksik kalanlar (M2'de tamamlanacak): telemetri tekrar/sıra kontrolü sadece DB birincil anahtarıyla yapılır (Redis LWW yok), GPS filtresi yok (ham konum kullanılır, bitiş toleransı 3.2'de var), bağlantı takibi yok (araç hiç `non_contactable` olmaz), kiralama her zaman `instant` modda.

### Faz 0 — İskelet
| # | Adım | Bitti kriteri |
|---|---|---|
| 0.1 | Solution, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, MIT lisansı, README iskeleti | `dotnet build` uyarısız geçer |
| 0.2 | `docker-compose.yml` altyapı servisleri (postgres, redis, rabbitmq, mosquitto, aspire, mailpit) | `docker compose up` ile hepsi sağlıklı |
| 0.3 | `ScooterShare.Api` host'u, modül kayıt deseni, health check'ler, OpenAPI, OTel kurulumu | `/health` yeşil; trace Aspire'da görünür |
| 0.4 | BuildingBlocks: `Entity`, `AggregateRoot`, `Result`, strongly-typed ID, EF konvansiyonları (snake_case, şema başına migration geçmişi) | Birim testleri |
| 0.5 | Outbox + Inbox + MassTransit/RabbitMQ; deneme eventi ile uçtan uca | Testcontainers entegrasyon testi: event kaybolmuyor, tekrar işlenmiyor |
| 0.6 | Mimari testler + GitHub Actions CI | CI yeşil; kasıtlı sınır ihlali testi kırıyor |

### Faz 1 — Kimlik ve Araç
| # | Adım | Bitti kriteri |
|---|---|---|
| 1.1 | Identity: kayıt, giriş, JWT, refresh token rotasyonu | Entegrasyon testleri |
| 1.2 | Fleet: araç tipi, araç kaydı, seed verisi, `VehicleRegistered` | Entegrasyon testi |
| 1.3 | Fleet: MDS durum makinesi + durum geçmişi | Tüm geçişler için birim testleri, geçersiz geçiş reddediliyor |
| 1.4 | Fleet: Redis GEO yakındaki araçlar + açılışta yeniden kurma | `GET /vehicles/nearby` testi |

### Faz 2 — Telemetri ve Simülatör
| # | Adım | Bitti kriteri |
|---|---|---|
| 2.1 | Mosquitto: kimlik doğrulama, ACL, cihaz kullanıcısı üretimi | Başka cihazın topic'ine yazma reddediliyor (test) |
| 2.2 | Simülatör v1: bağlanma, LWT, retained status, periyodik telemetri | Mosquitto'da mesajlar görünür |
| 2.3 | Telemetry: alım hattı, doğrulama, Redis son durum, partition'lı tabloya yazma | Entegrasyon testi |
| 2.4 | Tekrar ve sıra kontrolü (`epoch`/`seq`, dedupe, Lua LWW), simülatöre `DuplicateRate`/`ReorderRate` | `MqttDuplicateAndOrderingTests` |
| 2.5 | GPS filtre hattı, simülatöre GPS gürültüsü | `GpsDriftTests` (Telemetry kısmı) |
| 2.6 | Bağlantı takibi (LWT + watchdog) → `VehicleCommunicationLost/Restored` → Fleet `non_contactable` | `CommsLostTests` (durum kısmı) |
| 2.7 | Komut geçidi: `DeviceCommandRequested` → MQTT, ack korelasyonu, yeniden gönderme, süre dolumu; simülatör komutları idempotent işler | Entegrasyon testi |
| 2.8 | Backfill: simülatör çevrimdışı tampon + batch topic | Rota boşluksuz |

### Faz 3 — Bölgeler
| # | Adım | Bitti kriteri |
|---|---|---|
| 3.1 | Zones: PostGIS şeması, GBFS `geofencing_zones.json` içe aktarma, örnek Kadıköy bölgeleri | İçe aktarma testi |
| 3.2 | `IZonesModuleApi.EvaluateAsync`: öncelik, araç tipi, global kurallar, GPS toleransı | Sınır ve çakışma birim/entegrasyon testleri |
| 3.3 | Yolculuk sırasında değerlendirme + histerezis → `set_speed_limit` komutu | `GpsDriftTests` (sınır kısmı) |

### Faz 4 — Kiralama ve Ödeme
| # | Adım | Bitti kriteri |
|---|---|---|
| 4.1 | Billing: fiyat planları, sahte ödeme sağlayıcısı, provizyon/bırakma, idempotency | Entegrasyon testleri |
| 4.2 | Rentals: `POST /rentals`, başlangıç bölge kontrolü (K15), unique indeksler, `Idempotency-Key`, `PaymentPending` → `UnlockPending` | `DoubleRentalRaceTests`, başlangıç izni yoksa `422` testi |
| 4.3 | Kilit açma akışı, `UnlockTimeoutSweeper`, xmin concurrency, geç ack telafisi | `UnlockTimeoutTests` |
| 4.4 | Sürüşü bitirme: bölge kontrolü, kilit komutu, çevrimdışı bitirme | `CommsLostTests` (yolculuk kısmı) |
| 4.5 | Rezervasyon modu (10 dk tutma) + süre dolumu | Entegrasyon testi |
| 4.6 | Billing: `TripEnded` → tahsilat + fatura | Fiyat hesabı birim testleri |

### Faz 5 — Bildirim ve Gözlemlenebilirlik
| # | Adım | Bitti kriteri |
|---|---|---|
| 5.1 | Notifications: şablonlar, Mailpit'e e-posta, tekrar deneme | E-posta Mailpit'te görünür |
| 5.2 | MQTT üzerinden trace yayılımı + özel metrikler | Aspire'da HTTP→RabbitMQ→MQTT→ack tek trace |
| 5.3 | Güvenlik: rol tabanlı yetki (`rider`/`operator` claim'leri, policy'ler), operatör araç kayıt endpoint'i (K16'yı kapatır), giriş ve `POST /rentals` için rate limiting, OWASP API Top 10 kontrol listesi | `AuthorizationTests`: sürücü operatör uç noktasına `403` alır; limit aşımında `429` |

### Faz 6 — Cila (portfolyo)
| # | Adım | Bitti kriteri |
|---|---|---|
| 6.1 | GBFS v3 `vehicle_status.json` ve `geofencing_zones.json` uç noktaları | Resmi GBFS validator'ından geçer |
| 6.2 | Uçtan uca kaos senaryoları (simülatör ile) | `EndToEndTests` yeşil |
| 6.3 | README: mimari diyagram, "zor problemler" bölümü (testlere link), demo GIF'i, tek komutla çalıştırma | |
| 6.4 | Performans: k6 yük testi (1000 sanal scooter + eşzamanlı kiralama), darboğaz analizi (`EXPLAIN ANALYZE`, OTel trace'leri), en az bir iyileştirme ve önce/sonra ölçümü | `docs/performance.md`'de p95 gecikme ve throughput tablosu; k6 eşikleri (thresholds) CI'da elle tetiklenen iş olarak çalışır |
| 6.5 | Test kapsamı: CI'da kapsama raporu (coverlet + ReportGenerator), README'de rozet | Rapor CI artifact'ı olarak üretilir; domain projelerinde kapsama eşiği tutar |

### Faz 7 — Dağıtım (Kubernetes + Terraform)

M2'den sonra başlar. Hedef ortam **yerel bir kind kümesidir** (K18); bulut sağlayıcı yalnızca ayrı bir Terraform ortamı olarak eklenebilir.

| # | Adım | Bitti kriteri |
|---|---|---|
| 7.1 | Üretim imajları: multi-stage, non-root, küçük taban imaj; CI'da GHCR'a push + Trivy imaj taraması | Kritik açık varsa CI kırılır; imajlar commit SHA ile etiketlenir |
| 7.2 | Helm chart: Api, Telemetry, Simulator; liveness `/health/live`, readiness `/health`; ConfigMap/Secret; migration ayrı Kubernetes `Job` olarak (K13'ün bedelini kapatır) | `helm install` sonrası tüm pod'lar `Ready`; `helm lint` CI'da |
| 7.3 | Terraform: kind kümesi, namespace'ler, altyapı Helm release'leri (PostgreSQL+PostGIS, Redis, RabbitMQ, Mosquitto), uygulama release'i; state yerelde | Boş makinede `terraform apply` → duman testi yeşil; `terraform destroy` temiz siler |
| 7.4 | CD: GitHub Actions'ta kind kümesi + `terraform apply` + uçtan uca duman testi; `main`'e birleşmede otomatik | Her birleşmede pipeline kümeyi kurar, dağıtır, test eder, yıkar |
| 7.5 | Ölçekleme: API 3 replika + HPA; k6 senaryosu çok replikada çalışır | Yük altında çift kiralama = 0, kaybolan event = 0, iki kez işlenen event = 0 (testle doğrulanır) |
| 7.6 | İzleme: kümede OTel Collector → Prometheus (metrik), Loki (log), Tempo (trace), Grafana; projeye özel 3 dashboard (kiralama akışı, Outbox/Inbox, MQTT alımı) ve 3 alarm kuralı (ör. Outbox birikmesi, unlock zaman aşımı oranı, MQTT mesaj düşüşü); dashboard ve alarmlar repoda kod olarak (K19) | k6 yükü sırasında en az bir alarm gerçekten tetiklenir; bir isteğin trace'i Grafana'da log ve metrikle birlikte bulunur; dashboard ekran görüntüleri README'de |

---

## 19. Kararlar ve ödünleşimler

| # | Karar | Neden | Bedeli |
|---|---|---|---|
| **K1** | **.NET 10 (LTS)**, .NET 9 değil | .NET 9 bir STS sürümüydü ve desteği 10 Kasım 2026'da sona erdi. .NET 10 LTS (Kasım 2028'e kadar destek). Portfolyoda desteklenmeyen bir runtime kötü sinyal verir. | Yok denecek kadar az; API'ler büyük ölçüde aynı. Onaylandı (25.11.2026). |
| **K2** | Modüler monolit + ayrı Telemetry servisi | Tutarlılık gerektiren iş mantığı tek süreçte (basit transaction'lar), yük profili farklı olan kısım ayrı | İki deploy birimi |
| **K3** | Modüller arası eventler de RabbitMQ'dan geçer (in-process bus yok) | Tek mesajlaşma modeli; modül ileride servise ayrılırsa kod değişmez; Telemetry ile aynı altyapı. Süreç içi (in-memory) transport 01.12.2026'da değerlendirildi ve geri alındı: bellek kuyruğu çökmede mesajı kaybeder, Outbox satırı ise "gönderildi" işaretlenmiş olur, yani "event kaybolmuyor" garantisi bozulur | Birkaç ms gecikme; RabbitMQ testlerde zorunlu |
| **K4** | Kendi Outbox/Inbox'ımız (modül başına), MassTransit'in EF outbox'ı değil | Her modülün kendi `DbContext`'i ve şeması var; deseni açıkça göstermek portfolyo için değerli ve test edilebilir | Bakımı bize ait (~300 satır) |
| **K5** | Kiralama orkestrasyonu aggregate + tüketiciler (MassTransit saga değil) | Durum makinesi domain'de, saf birim testiyle test edilir; zaman aşımı DB'de, ek scheduler yok | Saga'nın hazır özelliklerini kendimiz yazıyoruz |
| **K6** | Çift kiralama: kural `Rental` aggregate'inde (domain), atomik zorlama `rentals` şemasındaki kısmi unique indekste (güvenlik ağı); Redis kilidi yok | Kural koddan görünür ve birim testlidir; `Fleet` şemasına dokunmadan atomiklik yalnızca `rentals` tablosunda sağlanabilir | Hata kodu ayrıştırma (23505); kural iki yerde (domain + indeks) |
| **K7** | MassTransit **8.x**'te sabit | MassTransit v9 ticari lisansa geçti; v8 Apache 2.0. Açık kaynak proje için lisans temiz kalmalı | v8'in güncelleme ömrü sınırlı; mesajlaşma `BuildingBlocks.Infrastructure` arkasında soyutlandığı için ileride Wolverine veya düz RabbitMQ.Client'a geçiş mümkün |
| **K8** | MediatR, AutoMapper yok | Her ikisi de ticari lisansa geçti; ayrıca minimal API + düz handler sınıfları yeterli | Elle eşleme kodu |
| **K9** | Telemetri QoS 1 | Backfill güvenilirliği + tekrar problemini bilerek üretmek | Gerçek ölçekte QoS 0 tercih edilirdi (dokümante) |
| **K10** | Modül başına 2 proje | Sınır korumasının asıl yeri modüller arası | Modül içi katman ihlallerini derleyici değil code review yakalar |
| **K11** | Kod, yorumlar, commit'ler ve README İngilizce; mimari dokümanlar Türkçe | Portfolyonun uluslararası okunabilirliği | İki dil |
| **K12** | JWT, simetrik anahtarla (HS256) imzalanır; anahtar `Auth:Jwt:SigningKey` ile gelir, repoda yalnızca geliştirme değeri vardır | Tek bir API var ve token'ı yalnızca o doğruluyor (Telemetry'nin ihtiyacı yok). Asimetrik imza (RS256) ancak token'ı başka servisler doğrulayacaksa gerekir | Anahtarı bilen token üretebilir; ileride başka bir servis doğrulayacaksa RS256'ya geçilir |
| **K13** | EF migration'ları uygulama açılışında otomatik uygulanır (`ModuleMigrationService`), modül başına kendi şemasında | `docker compose up` ile tek komutla çalışan demo hedefi; ayrı bir migration adımı gerekmez | Birden çok API örneği aynı anda açılırsa yarışabilir; üretimde migration ayrı bir adım olmalı |
| **K14** | Daha önce değiştirilmiş (rotate edilmiş) bir refresh token tekrar sunulursa kullanıcının **tüm** aktif refresh token'ları iptal edilir | Değiştirilmiş token'ı yalnızca çalınmış bir kopya sunar; gerçek istemci yeni token'ı tutar. `refresh_tokens` tablosunda "aile" sütunu olmadığı için kullanıcı bazında iptal edilir | Başka cihazdaki oturumlar da düşer; tekrar giriş gerekir. Aynı token'ı eşzamanlı gönderen yarışta kaybeden 401 alır |
| **K15** | Başlangıç bölge kontrolü (`ride_start_allowed`) senkron okumayla yapılır: `Rentals` → `IZonesModuleApi.EvaluateAsync`; izin yoksa kiralama kaydedilmez, `422` döner | Kullanıcı "başladı" görüp sonradan düşmez; okuma arayüzü modül kuralına uyar; telafi gerekmez | Rentals, Fleet ve Zones'a okuma bağımlılığı alır; aracın son konumu `IFleetModuleApi`'den gelir (varsayım, 4.2'de netleşir) |
| **K16** | Araç kaydı (1.2) yalnızca seed ile: `Fleet:Seed:Enabled` sadece Development'ta açık; HTTP "araç ekle" endpoint'i yok | Identity'de rol/yetki modeli yok; endpoint açılırsa her müşteri araç kaydedebilir. Seed de `Vehicle.Register` üzerinden gider, `VehicleRegistered` gerçek kayıtla aynı yoldan yayınlanır | Production'da araç eklemenin yolu yok; operatör API'si rol/yetki modeliyle birlikte eklenecek (proje sahibiyle kararlaştırıldı, 01.12.2026) |
| **K17** | MDS durum makinesi §5 diyagramına sadık; MDS 2.0'dan iki geçiş eklendi (`available → non_operational: off_hours`, `non_contactable → reserved: comms_restored`). `on_trip` iken `comms_lost` durumu **değiştirmez**, sadece `is_contactable=false` (MDS buna `non_contactable`'a geçişle izin verir). `missing`, `elsewhere` ve `unspecified` kullanılmaz | Eklenen iki geçiş diyagramdaki boşlukları kapatır (`on_hours` dönüşü vardı ama gidişi yoktu; rezerve araç bağlantı kopunca rezervasyonunu kaybediyordu). `on_trip`'te kalmak yolculuğu ve ücretlendirmeyi kesintisiz tutar (§9.4) | MDS `/events` raporunda yolculuk sırasındaki iletişim kaybı ayrı bir durum geçişi olarak görünmez. İki geçiş MDS micromobility geçiş tablosunda doğrulandı (proje sahibiyle kararlaştırıldı, 04.12.2026) |
| **K18** | Proje, proje sahibinin yetkinlik hedeflerini (§1 tablosu) kapatacak şekilde genişletildi: zorunlu yük testi ve performans raporu (6.4), test kapsamı (6.5), rol tabanlı yetki (5.3) ve yeni **M3 — Dağıtım** (Faz 7: Helm, Terraform, CD). Kubernetes hedefi yerel **kind** kümesi | Her alanın çalışan kod + testle gösterilmesi, sadece adının geçmesinden daha değerli. kind ücretsizdir, CI'da da çalışır ve aynı Helm chart/Terraform kodu bulut kümesine taşınabilir. M1 kapsamı ve sırası değişmedi | Yol haritası 6 adım uzar (M3); gerçek bulut ortamı (yönetilen veritabanı, ingress, DNS) gösterilmez — istenirse ayrı bir Terraform ortamı olarak eklenir (proje sahibinin isteğiyle, 04.12.2026) |
| **K19** | Kümede kalıcı izleme (7.6): uygulamalar OTLP ile **OTel Collector**'a yollar; Collector metrikleri Prometheus'a, logları Loki'ye, trace'leri Tempo'ya dağıtır; Grafana hepsini tek yerde gösterir. Dashboard'lar ve alarm kuralları repoda dosya olarak durur (`deploy/observability/`). Aspire Dashboard sadece geliştirmede kalır | Aspire veriyi bellekte tutar, alarm ve kalıcılık yoktur. Uygulama kodu değişmez: sadece OTLP adresi Collector'a çevrilir, arka uç değiştirilebilir kalır. Bu dörtlü sektörde yaygın standarttır | Kümede 5 ek bileşen (bellek tüketimi). Grafana, Loki ve Tempo **AGPLv3** lisanslıdır: repoya kopyalanmaz, kod olarak bağımlılık değildir; değiştirilmeden ayrı konteyner olarak çalıştırılır, bu yüzden repo MIT kalır. Prometheus ve OTel Collector Apache 2.0 (proje sahibinin isteğiyle, 04.12.2026) |
| **K20** | Fleet'in Redis GEO okuma modeli, Fleet'in **kendi** `VehicleStateChanged` eventini tüketerek güncellenir; tüketici aracın satırını yeniden okur. Redis erişilemezse `GET /vehicles/nearby` PostGIS'e düşer | Outbox, değişiklik commit olduktan sonra eventin yayınlanmasını garanti eder; `SaveChanges` sonrası doğrudan Redis yazısı süreç çökerse kaybolurdu. Satırı yeniden okumak tekrar/sıra sorununu ortadan kaldırır. PostGIS yedeği §12'deki "Redis kaybolursa sistem yavaşlar ama veri kaybetmez" sözünü kodla tutar | Harita milisaniyeler değil, RabbitMQ gecikmesi kadar geride kalabilir; her durum değişikliği bir mesaj daha demektir. Redis yokken her arama PostgreSQL'e gider (`fleet.nearby.fallbacks` ile izlenir) (proje sahibinin seçimi, 05.12.2026) |
| **K21** | MQTT kimlik doğrulama ve ACL için Mosquitto **Dynamic Security** eklentisi (2.1+); cihaz şifresi `Base64Url(HMACSHA256(ProvisioningSecret, vehicleId))` ile **türetilir**. Telemetry, `VehicleRegistered`'ı alınca cihazı broker'a ekler | Seed araç ID'leri rastgele (UUIDv7), elle üretilen `passwd` dosyası yeni araçta broker'ın yeniden yüklenmesini isterdi. Dynamic Security kullanıcıları çalışma anında ekler, `%u` deseniyle tek bir `device` rolü tüm cihazlara yeter. Türetilmiş şifre sayesinde simülatör şifreyi kimseye sormadan hesaplar, hiçbir yerde şifre saklanmaz | Sırrı bilen her cihazın şifresini hesaplayabilir (ana anahtar gibi korunmalı; gerçekte fabrikada cihaz başına rastgele kimlik veya sertifika olur). Telemetry'nin admin şifresi broker'ın tamamını yönetebilir. Telemetry kuyruğu oluşmadan önce yayınlanmış `VehicleRegistered` eventleri kaybolur; eski bir geliştirme veritabanı için `docker compose down -v` gerekir (proje sahibinin seçimi, 06.12.2026) |
| **K22** | Telemetry, monolit eventlerini kendi kopyalarıyla alır: kopya `public`'tir ve yayıncının adlarını taşır (`[EntityName]` + `[MessageUrn]`, ör. `ScooterShare.Modules.Fleet.Contracts:VehicleRegistered`) | Telemetry monolitin hiçbir projesine (başka modülün `.Contracts`'ı dahil) referans veremez; MassTransit CLR tipine değil exchange adına ve mesaj URN'üne bakar. Kopya `public` olmalı: MassTransit public olmayan mesaj tipini geçici sayar ve exchange'i `durable=false` açar, bu da Fleet'in aynı exchange'i `durable=true` açmasını RabbitMQ'da reddettirip yayını kilitler | Alan listesi iki yerde; uyumu `VehicleRegisteredProvisioningTests` (ayrı bir bus Fleet'in gerçek tipini yayınlar) korur. Event şeması zaten yalnızca büyüyebildiği için (CLAUDE.md) kopya eski kalsa da bozulmaz |
| **K23** | Simülatör hangi scooter'ları oynayacağını Telemetry'nin `GET /devices` ucundan öğrenir | Seed araç ID'leri rastgele (UUIDv7); simülatör monolite veya veritabanına bağlanamaz (yalnızca `Telemetry.Contracts`, mimari testle korunur). Listeyi zaten tutan tek yer Telemetry'nin `devices` tablosu. Liste sır içermez: şifre yalnızca provisioning sırrıyla türetilir | Telemetry'de kimlik doğrulamasız bir iç uç; üretimde iç ağda kalmalı. Yeni araç en geç bir keşif aralığı (30 sn) sonra simüle edilir |
| **K24** | Telemetri mesajlarının MQTT ack'i (PUBACK) **elle**, toplu yazmanın PostgreSQL commit'inden sonra gönderilir; alım bağlantısı kalıcı oturum (`CleanStart=false`, `SessionExpiry` 1 sa) ve `$share/telemetry/...` aboneliği kullanır | Otomatik ack'te mesaj, işlenmeden önce broker'dan silinir; süreç tam o anda ölürse mesaj kaybolur. Commit sonrası ack ile çökme yalnızca tekrar üretir, onu da tablonun birincil anahtarı (`ON CONFLICT DO NOTHING`) yutar. Kalıcı oturum sayesinde Telemetry kapalıyken (deploy, çökme) gelen QoS 1 mesajlar broker'da bekler (`TelemetryIngestionTests.Ingest_WhenServiceWasDown_...`). MQTT 5 PUBACK'leri geliş sırasıyla ister; bu yüzden geçersiz mesajlar da kuyruktan geçer ve sırası gelince ack'lenir | Ack'ler bir parti (en fazla `BatchSize`) gecikir; broker'ın uçuştaki mesaj sınırı (`max_inflight_messages`) alım hızını sınırlar. Kuyruk dolarsa alım döngüsü bekler (geri basınç). Abonelik kurulmadan cihazın yayını broker'da `NoMatchingSubscribers` ile düşer; `/health`'teki `mqtt-ingestion` kontrolü abonelik kurulana kadar sağlıksız döner (hazır olma sondası buna bakmalı). Veritabanı uzun süre yoksa mesajlar broker'da birikir; oturum süresi (1 sa) aşılırsa kaybolur |
| **K25** | Komut geçidi veritabanı tabanlıdır: `device_commands` satırı hem iş listesi hem durumdur; `CommandDispatcher` her `PollInterval`'da (200 ms) vadesi gelen satırları `FOR UPDATE SKIP LOCKED` ile kilitler, yayınlar / yeniden yayınlar / süresini doldurur. Ack işleyicisi aynı satırı `FOR UPDATE` ile kilitler | Bellek içi zamanlayıcı yeniden başlatmada komutları kaybederdi; RabbitMQ delayed-message eklentisi ek bir bileşen olurdu. `SKIP LOCKED` ile birden çok Telemetry replikası aynı komutu iki kez göndermez ve birbirini beklemez. Süre dolumu ile geç gelen ack aynı anda olursa satır kilidi sıraya koyar: ikinci gelen birincinin sonucunu görür (`AfterExpiry`) | Boşta da 200 ms'de bir sorgu (kısmi indeks sayesinde ucuz). Yayın commit'ten önce yapılır; commit başarısız olursa komut bir kez daha gider (cihaz `commandId` ile idempotent olduğu için güvenli). Komut gecikmesi en fazla bir yoklama aralığıdır |
| **K26** | Bölge içe aktarma dosyanın tamamını tek transaction'da değiştirir (sil + yaz); en son dosyanın SHA-256'sı `zone_imports`'ta tutulur, aynı dosya atlanır. Dosya önce tamamen doğrulanır, sonra silinir. Poligon domain sınıfında değil, `Zone`'un EF shadow property'si (`geom`) olarak Infrastructure'da durur | GBFS beslemesi her zaman tam listedir; satır bazlı birleştirme (hangi bölge değişti?) bölge kimliği olmayan bir formatta tahmine dayanırdı. Tek transaction, okuyanın yarım değişmiş bir set görmesini engeller. CLAUDE.md NTS tiplerini Infrastructure'a sınırlar; "nokta içinde mi?" sorusunu zaten PostGIS cevaplar (3.2) | Her içe aktarmada bölge ID'leri değişir; bölgeye ID ile bağlı veri (ör. ihlal kaydı) tutulursa adla ya da yeni bir kimlik alanıyla eşlenmeli. Geometriyi C#'ta okumak gerekirse `EF.Property<MultiPolygon>` kullanılır |
| **K27** | Bölge değerlendirmesinde GPS toleransı yalnız `ride_end_allowed` için uygulanır ve "çember içinde öncelik boyaması" ile tam hesaplanır: toleranslı çemberin herhangi bir parçasında kesin değerlendirme bitişe izin veriyorsa bitiş serbesttir. Hiç bölge içe aktarılmamışsa her şey serbesttir (`not_configured`) | §9.3'teki iki kural (izinli bölgeye yakın dış nokta, yasak bölgenin kenarına yakın iç nokta) tek bir tanıma iner; "en yakın izinli bölge t metre içinde mi?" gibi kısayollar iç içe bölgelerde yanlış cevap verir (Rıhtım ortası, çevresindeki hizmet alanına mesafesi 0 olduğu için serbest görünürdü). Geometri işlemleri PostGIS'te (`geography` ile metre), sıralama mantığı domain'de kalır. GBFS'te bölge yoksa kısıt da yoktur; kural yokken her sürüşü reddetmek, içe aktarma unutulunca sistemi kilitlerdi | İki sorgu (aday bölgeler + kurallar) ve bellekte NTS `Difference`. Kenar paylaşan bölgelerde kayan nokta kırıntısı eşik (`MinOverlapAreaDeg2`) ile yok sayılır. Kural yokken serbest bırakmak riskli olduğundan `zones.evaluations{source=NotConfigured}` metriği ve uyarı logu var |
| **K28** | Ön provizyon "bir kiralama = bir `payments` satırı" ile korunur (`rental_id` UNIQUE) ve sağlayıcıya her para hareketi `"{rentalId}:authorize"` / `"{rentalId}:release"` idempotency anahtarıyla gider. Tüketici sağlayıcıyı Inbox transaction'ının içinde çağırır; sonuç aynı transaction'da kaydedilir. Fiyat planında `vehicle_type_id` NULL = varsayılan plan | Aynı event iki kez gelirse Inbox atlar; farklı EventId ile gelirse tüketici mevcut satırı görür; ikisi aynı anda gelirse unique indeks / `xmin` ikinciyi düşürür, yeniden denemede satır görülür. Sağlayıcı cevap verdikten sonra süreç çökerse transaction geri alınır, yeniden denemede aynı anahtar aynı provizyonu döndürür: kart iki kez bloke olmaz. Araç tipi ID'leri ortama göre rastgele olduğundan seed bir tipe bağlanamaz; varsayılan plan bunu çözer | Sağlayıcı çağrısı süresince DB transaction'ı açık kalır (sahte sağlayıcıda ~200 ms; gerçek sağlayıcıda zaman aşımı kısa tutulmalı). Eşzamanlı iki kopya sağlayıcıyı iki kez çağırabilir; anahtar sayesinde etki tektir (`PaymentAuthorizationTests` bunu `ReleasesOf == 1` ile ölçer). Sağlayıcının kendi anahtar saklama süresi (gerçekte ~24 saat) bu korumanın sınırıdır |

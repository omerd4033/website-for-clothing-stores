# Mimari Plan

## Genel görünüm

```
            ┌──────────── Caddy (HTTPS, sıkıştırma, statik cache) ────────────┐
            │                                                                  │
   tarayıcı ─┤  /            → web  (Next.js, App Router, SSR/ISR)               │
            │  /api, /hubs  → api  (ASP.NET Core 10)                            │
            │  /media       → api  (yerel disk, uzun cache başlıkları)          │
            └──────────────────────────────────────────────────────────────────┘
                                    │
                    ┌───────────────┼────────────────┐
                PostgreSQL 17     Redis (ops.)    /data/media (IStorage)
```

## Backend katmanları (`src/`)

| Proje | İçerik | Bağımlılık |
|---|---|---|
| `Magaza.Domain` | Varlıklar (Product, Variant, StockMovement, Order, Sale, Coupon, Cart…), enum'lar, domain kuralları (fiyat/indirim hesabı, sipariş durum geçişleri) | yok |
| `Magaza.Application` | Use-case servisleri, DTO'lar, FluentValidation doğrulayıcıları, arayüzler (`IAppDbContext`, `IStorage`, `IPaymentProvider`, `IEmailSender`, `IRealtimeNotifier`, `ICurrentUser`) | Domain |
| `Magaza.Infrastructure` | EF Core + Npgsql, Identity, JWT/refresh token, yerel disk depolama, ImageSharp ile küçültme, konsol e-posta, ödeme sağlayıcıları (Kapıda/Havale), BackgroundService işleri (rezervasyon süresi, az stok taraması) | Application |
| `Magaza.Api` | Minimal API uç noktaları, policy'ler, rate limit, output cache, SignalR hub'ları, Serilog, OpenAPI | Infrastructure |
| `tests/Magaza.Tests` | xUnit birim testleri + Testcontainers/yerel PostgreSQL ile entegrasyon ve **eşzamanlılık** testleri | hepsi |

## Kritik tasarım kararları

**Fazla satışı imkânsız kılmak.** Stok düşüşü tek bir koşullu SQL ifadesiyle transaction içinde yapılır:
`UPDATE variants SET stock = stock - @q WHERE id = @id AND stock - reserved >= @q`.
Etkilenen satır sayısı 0 ise satış reddedilir. Varyantta ayrıca `xmin` concurrency token'ı tutulur; ORM üzerinden yapılan diğer güncellemeler de korunur. Her hareket `StockMovement` tablosuna yazılır (tür, miktar, kullanıcı, referans).

**Online rezervasyon.** Sipariş oluşturulurken stok `reserved` alanına alınmaz; doğrudan düşülür. Kapıda ödeme ve havalede ödeme sonradan gelir. İptal veya iadede stok geri eklenir. Havale siparişlerinde 48 saat içinde ödeme gelmezse BackgroundService siparişi iptal eder ve stoğu iade eder.

**Yetki.** Policy'ler: `Yonetim` (Yönetici), `Kasa` (Yönetici+Kasiyer), `MaliyetGor` (yalnız Yönetici). Müşteri uçları her sorguyu `UserId == currentUser` ile filtreler; id ile erişimde sahiplik kontrol edilir (yoksa 404). Maliyet ve kâr alanları ayrı DTO'larda tutulur, kasiyere hiç serileştirilmez.

**Sepet.** Girişsiz kullanıcıda sepet kimliği bir çerezde tutulur (`cart_id`, sunucu tarafı). Girişte misafir sepeti kullanıcı sepetiyle birleştirilir.

**Anlık güncelleme.** `StockHub` (herkese açık; ürün grubuna abone olunur) ve `AdminHub` (Kasa policy'si). Domain olayı → `IRealtimeNotifier`. Yeniden bağlanınca istemci son değişiklikleri tekrar çeker. Redis backplane yapılandırmayla açılır (`Redis:Connection`).

**Cache.** Katalog listesi/detay → output cache (60 sn, etiketle tahliye). Stok ve fiyat → ayrı, cache'siz `/api/catalog/stock?ids=` ucu; istemci bunu birleştirir. Görseller → `Cache-Control: public, max-age=31536000, immutable` (içerik hash'li dosya adı).

**Görseller.** Yüklemede ImageSharp ile 3:4 oranlı 3 boyut (400/800/1200 px, WebP) üretilir; `IStorage` arkasında yerel diske yazılır.

## Frontend (`web/`)

Next.js App Router + Tailwind. `(magaza)` route grubu: SSR/ISR, SEO metadata, sitemap. `yonetim/` route grubu: istemci bileşenleri, POS, barkod. API tipleri `openapi-typescript` + `openapi-fetch` ile `/openapi/v1.json` belgesinden üretilir. Barkod okuma `BarcodeDetector` ile yapılır, yoksa `@zxing/browser` kullanılır; USB okuyucu klavye gibi davrandığından hızlı tuş dizisi + Enter dinlenir. EAN-13 etiketleri `jsbarcode` ile yazdırılır.

## Aşamalar

1. Çözüm iskeleti, Domain, EF modeli, migration, Identity+JWT, sağlık kontrolü → derle, test
2. Katalog + varyant + stok + görsel → eşzamanlılık testi
3. Sepet, kupon, sipariş, ödeme soyutlaması, POS satış/iade
4. Raporlar, audit log, SignalR, arka plan işleri
5. Next.js mağaza
6. Next.js yönetim + POS + barkod
7. Docker Compose, Caddy, yedek, README
8. k6 yük testi ve rapor

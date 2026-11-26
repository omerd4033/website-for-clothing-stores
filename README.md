# Atölye — mağaza yönetimi, kasa ve online mağaza

Bir kıyafet mağazası için tek sistem: mağaza içi kasa (POS) ve stok yönetimi ile müşterilerin alışveriş yaptığı
online mağaza aynı veritabanını ve aynı stoğu paylaşır. Arayüz Türkçedir.

- **Backend:** ASP.NET Core 10 (temiz mimari: Domain / Application / Infrastructure / Api), EF Core + PostgreSQL,
  Identity + JWT (access + refresh token), SignalR, FluentValidation, Serilog, OpenAPI/Swagger, BackgroundService, xUnit
- **Frontend:** Next.js 16 (App Router, Cache Components) + TypeScript + Tailwind CSS, OpenAPI'den üretilen tipli istemci
- **Altyapı:** Docker Compose (api, postgres, web, opsiyonel redis), Caddy ile otomatik HTTPS, günlük yedek

Mimari ayrıntılar: [`docs/MIMARI.md`](docs/MIMARI.md) · Yük testi: [`loadtest/RAPOR.md`](loadtest/RAPOR.md)

---

## Özellikler

**Online mağaza** — kategori/koleksiyon, arama (Türkçe karakter duyarsız: "gomlek" = "Gömlek"), beden/renk/fiyat/marka
filtresi, sıralama · ürün detayında galeri, beden/renk seçimi, tükenen bedenler soluk, "son 2 adet" uyarısı, benzer ürünler,
**canlı stok** (başka biri satın alınca sayfa anında güncellenir) · girişsiz çalışan sepet, girişte birleştirme, favoriler,
kupon · ödeme adımı: adres, ücretsiz kargo eşiği, kapıda ödeme / havale-EFT · hesabım: siparişler ve durum takibi, adresler,
profil · SEO: sunucu tarafı render, ürün JSON-LD, sitemap, robots, kanonik adresler · mobil öncelikli.

**Yönetim / kasa** — dokunmatik uyumlu kasa (barkod okuyucu, kamera, ad ile arama, indirim, nakit/kart/havale, para üstü,
80 mm fiş, iade) · ürün yönetimi (varyant başına barkod ve stok, EAN-13 üretme, çoklu görsel – otomatik 3:4 kırpma ve
WebP küçültme, etiket yazdırma) · stok (okutarak mal kabul, sayım, gerekçeli düzeltme, hareket geçmişi, az stok) · online
siparişler (durum, kargo takip no, havale onayı, iptal/iade → stoğa geri ekleme) · raporlar (günlük/haftalık/aylık ciro, kâr,
mağaza/online ayrımı, en çok satanlar, stok değeri, CSV) · müşteriler, kuponlar, kullanıcı ve rol yönetimi, mağaza ayarları,
denetim kaydı (kim neyi ne zaman değiştirdi; eski → yeni değer).

**Anlık güncelleme** — stok değişince tüm kasalar ve ürün sayfaları anında güncellenir; yeni online siparişte yönetimde
bildirim sesi, rozet ve bildirim kutusu. Bağlantı koparsa kullanıcıya gösterilir, otomatik yeniden bağlanılır ve veriler
tekrar çekilir.

### Roller

| | Yönetici | Kasiyer | Müşteri |
|---|---|---|---|
| Kasa, fiş, iade | ✓ | ✓ | |
| Ürün ve stok görüntüleme, mal kabul | ✓ | ✓ | |
| Online siparişleri hazırlama | ✓ | ✓ | |
| Ürün düzenleme, sayım, stok düzeltme | ✓ | | |
| **Maliyet ve kâr**, raporlar | ✓ | | |
| Kullanıcı/rol, kupon, ayarlar, denetim kaydı | ✓ | | |
| Sipariş verme, kendi siparişleri ve adresleri | | | ✓ |

Yetkilendirme sunucuda policy tabanlıdır (`Yonetim`, `Personel`, `Uye`). Maliyet alanı kasiyere hiç gönderilmez
(JSON'da yer almaz). Müşteri uçları her sorguyu oturumdaki kullanıcıyla sınırlar; başkasına ait bir kayıt istenirse
**404** döner (kaydın varlığı bile sızdırılmaz). Bunlar otomatik testlerle doğrulanır.

### Fazla satış neden imkânsız?

Stok, "stok yeterliyse düş" koşullu **tek bir `UPDATE`** ile transaction içinde düşülür
(`UPDATE "Variants" SET "Stock" = "Stock" - @q WHERE "Id" = @id AND "Stock" >= @q`). PostgreSQL satırı kilitler ve koşulu
kilitten sonra yeniden değerlendirir; etkilenen satır yoksa satış reddedilir. Ek güvenceler: `Stock >= 0` check constraint'i,
kilit sırası sabit (deadlock yok), varyantta `xmin` iyimser eşzamanlılık belirteci, her hareketin `StockMovements`
defterine yazılması. Kanıt: `ConcurrencyTests` (50 eşzamanlı satış / 10 stok → tam 10 satış; 20 müşteri son ürüne →
1 sipariş) ve yük testi (150 stoklu ürüne 3.230 deneme → tam 150 satış).

---

## Hızlı başlangıç (Docker)

Gerekli: Docker Desktop (Windows'ta WSL2 ile) veya Linux'ta Docker Engine.

```bash
docker compose up --build
```

- Mağaza: http://localhost:3000 · Yönetim: http://localhost:3000/yonetim
- API + Swagger: http://localhost:5080/swagger
- İlk açılışta migration'lar uygulanır ve örnek katalog yüklenir (`DEMO_DATA=true`).

| Hesap | E-posta | Şifre |
|---|---|---|
| Yönetici | yonetici@magaza.local | Yonetici.12345! |
| Kasiyer | kasa@magaza.local | Kasa.12345! |
| Müşteri | musteri@magaza.local | Musteri.12345! |

Örnek kuponlar: `HOSGELDIN10` (500 ₺ üzeri %10), `KARGO150` (1000 ₺ üzeri 150 ₺).
Geliştirmede e-postalar gönderilmez, **API konsoluna yazılır** (doğrulama ve şifre sıfırlama bağlantıları dahil).

> **Windows notu:** Docker Desktop için WSL2 gerekir. Kurulu değilse yönetici PowerShell'de `wsl --install`
> çalıştırıp bilgisayarı yeniden başlatın.

## Docker'sız geliştirme

Gerekli: .NET 10 SDK, Node.js 24, PostgreSQL 17.

```bash
# 1) Veritabanı (bir kez)
psql -U postgres -c "CREATE ROLE magaza LOGIN PASSWORD 'magaza' CREATEDB;" -c "CREATE DATABASE magaza OWNER magaza;"

# 2) API  →  http://localhost:5080  (migration + örnek veri otomatik)
dotnet run --project src/Magaza.Api --urls http://localhost:5080

# 3) Web  →  http://localhost:3000  (/api, /media, /hubs istekleri API'ye yönlendirilir)
cd web && npm install && npm run dev
```

API'yi derlemek `web/openapi/openapi.json` dosyasını da günceller. Frontend tiplerini yenilemek için:

```bash
cd web && npm run api:types     # → src/lib/api-types.ts
```

## Testler

```bash
dotnet test                      # 27 test: domain kuralları + gerçek PostgreSQL'de eşzamanlılık ve güvenlik
cd web && npx tsc --noEmit && npx eslint src && npx next build
```

Entegrasyon testleri her test sınıfı için geçici bir veritabanı oluşturup siler. Bağlantı: `MAGAZA_TEST_PG` ortam değişkeni
(varsayılan `Host=localhost;Username=postgres;Password=postgres`).

Yük testi (k6): bkz. [`loadtest/RAPOR.md`](loadtest/RAPOR.md). Canlı veritabanında çalıştırmayın.

---

## Canlıya alma (küçük VPS)

Önerilen en düşük sunucu: **2 vCPU, 4 GB RAM, 40 GB disk**, Ubuntu 24.04. Hetzner, DigitalOcean, Contabo veya bir
Türk sağlayıcıdan aylık küçük bir sunucu yeterlidir. Sistemin kendisi ücretli hiçbir servis kullanmaz.

### 1. Sunucuyu hazırlayın

```bash
# Güncellemeler ve güvenlik duvarı
sudo apt update && sudo apt upgrade -y
sudo ufw allow OpenSSH && sudo ufw allow 80 && sudo ufw allow 443/tcp && sudo ufw allow 443/udp && sudo ufw enable

# Docker
curl -fsSL https://get.docker.com | sudo sh
sudo usermod -aG docker $USER && newgrp docker
```

### 2. Alan adını yönlendirin

Alan adınızın DNS panelinde `@` ve `www` için **A kaydı** → sunucunun IP adresi. Caddy, DNS doğru olduğunda
Let's Encrypt sertifikasını otomatik alır ve yeniler; ayrıca bir işlem gerekmez.

### 3. Kodu alın ve ayarları girin

```bash
git clone <depo-adresi> magaza && cd magaza
cp .env.example .env
nano .env
```

`.env` içinde **mutlaka** doldurun:

| Değişken | Açıklama |
|---|---|
| `DOMAIN`, `SITE_URL` | `magazaniz.com`, `https://magazaniz.com` |
| `ACME_EMAIL` | Sertifika bildirimleri için e-posta |
| `POSTGRES_PASSWORD`, `JWT_KEY` | Rastgele, uzun değerler: `openssl rand -base64 48` |
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | İlk yönetici hesabı (en az 10 karakter, büyük/küçük harf ve rakam) |
| `DEMO_DATA` | Canlıda `false` |

### 4. Başlatın

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
docker compose -f docker-compose.yml -f docker-compose.prod.yml logs -f api   # ilk açılışı izleyin
```

Canlı ortamda dışarıya yalnızca Caddy (80/443) açıktır; API, web ve PostgreSQL yalnızca iç Docker ağındadır.
Caddy `/api`, `/hubs` (SignalR WebSocket) ve `/media` isteklerini doğrudan API'ye, geri kalanını Next.js'e iletir;
görsellere 1 yıllık `immutable` önbellek başlığı ekler.

Kolaylık için bir takma ad tanımlayın:

```bash
echo "alias dc='docker compose -f docker-compose.yml -f docker-compose.prod.yml'" >> ~/.bashrc && source ~/.bashrc
```

### 5. Otomatik günlük yedek

`backup` servisi her gün saat 03:00'te (İstanbul) veritabanının sıkıştırılmış dökümünü ve görsel arşivini
`./backups/` klasörüne yazar, 14 günden eskileri siler (`BACKUP_HOUR`, `BACKUP_KEEP_DAYS` ile değiştirilebilir).
İlk yedek servis açılır açılmaz alınır, böylece kurulumun çalıştığını hemen görürsünüz:

```bash
ls -lh backups/
dc logs backup
```

**Sunucu dışına kopya** (önerilir; disk arızasında yedekler de gider). Ücretsiz bir seçenek, yedekleri kendi
bilgisayarınıza çekmektir:

```bash
# Kendi bilgisayarınızda (cron veya Görev Zamanlayıcı ile günlük)
rsync -avz kullanici@sunucu:~/magaza/backups/ ~/magaza-yedekler/
```

**Geri yükleme:**

```bash
dc stop api web
gunzip -c backups/magaza-20261125-0300.sql.gz | dc exec -T postgres psql -U magaza -d magaza
docker run --rm -v magaza_media:/media -v "$PWD/backups":/b alpine tar -xzf /b/media-20261125-0300.tar.gz -C /media
dc start api web
```

Geri yüklemeyi ara sıra bir test sunucusunda deneyin; denenmemiş yedek, yedek sayılmaz.

### 6. Güncelleme

```bash
git pull
dc up -d --build          # yeni migration'lar API açılışında otomatik uygulanır
docker image prune -f
```

Büyük güncellemelerden önce elle yedek alın: `dc exec backup sh -c 'pg_dump | gzip > /backups/elle-$(date +%F).sql.gz'`.

### Ölçekleme (birden fazla API örneği)

Tek sunucu 100+ eşzamanlı kullanıcı için yeterlidir (bkz. yük testi). Birden fazla API örneği çalıştırırsanız
SignalR mesajlarının ve katalog önbelleğinin örnekler arasında paylaşılması gerekir:

```bash
# .env:  REDIS_CONNECTION=redis:6379
dc --profile redis up -d --scale api=2
```

Redis, SignalR backplane'i ve output cache deposu olarak otomatik devreye girer. Data Protection anahtarları
paylaşılan `keys` biriminde tutulduğu için şifre sıfırlama bağlantıları her örnekte geçerlidir.

---

## Genişletme noktaları

- **Ödeme sağlayıcısı (iyzico, PayTR):** `IPaymentProvider` arayüzünü uygulayan bir sınıf yazıp
  `Infrastructure/DependencyInjection.cs` içinde kaydedin. `OnlinePaymentMethod` enum'una yeni değer ekleyin;
  ödeme sayfası yöntemleri API'den okur. Sağlayıcının geri çağrısı (callback) için yeni bir uç ekleyip siparişi
  `AdminMarkPaidAsync` ile ödendi işaretleyin.
- **S3 uyumlu depolama (Cloudflare R2, MinIO vb.):** `IFileStorage` arayüzünü uygulayıp `LocalFileStorage` yerine
  kaydedin. `Storage:PublicBaseUrl`'i CDN adresine çevirin. Görsel anahtarları içerik bazlı olduğundan önbellek
  geçersiz kılma gerekmez.
- **Gerçek e-posta:** `IEmailSender` için SMTP uygulaması yazın (ör. ücretsiz kotalı bir SMTP servisi).
  Şu an e-postalar loga yazılır.

## Güvenlik notları

- Access token yalnızca tarayıcı belleğinde, refresh token `HttpOnly; Secure; SameSite=Lax` çerezde tutulur.
  Refresh token döndürülür (rotation); çalınmış bir token tekrar kullanılırsa o oturum zinciri tamamen iptal edilir.
- Rol değişikliği, pasifleştirme ve şifre değişikliği eski token'ları en geç 1 dakikada geçersiz kılar (security stamp).
- Giriş, kayıt ve şifre sıfırlama uçlarında IP başına rate limit; 5 hatalı denemede 15 dakika hesap kilidi; hatalı girişte
  hesabın varlığını sızdırmayan tek tip mesaj.
- Şifre kuralı: en az 10 karakter, büyük harf, küçük harf ve rakam.
- CSV dışa aktarımında formül enjeksiyonuna karşı koruma.
- Yönetim verilerindeki her değişiklik (ürün, fiyat, maliyet, kupon, ayar, sipariş durumu, kullanıcı rolü) denetim kaydına yazılır.
- Fişler bilgi fişidir, **mali belge (e-Arşiv/ÖKC) yerine geçmez**; yasal fatura için bir entegratörle bağlantı gerekir.

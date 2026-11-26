# Yük testi raporu

**Tarih:** 25 Kasım 2026 · **Araç:** k6 v2.4.0 · **Betik:** [`magaza.js`](magaza.js) · **Ham çıktı:** [`sonuc/cikti.txt`](sonuc/cikti.txt), [`sonuc/ozet.json`](sonuc/ozet.json)

## Sonuç

Hedef **aynı anda 100+ kullanıcı ve 50 eşzamanlı satıştı**. 160 eşzamanlı sanal kullanıcıyla 2 dakika boyunca
**25.119 istek yapıldı, hiçbiri başarısız olmadı**, tüm eşikler geçti. Kasa satışlarının %95'i 12 ms'nin altında tamamlandı.

Stoğu kasıtlı olarak 150 adetle sınırlandırılan "sıcak" ürün için 3.230 satış denemesi geldi:
**tam 150'si kabul edildi, 3.080'i "stok yok" (409) ile reddedildi.** Test sonrası 242 varyantın tamamında
stok, stok hareketleri defterinin toplamına eşitti ve hiçbir stok negatife düşmedi.

## Senaryolar (eşzamanlı)

| Senaryo | Sanal kullanıcı | Ne yapıyor |
|---|---|---|
| Gezinme | 100 | Ana sayfa (SSR), kategori sayfası (SSR), katalog API, ürün sayfası (SSR), canlı stok, %30 misafir sepetine ekleme, %20 arama. Adımlar arası 1–5 sn düşünme süresi. |
| Kasa | 50 | 1–3 satırlık satış, %20'si indirimli, nakit/kart/havale. Satışların %25'i sıcak ürünü de içerir. 0,2–0,7 sn arayla. |
| Online sipariş | 10 | Her biri kendi hesabıyla: sepete ekle → ödeme (kapıda / havale). |

## Ölçümler

| Metrik | Ortalama | Medyan | p95 | p99 | Eşik |
|---|---|---|---|---|---|
| Kasa satışı (transaction + stok düşümü) | 7,8 ms | 7,5 ms | **11,6 ms** | 18,7 ms | p95 < 800 ms ✓ |
| Online sipariş (ödeme adımı) | 13,0 ms | 11,7 ms | **23,1 ms** | 34,1 ms | p95 < 1000 ms ✓ |
| Sayfa (Next.js SSR) | 50,5 ms | 29,7 ms | **65,4 ms** | 938 ms | p95 < 800 ms ✓ |
| Katalog API (output cache) | 0,39 ms | — | **0,85 ms** | 6,3 ms | p95 < 300 ms ✓ |
| Tüm istekler | 14,6 ms | 7,3 ms | 42,3 ms | 71,5 ms | — |

| | |
|---|---|
| Toplam istek | 25.119 (194 istek/sn) |
| Başarısız istek | **0** (%0,00) |
| Kontroller | 21.266 / 21.266 (%100) |
| Sıcak ürün: satılan / reddedilen | **150** / 3.080 (stok: 150) |
| Test sonunda: kasa satışı / online sipariş / stok hareketi | 29.800 / 1.775 / 62.618 |

Sayfa p99'undaki ~0,9 sn, testin ilk saniyelerinde Next.js sunucu önbelleği soğukken gelen isteklerden kaynaklanıyor;
medyan 30 ms.

## Test sırasında bulunan ve düzeltilen hatalar

İlk koşuda %0,03 hata (8 istek) görüldü. İkisi gerçek bir hataydı ve düzeltildi:

1. **Aynı kullanıcının ilk ürünü iki sekmeden aynı anda eklemesi:** İki istek de sepet oluşturmaya çalışıyor,
   biri tekil kısıta takılıyordu. Artık çakışmada güncel sepet okunup işlem bir kez daha deneniyor.
2. **Çift tıklama / iki sekmeden eşzamanlı ödeme:** İkinci istek anlamsız bir eşzamanlılık hatası alıyordu
   (veri bozulmuyordu, transaction geri alınıyordu). Artık ödeme sepet satırını kilitliyor; ikinci istek
   "Bu sepet için sipariş zaten oluşturuldu" yanıtı alıyor ve **tam olarak bir sipariş** oluşuyor.

Bu ikisi için regresyon testleri eklendi (`ConcurrencyTests`). Ayrıca istek logunun, işlenmiş 409 yanıtlarını
"500" olarak yazdığı yanıltıcı bir log sıralaması düzeltildi.

## Ortam ve sınırlar

- **Makine:** Intel Core i5-13420H (8 çekirdek / 12 iş parçacığı), 16 GB RAM, Windows 11.
  API (.NET 10, Release, Production modu), Next.js standalone sunucusu, PostgreSQL 17 ve k6 **aynı makinede** çalıştı.
- Docker bu makinede çalışmadığı için (WSL kurulu değil) test konteynerler yerine aynı yayın çıktılarıyla doğrudan çalıştırıldı.
- Ağ gecikmesi yok (localhost). Gerçek bir VPS'te internet gecikmesi ve TLS eklenecek; sunucu tarafı süreler ise
  benzer kalacaktır. Küçük bir VPS (2 vCPU / 4 GB) bu makinenin yaklaşık yarısı güçtedir; ölçülen süreler hedeflerin
  çok altında olduğundan bu yük için yeterli pay var.
- k6 tüm kullanıcıları tek IP'den gönderdiği için test sırasında giriş rate limit'i yükseltildi
  (`RateLimit__LoginPerMinute=100000`). Canlıda varsayılan değer IP başına dakikada 10'dur.

## Yeniden çalıştırma

```bash
# API'yi Release modunda, giriş limiti yüksek başlatın, sonra:
k6 run -e WEB=http://localhost:3000 -e API=http://localhost:5080 -e DURATION=2m loadtest/magaza.js
```

Betik kurulumda (setup) ürün stoklarını yük testi için yükseltir; **canlı veritabanında çalıştırmayın.**

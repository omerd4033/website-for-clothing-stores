// k6 yük testi: 100 eşzamanlı gezinen kullanıcı + 50 eşzamanlı kasa satışı + online siparişler.
// Çalıştırma:  k6 run -e WEB=http://localhost:3100 -e API=http://localhost:5080 loadtest/magaza.js
// Not: Testi kullanıcılar tek IP'den gelir; API'yi RateLimit__LoginPerMinute yüksek ayarla başlatın.
import http from "k6/http";
import { check, sleep } from "k6";
import { Counter, Trend } from "k6/metrics";

const WEB = __ENV.WEB || "http://localhost:3100";
const API = __ENV.API || "http://localhost:5080";
const DURATION = __ENV.DURATION || "2m";
const HOT_STOCK = 150; // "sıcak" ürünün stoğu: kasalar bunu kapışır, fazla satış olmamalı

const json = { headers: { "Content-Type": "application/json" } };
const auth = (t) => ({ headers: { "Content-Type": "application/json", Authorization: `Bearer ${t}` } });

export const hotSold = new Counter("sicak_urun_satilan");
export const hotRejected = new Counter("sicak_urun_reddedilen_409");
export const saleDuration = new Trend("kasa_satis_suresi", true);
export const checkoutDuration = new Trend("online_siparis_suresi", true);
export const pageDuration = new Trend("sayfa_suresi", true);

export const options = {
  scenarios: {
    gezinme: { executor: "constant-vus", vus: 100, duration: DURATION, exec: "browse" },
    kasa: { executor: "constant-vus", vus: 50, duration: DURATION, exec: "posSale" },
    online: { executor: "constant-vus", vus: 10, duration: DURATION, exec: "onlineOrder" },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    "http_req_duration{tur:katalog}": ["p(95)<300"],
    sayfa_suresi: ["p(95)<800"],
    kasa_satis_suresi: ["p(95)<800"],
    online_siparis_suresi: ["p(95)<1000"],
    sicak_urun_satilan: [`count<=${HOT_STOCK}`], // fazla satış yok
    checks: ["rate>0.99"],
  },
  summaryTrendStats: ["avg", "med", "p(90)", "p(95)", "p(99)", "max"],
};

function login(email, password) {
  const r = http.post(`${API}/api/auth/login`, JSON.stringify({ email, password }), json);
  if (r.status !== 200) throw new Error(`Giriş başarısız ${email}: ${r.status} ${r.body}`);
  return r.json("accessToken");
}

export function setup() {
  const admin = login("yonetici@magaza.local", "Yonetici.12345!");
  const cashiers = [login("kasa@magaza.local", "Kasa.12345!")];

  // Katalogdaki tüm varyantlar
  const list = http.get(`${API}/api/catalog/products?pageSize=60`).json("products.items");
  const slugs = list.map((p) => p.slug);
  const variants = [];
  for (const s of slugs) {
    const d = http.get(`${API}/api/catalog/products/${s}`).json();
    for (const v of d.variants) variants.push(v.id);
  }
  // Normal ürünlerde stok bitmesin; biri "sıcak" ürün olarak sınırlı stoklu.
  const hot = variants[0];
  for (const id of variants.slice(1)) {
    http.post(`${API}/api/admin/stock/adjust`, JSON.stringify({ variantId: id, newStock: 100000, note: "Yük testi hazırlığı" }), auth(admin));
  }
  http.post(`${API}/api/admin/stock/adjust`, JSON.stringify({ variantId: hot, newStock: HOT_STOCK, note: "Yük testi: sıcak ürün" }), auth(admin));

  return { slugs, variants: variants.slice(1), hot, cashiers, admin };
}

// Her online sanal kullanıcı kendi müşteri hesabını ilk turda oluşturur (hesaplar VU'lar arasında paylaşılmaz).
let me = null;
function myCustomer() {
  if (me) return me;
  const email = `yuk${Date.now()}-${__VU}@test.local`;
  const r = http.post(`${API}/api/auth/register`, JSON.stringify({ email, password: "Gizli.Sifre123", fullName: "Yuk Testi" }), json);
  const token = r.json("accessToken");
  const a = http.post(`${API}/api/me/addresses`, JSON.stringify({
    title: "Ev", fullName: "Yuk Testi", phone: "05321112233", city: "Istanbul", district: "Kadikoy", line: "Moda Caddesi No 1 Daire 2", postalCode: null,
  }), auth(token));
  me = { token, addressId: a.json("id") };
  return me;
}

const pick = (arr) => arr[Math.floor(Math.random() * arr.length)];
const categories = ["kadin", "erkek", "aksesuar", "kadin-triko", "erkek-gomlek", "kadin-pantolon"];
const sorts = ["", "&sort=yeni", "&sort=fiyat-artan", "&sort=cok-satan"];

// ---------------------------------------------------------------- 100 gezinen müşteri
export function browse(data) {
  let r = http.get(`${WEB}/`, { tags: { tur: "sayfa" } });
  pageDuration.add(r.timings.duration);
  check(r, { "ana sayfa 200": (x) => x.status === 200 });
  sleep(Math.random() * 2 + 1);

  const cat = pick(categories);
  r = http.get(`${API}/api/catalog/products?category=${cat}${pick(sorts)}&pageSize=24`, { tags: { tur: "katalog" } });
  check(r, { "liste 200": (x) => x.status === 200 });
  r = http.get(`${WEB}/kategori/${cat}`, { tags: { tur: "sayfa" } });
  pageDuration.add(r.timings.duration);
  sleep(Math.random() * 2 + 1);

  const slug = pick(data.slugs);
  r = http.get(`${WEB}/urun/${slug}`, { tags: { tur: "sayfa" } });
  pageDuration.add(r.timings.duration);
  check(r, { "ürün sayfası 200": (x) => x.status === 200 });
  const d = http.get(`${API}/api/catalog/products/${slug}`, { tags: { tur: "katalog" } }).json();
  const live = http.get(`${API}/api/catalog/live?ids=${d.id}`, { tags: { tur: "canli" } });
  check(live, { "canlı stok 200": (x) => x.status === 200 });

  if (Math.random() < 0.3) {
    const v = d.variants.find((x) => x.stock > 0);
    if (v) {
      // Ürün detayı 60 sn önbellekli: bu arada tükenen bedende 409 "tükendi" doğru yanıttır.
      const c = http.post(`${API}/api/cart/items`, JSON.stringify({ variantId: v.id, quantity: 1 }),
        { ...json, tags: { tur: "sepet" }, responseCallback: http.expectedStatuses(200, 409) });
      check(c, { "sepete ekleme 200 / tükendi 409": (x) => x.status === 200 || x.status === 409 });
    }
  }
  if (Math.random() < 0.2) http.get(`${API}/api/catalog/products?q=${pick(["gomlek", "kazak", "keten", "yun", "pantolon"])}`, { tags: { tur: "katalog" } });
  sleep(Math.random() * 3 + 2);
}

// ---------------------------------------------------------------- 50 eşzamanlı kasa
export function posSale(data) {
  const token = pick(data.cashiers);
  const lines = [];
  const n = 1 + Math.floor(Math.random() * 3);
  for (let i = 0; i < n; i++) lines.push({ variantId: pick(data.variants), quantity: 1 });
  const touchesHot = Math.random() < 0.25; // satışların dörtte biri sıcak ürünü de içerir
  if (touchesHot) lines.push({ variantId: data.hot, quantity: 1 });

  const r = http.post(`${API}/api/admin/pos/sales`, JSON.stringify({
    lines, discountKind: Math.random() < 0.2 ? "Yuzde" : "Yok", discountValue: 10, paymentMethod: pick(["Nakit", "Kart", "Havale"]), cashReceived: null,
  }), { ...auth(token), tags: { tur: "kasa" }, responseCallback: http.expectedStatuses(200, 409) });
  saleDuration.add(r.timings.duration);
  check(r, { "satış 200 veya stok yok 409": (x) => x.status === 200 || x.status === 409 });
  if (touchesHot) {
    if (r.status === 200) hotSold.add(1);
    else if (r.status === 409) hotRejected.add(1);
  }
  sleep(Math.random() * 0.5 + 0.2);
}

// ---------------------------------------------------------------- online sipariş
export function onlineOrder(data) {
  const c = myCustomer();
  const v = pick(data.variants);
  const add = http.post(`${API}/api/cart/items`, JSON.stringify({ variantId: v, quantity: 1 }), { ...auth(c.token), tags: { tur: "sepet" } });
  check(add, { "üye sepete ekleme 200": (x) => x.status === 200 });
  const r = http.post(`${API}/api/me/checkout`, JSON.stringify({ addressId: c.addressId, paymentMethod: pick(["KapidaOdeme", "Havale"]), note: null }),
    { ...auth(c.token), tags: { tur: "siparis" } });
  checkoutDuration.add(r.timings.duration);
  check(r, { "sipariş 200": (x) => x.status === 200 });
  sleep(Math.random() * 2 + 1);
}

export function teardown(data) {
  const r = http.get(`${API}/api/admin/stock/movements?variantId=${data.hot}&pageSize=1`, auth(data.admin));
  const live = http.get(`${API}/api/admin/products?pageSize=1`, auth(data.admin));
  console.log(`Sıcak ürün hareket kaydı sayısı: ${r.json("total")} (1 hazırlık + satışlar)`);
  check(live, { "API hâlâ ayakta": (x) => x.status === 200 });
}

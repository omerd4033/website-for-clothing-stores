"use client";

import Link from "next/link";
import { useParams, useSearchParams } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { api, errorMessage, tokenStore, unwrap, type Schemas } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cx, fmtDate, fmtDateTime, imgSrc, tl } from "@/lib/format";
import { useHub } from "@/lib/realtime";
import { AccountShell } from "./account";
import { AddressForm, AddressText, type Address } from "./address-form";
import { passwordProblems } from "./auth-forms";

// ------------------------------------------------------------------ profil

export function ProfilePage() {
  // AccountShell çocukları yalnızca oturum hazır olunca kurar; form başlangıç değerlerini güvenle alır.
  return <AccountShell title="Profil"><ProfileForms /></AccountShell>;
}

function ProfileForms() {
  const { user, setUser } = useAuth();
  const [fullName, setFullName] = useState(user?.fullName ?? "");
  const [phone, setPhone] = useState(user?.phone ?? "");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [cur, setCur] = useState("");
  const [next, setNext] = useState("");
  const [pwMsg, setPwMsg] = useState<{ ok: boolean; text: string } | null>(null);

  return (
    <>
      <div className="grid lg:grid-cols-2 gap-12">
        <form className="space-y-4" onSubmit={async (e) => {
          e.preventDefault(); setMsg(null);
          try { setUser(await unwrap(api.PUT("/api/auth/me", { body: { fullName, phone: phone || null } }))); setMsg({ ok: true, text: "Bilgileriniz kaydedildi." }); }
          catch (ex) { setMsg({ ok: false, text: errorMessage(ex) }); }
        }}>
          <h2 className="text-xl mb-2">Kişisel bilgiler</h2>
          {msg && <p className={msg.ok ? "notice-ok" : "notice-error"}>{msg.text}</p>}
          <div><label className="label">E-posta</label><input className="field opacity-70" value={user?.email ?? ""} disabled /></div>
          <div><label className="label">Ad soyad</label><input className="field" value={fullName} onChange={(e) => setFullName(e.target.value)} /></div>
          <div><label className="label">Telefon</label><input className="field" value={phone} onChange={(e) => setPhone(e.target.value)} inputMode="tel" /></div>
          <button className="btn-primary">Kaydet</button>
        </form>

        <form className="space-y-4" onSubmit={async (e) => {
          e.preventDefault(); setPwMsg(null);
          const probs = passwordProblems(next);
          if (probs.length) { setPwMsg({ ok: false, text: `Yeni şifre ${probs.join(", ")} içermeli.` }); return; }
          try {
            const r = await unwrap(api.POST("/api/auth/change-password", { body: { currentPassword: cur, newPassword: next } }));
            tokenStore.set(r.accessToken);
            setCur(""); setNext("");
            setPwMsg({ ok: true, text: "Şifreniz değiştirildi. Diğer cihazlardaki oturumlar kapatıldı." });
          } catch (ex) { setPwMsg({ ok: false, text: errorMessage(ex) }); }
        }}>
          <h2 className="text-xl mb-2">Şifre değiştir</h2>
          {pwMsg && <p className={pwMsg.ok ? "notice-ok" : "notice-error"}>{pwMsg.text}</p>}
          <div><label className="label">Mevcut şifre</label><input type="password" className="field" value={cur} onChange={(e) => setCur(e.target.value)} autoComplete="current-password" /></div>
          <div><label className="label">Yeni şifre</label><input type="password" className="field" value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" /></div>
          <button className="btn-outline">Şifreyi değiştir</button>
        </form>
      </div>
    </>
  );
}

// ------------------------------------------------------------------ siparişler

type OrderStatus = Schemas["OrderStatus"];

export function statusPill(s: OrderStatus) {
  return cx("pill",
    s === "TeslimEdildi" && "pill-olive",
    s === "OdemeBekleniyor" && "pill-warn",
    (s === "IptalEdildi" || s === "IadeEdildi") && "pill-danger");
}

export function OrdersPage() {
  const [data, setData] = useState<Schemas["PagedResultOfOrderSummaryDto"] | null>(null);
  const [page, setPage] = useState(1);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    unwrap(api.GET("/api/me/orders", { params: { query: { page, pageSize: 10 } } })).then(setData).catch((e) => setErr(errorMessage(e)));
  }, [page]);

  return (
    <AccountShell title="Siparişlerim">
      {err && <p className="notice-error">{err}</p>}
      {!data ? <p className="text-ink-soft text-[14px]">Yükleniyor…</p> : data.items.length === 0 ? (
        <div><p className="text-ink-soft mb-6">Henüz siparişiniz yok.</p><Link href="/urunler" className="btn-outline">Alışverişe başla</Link></div>
      ) : (
        <>
          <ul className="divide-y divide-line border-y border-line">
            {data.items.map((o) => (
              <li key={o.id}>
                <Link href={`/hesap/siparisler/${o.id}`} className="grid grid-cols-[1fr_auto] sm:grid-cols-[140px_1fr_auto_auto] gap-x-6 gap-y-1 py-4 items-center hover:bg-paper-deep/50 px-1 text-[14px]">
                  <span className="tabular-nums">{o.number}</span>
                  <span className="text-ink-soft text-[13px] order-3 sm:order-none">{fmtDate(o.createdAt)} · {o.itemCount} ürün</span>
                  <span className={statusPill(o.status)}>{o.statusText}</span>
                  <span className="tabular-nums text-right hidden sm:block">{tl(o.total, true)}</span>
                </Link>
              </li>
            ))}
          </ul>
          {data.total > data.pageSize && (
            <div className="flex justify-between mt-6 text-[13px]">
              <button className="link disabled:opacity-30" disabled={page <= 1} onClick={() => setPage(page - 1)}>Önceki</button>
              <button className="link disabled:opacity-30" disabled={page * data.pageSize >= data.total} onClick={() => setPage(page + 1)}>Sonraki</button>
            </div>
          )}
        </>
      )}
    </AccountShell>
  );
}

const flow: OrderStatus[] = ["Hazirlaniyor", "Kargoda", "TeslimEdildi"];

export function OrderDetailPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = useSearchParams().get("yeni") === "1";
  const [o, setO] = useState<Schemas["OrderDetailDto"] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => {
    unwrap(api.GET("/api/me/orders/{id}", { params: { path: { id } } })).then(setO).catch((e) => setErr(errorMessage(e)));
  }, [id]);
  useEffect(load, [load]);

  // Mağaza siparişi kargoya verince sayfa kendiliğinden güncellenir.
  useHub("/hubs/stock", {
    withAuth: true,
    onResync: load,
    setup: (c) => c.on("orderChanged", (p: { orderId: string }) => { if (p.orderId === id) load(); }),
  });

  if (err) return <AccountShell title="Sipariş"><p className="notice-error">{err}</p></AccountShell>;
  if (!o) return <AccountShell title="Sipariş"><p className="text-ink-soft text-[14px]">Yükleniyor…</p></AccountShell>;

  const stepIndex = flow.indexOf(o.status);
  const cancelled = o.status === "IptalEdildi" || o.status === "IadeEdildi";

  return (
    <AccountShell title={`Sipariş ${o.number}`}>
      {isNew && <p className="notice-ok mb-6">Siparişiniz alındı. Teşekkür ederiz.</p>}
      {o.paymentInstructions && (
        <div className="notice-warn mb-8">
          <p className="font-medium mb-1">{o.paymentInstructions.title}</p>
          <p className="font-mono text-[13px]">{o.paymentInstructions.description}</p>
        </div>
      )}

      <p className="text-[13px] text-ink-soft mb-6">{fmtDateTime(o.createdAt)} · {o.paymentMethodText}</p>

      {!cancelled ? (
        <ol className="grid grid-cols-3 mb-10 text-[12.5px]">
          {flow.map((s, i) => (
            <li key={s} className="relative pt-4">
              <span className={cx("absolute top-0 left-0 right-0 h-[2px]", i <= stepIndex ? "bg-olive" : "bg-line")} />
              <span className={i <= stepIndex ? "text-ink" : "text-ink-faint"}>{["Hazırlanıyor", "Kargoda", "Teslim edildi"][i]}</span>
            </li>
          ))}
        </ol>
      ) : (
        <p className="notice-error mb-8">Bu sipariş {o.statusText.toLowerCase()}.</p>
      )}
      {o.status === "OdemeBekleniyor" && <p className="mb-8 text-[14px]">Durum: <span className={statusPill(o.status)}>{o.statusText}</span></p>}
      {o.trackingNumber && <p className="mb-8 text-[14px]">Kargo takip numarası: <span className="tabular-nums font-medium">{o.trackingNumber}</span></p>}

      <ul className="divide-y divide-line border-y border-line mb-8">
        {o.lines.map((l) => (
          <li key={l.variantId} className="flex gap-4 py-4 text-[14px]">
            <div className="w-16 aspect-[3/4] bg-paper-deep shrink-0">{l.image && <img src={imgSrc(l.image, 400)} alt="" className="size-full object-cover" />}</div>
            <div className="flex-1"><p>{l.productName}</p><p className="text-[13px] text-ink-soft">{l.color} · {l.size} · {l.quantity} adet</p></div>
            <span className="tabular-nums">{tl(l.lineTotal, true)}</span>
          </li>
        ))}
      </ul>

      <div className="grid sm:grid-cols-2 gap-10">
        <div>
          <p className="eyebrow mb-2">Teslimat adresi</p>
          <AddressText a={o.shippingAddress} />
        </div>
        <dl className="space-y-2 text-[14px]">
          <div className="flex justify-between"><dt className="text-ink-soft">Ara toplam</dt><dd className="tabular-nums">{tl(o.subtotal, true)}</dd></div>
          {o.discount > 0 && <div className="flex justify-between text-olive-dark"><dt>İndirim {o.couponCode && `(${o.couponCode})`}</dt><dd className="tabular-nums">−{tl(o.discount, true)}</dd></div>}
          <div className="flex justify-between"><dt className="text-ink-soft">Kargo</dt><dd className="tabular-nums">{o.shippingFee === 0 ? "Ücretsiz" : tl(o.shippingFee, true)}</dd></div>
          <div className="flex justify-between border-t border-line pt-2 text-[16px]"><dt>Toplam</dt><dd className="tabular-nums">{tl(o.total, true)}</dd></div>
        </dl>
      </div>

      {(o.status === "OdemeBekleniyor" || o.status === "Hazirlaniyor") && (
        <button className="btn-outline mt-10" disabled={busy} onClick={async () => {
          if (!confirm("Siparişi iptal etmek istediğinize emin misiniz?")) return;
          setBusy(true);
          try { setO(await unwrap(api.POST("/api/me/orders/{id}/cancel", { params: { path: { id } } }))); }
          catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
        }}>Siparişi iptal et</button>
      )}
    </AccountShell>
  );
}

// ------------------------------------------------------------------ adresler

export function AddressesPage() {
  const [list, setList] = useState<Address[] | null>(null);
  const [editing, setEditing] = useState<Address | "yeni" | null>(null);
  const load = () => unwrap(api.GET("/api/me/addresses")).then(setList);
  useEffect(() => { load(); }, []);

  return (
    <AccountShell title="Adreslerim">
      {editing ? (
        <AddressForm initial={editing === "yeni" ? undefined : editing} onSaved={() => { setEditing(null); load(); }} onCancel={() => setEditing(null)} />
      ) : (
        <>
          <div className="grid sm:grid-cols-2 gap-4 mb-6">
            {list?.map((a) => (
              <div key={a.id} className="border border-line-strong p-5">
                <p className="text-[14px] mb-2">{a.title}</p>
                <AddressText a={a} />
                <div className="flex gap-4 mt-4 text-[13px]">
                  <button className="link" onClick={() => setEditing(a)}>Düzenle</button>
                  <button className="link text-ink-soft" onClick={async () => {
                    if (!confirm("Adres silinsin mi?")) return;
                    await api.DELETE("/api/me/addresses/{id}", { params: { path: { id: a.id } } });
                    load();
                  }}>Sil</button>
                </div>
              </div>
            ))}
          </div>
          {list?.length === 0 && <p className="text-ink-soft mb-6 text-[14px]">Kayıtlı adresiniz yok.</p>}
          <button className="btn-outline" onClick={() => setEditing("yeni")}>Yeni adres ekle</button>
        </>
      )}
    </AccountShell>
  );
}

// ------------------------------------------------------------------ favoriler

export function FavoritesPage() {
  const [items, setItems] = useState<Schemas["ProductCardDto"][] | null>(null);

  const load = useCallback(() => {
    unwrap(api.GET("/api/me/favorites/products")).then(setItems, () => setItems([]));
  }, []);
  useEffect(load, [load]);

  return (
    <AccountShell title="Favorilerim">
      {!items ? <p className="text-ink-soft text-[14px]">Yükleniyor…</p> : items.length === 0 ? (
        <p className="text-ink-soft text-[14px]">Favori listeniz boş. Ürün sayfalarındaki kalp simgesiyle ekleyebilirsiniz.</p>
      ) : (
        <div className="grid grid-cols-2 lg:grid-cols-3 gap-6">
          {items.map((p) => (
            <div key={p.id}>
              <Link href={`/urun/${p.slug}`} className="block aspect-[3/4] bg-paper-deep">
                {p.image && <img src={imgSrc(p.image.base, 800)} alt={p.name} className="size-full object-cover" loading="lazy" />}
              </Link>
              <div className="pt-3 flex justify-between text-[14px]">
                <Link href={`/urun/${p.slug}`} className="hover:underline underline-offset-4">{p.name}</Link>
                <span className="tabular-nums">{tl(p.price)}</span>
              </div>
              <div className="flex justify-between text-[12.5px] mt-1">
                <span className={p.inStock ? "text-ink-soft" : "text-danger"}>{p.inStock ? "Stokta" : "Tükendi"}</span>
                <button className="link text-ink-soft" onClick={async () => {
                  await api.DELETE("/api/me/favorites/{productId}", { params: { path: { productId: p.id } } });
                  load();
                }}>Kaldır</button>
              </div>
            </div>
          ))}
        </div>
      )}
    </AccountShell>
  );
}

"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { api, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { useCart } from "@/lib/cart";
import { cx, tl } from "@/lib/format";
import { RequireAuth } from "./account";
import { AddressForm, AddressText, type Address } from "./address-form";
import { CouponBox, Totals } from "./cart-page";

type Method = Schemas["OnlinePaymentMethod"];

function Step({ n, title, children }: { n: number; title: string; children: React.ReactNode }) {
  return (
    <section className="border-t border-line pt-6 pb-10">
      <h2 className="text-[22px] mb-5"><span className="text-ink-faint mr-3 tabular-nums">{n}</span>{title}</h2>
      {children}
    </section>
  );
}

function CheckoutInner() {
  const { cart, reload } = useCart();
  const router = useRouter();
  const [addresses, setAddresses] = useState<Address[] | null>(null);
  const [addressId, setAddressId] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const [methods, setMethods] = useState<Schemas["PaymentMethodDto"][]>([]);
  const [method, setMethod] = useState<Method>("KapidaOdeme");
  const [note, setNote] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    unwrap(api.GET("/api/me/addresses")).then((a) => {
      setAddresses(a);
      setAddressId(a[0]?.id ?? null);
      setAdding(a.length === 0);
    });
    unwrap(api.GET("/api/me/payment-methods")).then(setMethods);
  }, []);

  if (!cart || !addresses) return <div className="py-24 text-center text-ink-soft text-[14px]">Yükleniyor…</div>;
  if (cart.items.length === 0) {
    return (
      <div className="mx-auto max-w-[700px] px-4 py-24 text-center">
        <p className="text-ink-soft mb-6">Sepetiniz boş.</p>
        <Link href="/urunler" className="btn-outline">Alışverişe devam et</Link>
      </div>
    );
  }

  const placeOrder = async () => {
    if (!addressId) { setErr("Teslimat adresi seçin."); return; }
    setBusy(true); setErr(null);
    try {
      const order = await unwrap(api.POST("/api/me/checkout", { body: { addressId, paymentMethod: method, note: note || null } }));
      await reload();
      router.push(`/hesap/siparisler/${order.id}?yeni=1`);
    } catch (e) {
      setErr(errorMessage(e));
      await reload(); // stok değiştiyse sepet güncel haliyle gösterilsin
      setBusy(false);
    }
  };

  const blocked = cart.items.some((i) => i.problem);

  return (
    <div className="mx-auto max-w-[1100px] px-4 md:px-8 pt-10 md:pt-14 grid md:grid-cols-[1fr_360px] gap-10 md:gap-14 items-start">
      <div>
        <h1 className="text-[36px] md:text-[44px] leading-none mb-8">Ödeme</h1>

        <Step n={1} title="Teslimat adresi">
          {!adding && (
            <div className="space-y-3">
              {addresses.map((a) => (
                <label key={a.id} className={cx("flex gap-4 p-4 border cursor-pointer transition-colors", addressId === a.id ? "border-ink" : "border-line-strong hover:border-ink-faint")}>
                  <input type="radio" name="address" checked={addressId === a.id} onChange={() => setAddressId(a.id)} className="mt-1 accent-[#1c1c1c]" />
                  <span><span className="block text-[14px] mb-1">{a.title}</span><AddressText a={a} /></span>
                </label>
              ))}
              <button className="link text-[13px]" onClick={() => setAdding(true)}>Yeni adres ekle</button>
            </div>
          )}
          {adding && (
            <AddressForm
              onSaved={(a) => { setAddresses([...addresses, a]); setAddressId(a.id); setAdding(false); }}
              onCancel={addresses.length ? () => setAdding(false) : undefined}
            />
          )}
        </Step>

        <Step n={2} title="Ödeme yöntemi">
          <div className="space-y-3">
            {methods.map((m) => (
              <label key={m.method} className={cx("flex gap-4 p-4 border cursor-pointer transition-colors", method === m.method ? "border-ink" : "border-line-strong hover:border-ink-faint")}>
                <input type="radio" name="method" checked={method === m.method} onChange={() => setMethod(m.method)} className="mt-1 accent-[#1c1c1c]" />
                <span>
                  <span className="block text-[14px]">{m.name}</span>
                  <span className="block text-[13px] text-ink-soft mt-0.5">
                    {m.method === "KapidaOdeme"
                      ? "Siparişinizi teslim alırken kuryeye nakit veya kartla ödersiniz."
                      : "Sipariş sonrası IBAN bilgileri gösterilir. Ödemeniz ulaşınca siparişiniz hazırlanır."}
                  </span>
                </span>
              </label>
            ))}
          </div>
        </Step>

        <Step n={3} title="Not (isteğe bağlı)">
          <textarea className="field" rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} placeholder="Kurye için not, kapı kodu vb." />
        </Step>
      </div>

      <aside className="md:sticky md:top-28 bg-paper-deep/60 p-6 space-y-6">
        <h2 className="text-xl">Sipariş özeti</h2>
        <ul className="space-y-3 text-[13px] max-h-72 overflow-y-auto">
          {cart.items.map((i) => (
            <li key={i.id} className="flex gap-3">
              <div className="w-12 aspect-[3/4] bg-paper-deep shrink-0">{i.image && <img src={`${i.image}-400.webp`} alt="" className="size-full object-cover" />}</div>
              <div className="flex-1 min-w-0">
                <p className="truncate">{i.name}</p>
                <p className="text-ink-soft">{i.color} · {i.size} · {i.quantity} adet</p>
                {i.problem && <p className="text-danger">{i.problem}</p>}
              </div>
              <span className="tabular-nums">{tl(i.lineTotal)}</span>
            </li>
          ))}
        </ul>
        <CouponBox cart={cart} />
        <Totals cart={cart} />
        {err && <p className="notice-error">{err}</p>}
        {blocked && <p className="text-[13px] text-danger">Bazı ürünlerin stoğu değişti. <Link href="/sepet" className="link">Sepeti düzenleyin.</Link></p>}
        <button className="btn-primary w-full !h-12" disabled={busy || blocked || adding || !addressId} onClick={placeOrder}>
          {busy ? "Sipariş veriliyor…" : `Siparişi onayla · ${tl(cart.total, true)}`}
        </button>
        <p className="text-[11.5px] text-ink-faint leading-relaxed">Siparişi onaylayarak mesafeli satış sözleşmesini ve ön bilgilendirme formunu kabul etmiş olursunuz.</p>
      </aside>
    </div>
  );
}

export function Checkout() {
  return <RequireAuth><CheckoutInner /></RequireAuth>;
}

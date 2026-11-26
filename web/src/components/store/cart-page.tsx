"use client";

import Link from "next/link";
import { useState } from "react";
import { errorMessage } from "@/lib/api";
import { useCart, type Cart } from "@/lib/cart";
import { tl } from "@/lib/format";
import { CartLines, FreeShippingBar } from "./cart-drawer";

export function CouponBox({ cart }: { cart: Cart }) {
  const { applyCoupon, removeCoupon } = useCart();
  const [code, setCode] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (cart.couponCode) {
    return (
      <div className="flex items-center justify-between text-[13px]">
        <span>Kupon: <b className="font-medium">{cart.couponCode}</b>{cart.couponError && <span className="text-danger ml-2">{cart.couponError}</span>}</span>
        <button className="link text-ink-soft" onClick={() => removeCoupon()}>Kaldır</button>
      </div>
    );
  }
  return (
    <form className="space-y-1.5" onSubmit={async (e) => {
      e.preventDefault();
      if (!code.trim()) return;
      setBusy(true); setErr(null);
      try { await applyCoupon(code.trim()); setCode(""); } catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
    }}>
      <div className="flex gap-2">
        <input value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} placeholder="Kupon kodu" aria-label="Kupon kodu" className="field !h-10 uppercase" />
        <button className="btn-outline !h-10" disabled={busy}>Uygula</button>
      </div>
      {err && <p className="text-[12.5px] text-danger">{err}</p>}
    </form>
  );
}

export function Totals({ cart }: { cart: Cart }) {
  return (
    <dl className="space-y-2.5 text-[14px]">
      <div className="flex justify-between"><dt className="text-ink-soft">Ara toplam</dt><dd className="tabular-nums">{tl(cart.subtotal, true)}</dd></div>
      {cart.discount > 0 && <div className="flex justify-between text-olive-dark"><dt>İndirim</dt><dd className="tabular-nums">−{tl(cart.discount, true)}</dd></div>}
      <div className="flex justify-between"><dt className="text-ink-soft">Kargo</dt><dd className="tabular-nums">{cart.shippingFee === 0 ? "Ücretsiz" : tl(cart.shippingFee, true)}</dd></div>
      <div className="flex justify-between pt-3 border-t border-line text-[16px]"><dt>Toplam</dt><dd className="tabular-nums">{tl(cart.total, true)}</dd></div>
    </dl>
  );
}

export function CartPage() {
  const { cart } = useCart();
  if (!cart) return <div className="py-24 text-center text-ink-soft text-[14px]">Yükleniyor…</div>;
  const blocked = cart.items.some((i) => i.problem);

  return (
    <div className="mx-auto max-w-[1100px] px-4 md:px-8 pt-10 md:pt-14">
      <h1 className="text-[36px] md:text-[44px] leading-none mb-8">Sepet</h1>
      {cart.items.length === 0 ? (
        <div className="py-16 border-t border-line">
          <p className="text-ink-soft mb-6">Sepetinizde ürün yok.</p>
          <Link href="/urunler?sirala=yeni" className="btn-outline">Alışverişe başla</Link>
        </div>
      ) : (
        <div className="grid md:grid-cols-[1fr_340px] gap-10 md:gap-14 items-start">
          <div className="border-t border-line"><CartLines cart={cart} /></div>
          <aside className="md:sticky md:top-28 space-y-6 bg-paper-deep/60 p-6">
            <FreeShippingBar cart={cart} />
            <CouponBox cart={cart} />
            <Totals cart={cart} />
            {blocked && <p className="text-[13px] text-danger">Sepetinizde stokta olmayan ürünler var; devam etmek için adetleri düzenleyin.</p>}
            <Link href="/odeme" aria-disabled={blocked} className={`btn-primary w-full ${blocked ? "pointer-events-none opacity-40" : ""}`}>Ödemeye geç</Link>
            <p className="text-[12px] text-ink-soft">Kapıda ödeme veya havale/EFT ile ödeyebilirsiniz.</p>
          </aside>
        </div>
      )}
    </div>
  );
}

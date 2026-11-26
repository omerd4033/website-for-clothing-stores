"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { errorMessage } from "@/lib/api";
import { useCart, type Cart } from "@/lib/cart";
import { tl } from "@/lib/format";
import { CloseIcon } from "./icons";

export function QuantityStepper({ value, max, onChange, disabled }: { value: number; max: number; onChange: (n: number) => void; disabled?: boolean }) {
  return (
    <div className="inline-flex items-center border border-line-strong h-8 text-[13px]">
      <button className="w-8 h-full disabled:opacity-30" disabled={disabled || value <= 1} onClick={() => onChange(value - 1)} aria-label="Azalt">−</button>
      <span className="w-7 text-center tabular-nums">{value}</span>
      <button className="w-8 h-full disabled:opacity-30" disabled={disabled || value >= max} onClick={() => onChange(value + 1)} aria-label="Artır">+</button>
    </div>
  );
}

export function CartLines({ cart, compact = false }: { cart: Cart; compact?: boolean }) {
  const { update, remove } = useCart();
  const [busy, setBusy] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);

  const run = async (id: string, fn: () => Promise<void>) => {
    setBusy(id);
    setErr(null);
    try { await fn(); } catch (e) { setErr(errorMessage(e)); } finally { setBusy(null); }
  };

  return (
    <div>
      {err && <p className="notice-error mb-4">{err}</p>}
      <ul className="divide-y divide-line">
        {cart.items.map((i) => (
          <li key={i.id} className={`flex gap-4 py-4 ${busy === i.id ? "opacity-50" : ""}`}>
            <Link href={`/urun/${i.slug}`} className={`${compact ? "w-20" : "w-24 md:w-28"} shrink-0 aspect-[3/4] bg-paper-deep`}>
              {i.image && <img src={`${i.image}-400.webp`} alt={i.name} className="size-full object-cover" loading="lazy" />}
            </Link>
            <div className="flex-1 min-w-0 flex flex-col text-[14px]">
              <div className="flex justify-between gap-3">
                <Link href={`/urun/${i.slug}`} className="leading-snug hover:underline underline-offset-4">{i.name}</Link>
                <span className="tabular-nums whitespace-nowrap">{tl(i.lineTotal)}</span>
              </div>
              <p className="text-[12.5px] text-ink-soft mt-1">{i.color} · {i.size}</p>
              {i.problem && <p className="text-[12.5px] text-danger mt-1">{i.problem}</p>}
              <div className="mt-auto pt-3 flex items-center justify-between">
                <QuantityStepper value={i.quantity} max={Math.max(i.available, 1)} disabled={!!busy} onChange={(n) => run(i.id, () => update(i.id, n))} />
                <button className="text-[12px] text-ink-soft hover:text-ink underline underline-offset-4" onClick={() => run(i.id, () => remove(i.id))}>Kaldır</button>
              </div>
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}

export function FreeShippingBar({ cart }: { cart: Cart }) {
  if (cart.subtotal <= 0) return null;
  const pct = Math.min(100, ((cart.subtotal - cart.discount) / cart.freeShippingThreshold) * 100);
  return (
    <div className="text-[13px]">
      <p className="mb-2">
        {cart.remainingForFreeShipping > 0 ? <>Ücretsiz kargo için <b className="font-medium">{tl(cart.remainingForFreeShipping, true)}</b> daha ekleyin.</> : "Kargonuz ücretsiz."}
      </p>
      <div className="h-[2px] bg-line"><div className="h-full bg-olive transition-[width] duration-500" style={{ width: `${pct}%` }} /></div>
    </div>
  );
}

export function CartDrawer() {
  const { cart, open, setOpen } = useCart();

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpen(false);
    document.addEventListener("keydown", onKey);
    document.body.style.overflow = "hidden";
    return () => {
      document.removeEventListener("keydown", onKey);
      document.body.style.overflow = "";
    };
  }, [open, setOpen]);

  if (!open) return null;
  return (
    <div className="fixed inset-0 z-50" role="dialog" aria-modal aria-label="Sepet">
      <div className="absolute inset-0 bg-ink/25" onClick={() => setOpen(false)} />
      <aside className="absolute inset-y-0 right-0 w-full max-w-md bg-paper flex flex-col">
        <div className="flex items-center justify-between px-6 h-16 border-b border-line">
          <h2 className="text-xl">Sepet {cart && cart.itemCount > 0 && <span className="text-ink-soft text-base">({cart.itemCount})</span>}</h2>
          <button onClick={() => setOpen(false)} aria-label="Kapat"><CloseIcon /></button>
        </div>
        {!cart || cart.items.length === 0 ? (
          <div className="flex-1 flex flex-col items-center justify-center gap-5 px-6 text-center">
            <p className="text-ink-soft">Sepetiniz şu an boş.</p>
            <Link href="/urunler?sirala=yeni" className="btn-outline" onClick={() => setOpen(false)}>Yeni gelenlere bakın</Link>
          </div>
        ) : (
          <>
            <div className="px-6 pt-5"><FreeShippingBar cart={cart} /></div>
            <div className="flex-1 overflow-y-auto px-6"><CartLines cart={cart} compact /></div>
            <div className="border-t border-line px-6 py-5 space-y-4">
              <div className="flex justify-between text-[15px]">
                <span>Ara toplam</span>
                <span className="tabular-nums">{tl(cart.subtotal, true)}</span>
              </div>
              <div className="grid grid-cols-2 gap-3">
                <Link href="/sepet" className="btn-outline" onClick={() => setOpen(false)}>Sepete git</Link>
                <Link href="/odeme" className="btn-primary" onClick={() => setOpen(false)}>Satın al</Link>
              </div>
            </div>
          </>
        )}
      </aside>
    </div>
  );
}

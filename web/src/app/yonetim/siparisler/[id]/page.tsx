"use client";

import { useParams } from "next/navigation";
import { useState } from "react";
import { useAutoReload } from "@/components/admin/admin-context";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { statusPill } from "@/components/store/account-pages";
import { AddressText } from "@/components/store/address-form";
import { api, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { fmtDateTime, tlExact } from "@/lib/format";

const actionLabel: Record<string, string> = {
  Hazirlaniyor: "Hazırlamaya al", Kargoda: "Kargoya verildi", TeslimEdildi: "Teslim edildi",
  IptalEdildi: "İptal et (stoğa geri ekle)", IadeEdildi: "İade al (stoğa geri ekle)",
};

export default function OrderAdminDetail() {
  const { id } = useParams<{ id: string }>();
  const order = useLoad(() => unwrap(api.GET("/api/admin/orders/{id}", { params: { path: { id } } })), [id]);
  useAutoReload(order.reload, { orders: true });
  const [tracking, setTracking] = useState("");
  const [note, setNote] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const o = order.data;

  const act = async (fn: () => Promise<Schemas["OrderDetailDto"]>) => {
    setBusy(true); setErr(null);
    try { order.setData(await fn()); setNote(""); } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };

  return (
    <>
      <PageHead title={o ? `Sipariş ${o.number}` : "Sipariş"}>
        {o && <span className={statusPill(o.status)}>{o.statusText}</span>}
        <button className="btn-outline btn-sm" onClick={() => window.print()}>Yazdır</button>
      </PageHead>
      <ErrorNote error={order.error ?? err} />
      {o && (
        <div className="px-5 md:px-8 py-6 grid xl:grid-cols-[1fr_380px] gap-10">
          <div className="space-y-8 min-w-0">
            <table className="tbl">
              <thead><tr><th>Ürün</th><th>Barkod</th><th className="num">Adet</th><th className="num">Birim</th><th className="num">Tutar</th></tr></thead>
              <tbody>
                {o.lines.map((l) => (
                  <tr key={l.variantId}>
                    <td className="flex items-center gap-3">
                      <div className="w-9 h-12 bg-paper-deep shrink-0">{l.image && <img src={`${l.image}-400.webp`} alt="" className="size-full object-cover" />}</div>
                      <span>{l.productName}<span className="block text-ink-soft text-[12px]">{l.color} / {l.size}</span></span>
                    </td>
                    <td className="tabular-nums">{l.barcode}</td>
                    <td className="num">{l.quantity}</td>
                    <td className="num">{tlExact(l.unitPrice)}</td>
                    <td className="num">{tlExact(l.lineTotal)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot className="text-[13px]">
                <tr><td colSpan={4} className="text-right text-ink-soft">Ara toplam</td><td className="num">{tlExact(o.subtotal)}</td></tr>
                {o.discount > 0 && <tr><td colSpan={4} className="text-right text-ink-soft">İndirim ({o.couponCode})</td><td className="num">−{tlExact(o.discount)}</td></tr>}
                <tr><td colSpan={4} className="text-right text-ink-soft">Kargo</td><td className="num">{tlExact(o.shippingFee)}</td></tr>
                <tr><td colSpan={4} className="text-right">Toplam</td><td className="num font-medium">{tlExact(o.total)}</td></tr>
              </tfoot>
            </table>

            <div className="grid sm:grid-cols-2 gap-8">
              <div><p className="eyebrow mb-2">Teslimat</p><AddressText a={o.shippingAddress} />{o.customerEmail && <p className="text-[13px] text-ink-soft mt-1">{o.customerEmail}</p>}</div>
              <div className="text-[13.5px] space-y-1">
                <p className="eyebrow mb-2">Ödeme</p>
                <p>{o.paymentMethodText} · {o.isPaid ? <span className="text-olive-dark">ödendi</span> : <span className="text-warn">ödenmedi</span>}</p>
                {o.customerNote && <p className="mt-3"><span className="text-ink-soft">Müşteri notu:</span> {o.customerNote}</p>}
              </div>
            </div>

            <div>
              <p className="eyebrow mb-3">Geçmiş</p>
              <ol className="space-y-2 text-[13px]">
                {o.history.map((h, i) => (
                  <li key={i} className="flex gap-4"><span className="text-ink-soft w-40 shrink-0">{fmtDateTime(h.createdAt)}</span><span>{h.statusText}{h.note && <span className="text-ink-soft"> — {h.note}</span>}</span></li>
                ))}
              </ol>
            </div>
          </div>

          <aside className="no-print space-y-6">
            {o.paymentMethod === "Havale" && !o.isPaid && o.status === "OdemeBekleniyor" && (
              <div className="border border-line-strong p-4">
                <p className="text-[13px] mb-3">Havale ulaştıysa onaylayın; sipariş hazırlamaya alınır.</p>
                <button className="btn-accent w-full" disabled={busy} onClick={() => act(() => unwrap(api.POST("/api/admin/orders/{id}/paid", { params: { path: { id } } })))}>Ödeme alındı</button>
              </div>
            )}

            <div className="space-y-3">
              <div>
                <label className="label">Kargo takip numarası</label>
                <div className="flex gap-2">
                  <input className="field !h-10" defaultValue={o.trackingNumber ?? ""} onChange={(e) => setTracking(e.target.value)} />
                  <button className="btn-outline !h-10" disabled={busy} onClick={() => act(() => unwrap(api.PUT("/api/admin/orders/{id}/tracking", { params: { path: { id } }, body: { trackingNumber: tracking || null } })))}>Kaydet</button>
                </div>
              </div>
              <div><label className="label">Not (geçmişe yazılır)</label><input className="field !h-10" value={note} onChange={(e) => setNote(e.target.value)} /></div>
            </div>

            {o.nextStatuses.length > 0 && (
              <div className="space-y-2">
                <p className="eyebrow">Durumu değiştir</p>
                {o.nextStatuses.map((s) => (
                  <button key={s} disabled={busy}
                    className={s === "IptalEdildi" || s === "IadeEdildi" ? "btn-outline w-full !text-danger" : "btn-primary w-full"}
                    onClick={() => {
                      if ((s === "IptalEdildi" || s === "IadeEdildi") && !confirm("Ürünler stoğa geri eklenecek. Onaylıyor musunuz?")) return;
                      act(() => unwrap(api.POST("/api/admin/orders/{id}/status", { params: { path: { id } }, body: { status: s, note: note || null, trackingNumber: tracking || null } })));
                    }}>
                    {actionLabel[s] ?? s}
                  </button>
                ))}
              </div>
            )}
          </aside>
        </div>
      )}
    </>
  );
}

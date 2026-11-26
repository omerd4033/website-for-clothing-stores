"use client";

import { useState } from "react";
import { useBarcodeScanner } from "@/components/admin/barcode";
import { printReceipt, Receipt } from "@/components/admin/receipt";
import { PageHead } from "@/components/admin/shell";
import { DateRange, ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { api, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { cx, fmtDateTime, todayLocal, tlExact } from "@/lib/format";

type Sale = Schemas["SaleDto"];

function ReturnPanel({ sale, onDone }: { sale: Sale; onDone: (s: Sale) => void }) {
  const [qty, setQty] = useState<Record<string, number>>({});
  const [method, setMethod] = useState<Schemas["PosPaymentMethod"]>(sale.paymentMethod);
  const [reason, setReason] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const refund = sale.lines.reduce((s, l) => s + (qty[l.id] ?? 0) * (l.lineTotal / l.quantity), 0);

  return (
    <div className="space-y-4">
      <h2 className="text-xl">İade</h2>
      {err && <p className="notice-error">{err}</p>}
      <table className="tbl">
        <thead><tr><th>Ürün</th><th className="num">Satılan</th><th className="num">İade edilen</th><th className="num">Bu iade</th></tr></thead>
        <tbody>
          {sale.lines.map((l) => {
            const max = l.quantity - l.returnedQuantity;
            return (
              <tr key={l.id}>
                <td>{l.productName}<span className="text-ink-soft"> · {l.color}/{l.size}</span></td>
                <td className="num">{l.quantity}</td>
                <td className="num">{l.returnedQuantity}</td>
                <td className="num">
                  <input type="number" min={0} max={max} disabled={max === 0} value={qty[l.id] ?? 0}
                    onChange={(e) => setQty({ ...qty, [l.id]: Math.max(0, Math.min(max, +e.target.value)) })}
                    className="field !h-10 !w-20 text-right" aria-label={`${l.productName} iade adedi`} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
      <div className="grid sm:grid-cols-2 gap-3">
        <div>
          <label className="label">İade yöntemi</label>
          <div className="grid grid-cols-3 gap-2">
            {(["Nakit", "Kart", "Havale"] as const).map((m) => (
              <button key={m} onClick={() => setMethod(m)} className={cx("h-11 border text-[13px]", method === m ? "border-ink bg-ink text-paper" : "border-line-strong")}>{m}</button>
            ))}
          </div>
        </div>
        <div><label className="label">Neden</label><input className="field" value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Beden uymadı, kusurlu…" /></div>
      </div>
      <div className="flex items-center justify-between">
        <span className="text-[15px]">İade tutarı: <b className="font-medium tabular-nums">{tlExact(Math.round(refund * 100) / 100)}</b></span>
        <button className="btn-primary" disabled={busy || refund <= 0} onClick={async () => {
          setBusy(true); setErr(null);
          try {
            onDone(await unwrap(api.POST("/api/admin/pos/sales/{id}/returns", {
              params: { path: { id: sale.id } },
              body: { lines: Object.entries(qty).filter(([, q]) => q > 0).map(([saleLineId, quantity]) => ({ saleLineId, quantity })), refundMethod: method, reason: reason || null },
            })));
            setQty({});
          } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
        }}>İadeyi onayla</button>
      </div>
    </div>
  );
}

export default function SalesPage() {
  const [range, setRange] = useState({ from: todayLocal(), to: todayLocal() });
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<Sale | null>(null);
  const [number, setNumber] = useState("");
  const [err, setErr] = useState<string | null>(null);

  const list = useLoad(() => unwrap(api.GET("/api/admin/pos/sales", { params: { query: { from: range.from, to: range.to, page, pageSize: 30 } } })), [range, page]);

  const open = async (fn: () => Promise<Sale>) => {
    setErr(null);
    try { setSelected(await fn()); } catch (e) { setErr(errorMessage(e)); }
  };
  const byNumber = (n: string) => open(() => unwrap(api.GET("/api/admin/pos/sales/by-number/{number}", { params: { path: { number: n.trim() } } })));
  // Fişin altındaki barkod okutulunca fiş açılır.
  useBarcodeScanner((c) => byNumber(c), !selected);

  return (
    <>
      <PageHead title="Fişler ve iade">
        <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); if (number) byNumber(number); }}>
          <input className="field !h-9 !w-44 !text-[13px]" placeholder="Fiş no (K26…)" value={number} onChange={(e) => setNumber(e.target.value.toUpperCase())} data-scan="true" />
          <button className="btn-outline btn-sm">Bul</button>
        </form>
      </PageHead>
      <ErrorNote error={err ?? list.error} />
      <div className="grid xl:grid-cols-[1fr_440px]">
        <div className="min-w-0">
          <div className="px-5 md:px-8 py-3"><DateRange from={range.from} to={range.to} onChange={(f, t) => { setRange({ from: f, to: t }); setPage(1); }} /></div>
          <div className="overflow-x-auto">
            <table className="tbl">
              <thead><tr><th>Fiş</th><th>Tarih</th><th>Ödeme</th><th className="num">Adet</th><th className="num">Tutar</th><th></th></tr></thead>
              <tbody>
                {list.data?.items.map((s) => (
                  <tr key={s.id} className={cx("cursor-pointer", selected?.id === s.id && "bg-paper-deep")} onClick={() => open(() => unwrap(api.GET("/api/admin/pos/sales/{id}", { params: { path: { id: s.id } } })))}>
                    <td className="tabular-nums">{s.number}</td>
                    <td>{fmtDateTime(s.createdAt)}</td>
                    <td>{s.paymentMethod}</td>
                    <td className="num">{s.itemCount}</td>
                    <td className="num">{tlExact(s.total)}</td>
                    <td>{s.hasReturn && <span className="pill pill-warn">İade var</span>}</td>
                  </tr>
                ))}
                {list.data?.items.length === 0 && <tr><td colSpan={6} className="text-ink-soft text-center py-8">Bu aralıkta satış yok.</td></tr>}
              </tbody>
            </table>
          </div>
          {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
        </div>
        {selected && (
          <aside className="border-l border-line p-5 space-y-6">
            <div className="flex justify-between no-print">
              <button className="btn-outline btn-sm" onClick={printReceipt}>Yazdır</button>
              <button className="text-[13px] text-ink-soft" onClick={() => setSelected(null)}>Kapat</button>
            </div>
            <div className="border border-line"><Receipt sale={selected} /></div>
            <div className="no-print"><ReturnPanel key={selected.id + selected.returns.length} sale={selected} onDone={(s) => { setSelected(s); list.reload(); }} /></div>
          </aside>
        )}
      </div>
    </>
  );
}

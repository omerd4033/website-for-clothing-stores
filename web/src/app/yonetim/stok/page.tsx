"use client";

import { useState } from "react";
import { useAutoReload } from "@/components/admin/admin-context";
import { CameraScanner, useBarcodeScanner } from "@/components/admin/barcode";
import { PageHead } from "@/components/admin/shell";
import { DateRange, ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { api, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cx, fmtDateTime, todayLocal } from "@/lib/format";

type Item = Schemas["VariantLookupDto"];
type Tab = "kabul" | "sayim" | "duzeltme" | "hareketler" | "az";

/** Okutulan ürünleri adetleriyle toplayan ortak liste (mal kabul ve sayım). */
function ScanList({ mode }: { mode: "kabul" | "sayim" }) {
  const [rows, setRows] = useState<(Item & { qty: number })[]>([]);
  const [code, setCode] = useState("");
  const [reference, setReference] = useState("");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [camera, setCamera] = useState(false);
  const [busy, setBusy] = useState(false);

  const scan = async (c: string) => {
    setCode("");
    try {
      const item = await unwrap(api.GET("/api/admin/pos/lookup/{barcode}", { params: { path: { barcode: c.trim() } } }));
      setRows((r) => {
        const ex = r.find((x) => x.variantId === item.variantId);
        return ex ? r.map((x) => (x.variantId === item.variantId ? { ...x, qty: x.qty + 1 } : x)) : [{ ...item, qty: 1 }, ...r];
      });
      setMsg({ ok: true, text: `${item.productName} · ${item.color}/${item.size}` });
    } catch (e) { setMsg({ ok: false, text: errorMessage(e) }); }
  };
  useBarcodeScanner(scan, !camera);

  const submit = async () => {
    setBusy(true); setMsg(null);
    try {
      if (mode === "kabul") {
        const r = await unwrap(api.POST("/api/admin/stock/receive", { body: { lines: rows.map((x) => ({ variantId: x.variantId, quantity: x.qty })), reference: reference || null, note: null } }));
        setMsg({ ok: true, text: `${r.received} adet stoğa eklendi.` });
      } else {
        const r = await unwrap(api.POST("/api/admin/stock/count", { body: { lines: rows.map((x) => ({ variantId: x.variantId, countedStock: x.qty })), note: reference || "Sayım" } }));
        setMsg({ ok: true, text: `${r.lines} ürün sayıldı, ${r.changed} üründe fark vardı (toplam ${r.totalDelta > 0 ? "+" : ""}${r.totalDelta}).` });
      }
      setRows([]); setReference("");
    } catch (e) { setMsg({ ok: false, text: errorMessage(e) }); } finally { setBusy(false); }
  };

  return (
    <div className="px-5 md:px-8 py-5 space-y-4 max-w-4xl">
      <p className="text-[13px] text-ink-soft">
        {mode === "kabul"
          ? "Gelen ürünleri okutun; her okutma adedi bir artırır. Bitince onaylayın, stok tek işlemde güncellenir."
          : "Raftaki ürünleri okutun. Onaylayınca okutulan ürünlerin stoğu sayılan adede eşitlenir, fark hareket olarak kaydedilir. Okutulmayan ürünler değişmez."}
      </p>
      <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); if (code) scan(code); }}>
        <input data-scan="true" autoFocus value={code} onChange={(e) => setCode(e.target.value)} placeholder="Barkod okutun" className="field !h-12 !text-[16px] max-w-sm" />
        <button className="btn-outline !h-12" type="button" onClick={() => setCamera(true)}>Kamera</button>
      </form>
      {msg && <p className={msg.ok ? "notice-ok" : "notice-error"}>{msg.text}</p>}
      {rows.length > 0 && (
        <>
          <table className="tbl">
            <thead><tr><th>Ürün</th><th>Barkod</th><th className="num">Mevcut stok</th><th className="num">{mode === "kabul" ? "Gelen" : "Sayılan"}</th><th></th></tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.variantId}>
                  <td>{r.productName}<span className="text-ink-soft"> · {r.color}/{r.size}</span></td>
                  <td className="tabular-nums">{r.barcode}</td>
                  <td className="num">{r.stock}</td>
                  <td className="num"><input type="number" min={0} value={r.qty} onChange={(e) => setRows(rows.map((x) => (x.variantId === r.variantId ? { ...x, qty: Math.max(0, +e.target.value) } : x)))} className="field !h-9 !w-20 text-right" /></td>
                  <td><button className="text-[12px] text-ink-faint hover:text-danger" onClick={() => setRows(rows.filter((x) => x.variantId !== r.variantId))}>Çıkar</button></td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="flex flex-wrap gap-3 items-center">
            <input className="field !h-10 max-w-xs" value={reference} onChange={(e) => setReference(e.target.value)} placeholder={mode === "kabul" ? "İrsaliye / fatura no" : "Not (ör. Kasım sayımı)"} />
            <button className="btn-primary" disabled={busy} onClick={submit}>
              {mode === "kabul" ? `${rows.reduce((s, r) => s + r.qty, 0)} adedi stoğa ekle` : "Sayımı onayla"}
            </button>
          </div>
        </>
      )}
      {camera && <CameraScanner onScan={scan} onClose={() => setCamera(false)} />}
    </div>
  );
}

function Adjust() {
  const [item, setItem] = useState<Item | null>(null);
  const [code, setCode] = useState("");
  const [stock, setStock] = useState("");
  const [note, setNote] = useState("");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const find = async (c: string) => {
    setCode(""); setMsg(null);
    try { const i = await unwrap(api.GET("/api/admin/pos/lookup/{barcode}", { params: { path: { barcode: c.trim() } } })); setItem(i); setStock(String(i.stock)); }
    catch (e) { setMsg({ ok: false, text: errorMessage(e) }); }
  };
  useBarcodeScanner(find);
  return (
    <div className="px-5 md:px-8 py-5 space-y-4 max-w-xl">
      <p className="text-[13px] text-ink-soft">Hasarlı, kayıp veya hatalı girilmiş stoklar için. Açıklama zorunludur ve denetim kaydına yazılır.</p>
      <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); if (code) find(code); }}>
        <input data-scan="true" value={code} onChange={(e) => setCode(e.target.value)} placeholder="Barkod" className="field !h-11" />
        <button className="btn-outline">Bul</button>
      </form>
      {msg && <p className={msg.ok ? "notice-ok" : "notice-error"}>{msg.text}</p>}
      {item && (
        <form className="space-y-3 border-t border-line pt-4" onSubmit={async (e) => {
          e.preventDefault(); setMsg(null);
          try {
            const r = await unwrap(api.POST("/api/admin/stock/adjust", { body: { variantId: item.variantId, newStock: +stock, note } }));
            setMsg({ ok: true, text: `Stok ${r.stock} olarak güncellendi.` }); setItem({ ...item, stock: r.stock }); setNote("");
          } catch (ex) { setMsg({ ok: false, text: errorMessage(ex) }); }
        }}>
          <p className="text-[14px]">{item.productName} · {item.color}/{item.size} <span className="text-ink-soft">(şu an {item.stock})</span></p>
          <div className="grid grid-cols-[120px_1fr] gap-3">
            <div><label className="label">Yeni stok</label><input type="number" min={0} className="field" value={stock} onChange={(e) => setStock(e.target.value)} /></div>
            <div><label className="label">Açıklama</label><input className="field" value={note} onChange={(e) => setNote(e.target.value)} placeholder="Ör. 1 adet lekeli, satıştan çekildi" required /></div>
          </div>
          <button className="btn-primary">Düzelt</button>
        </form>
      )}
    </div>
  );
}

function Movements() {
  const [range, setRange] = useState({ from: todayLocal(-6), to: todayLocal() });
  const [type, setType] = useState<Schemas["StockMovementType"] | "">("");
  const [page, setPage] = useState(1);
  const list = useLoad(() => unwrap(api.GET("/api/admin/stock/movements", { params: { query: { from: range.from, to: range.to, type: type || undefined, page, pageSize: 50 } } })), [range, type, page]);
  useAutoReload(list.reload, { stock: true });
  const types: Schemas["StockMovementType"][] = ["MalKabul", "MagazaSatis", "MagazaIade", "OnlineSiparis", "OnlineIptal", "OnlineIade", "Sayim", "Duzeltme"];
  return (
    <>
      <div className="px-5 md:px-8 py-3 flex flex-wrap gap-3 items-center">
        <DateRange from={range.from} to={range.to} onChange={(f, t) => { setRange({ from: f, to: t }); setPage(1); }} />
        <select className="field !h-9 !w-auto !text-[13px]" value={type} onChange={(e) => { setType(e.target.value as typeof type); setPage(1); }}>
          <option value="">Tüm hareketler</option>
          {types.map((t) => <option key={t} value={t}>{t}</option>)}
        </select>
      </div>
      <ErrorNote error={list.error} />
      <div className="overflow-x-auto">
        <table className="tbl">
          <thead><tr><th>Zaman</th><th>Ürün</th><th>Hareket</th><th className="num">Miktar</th><th className="num">Sonraki stok</th><th>Referans</th><th>Kullanıcı</th></tr></thead>
          <tbody>
            {list.data?.items.map((m) => (
              <tr key={m.id}>
                <td className="whitespace-nowrap">{fmtDateTime(m.createdAt)}</td>
                <td>{m.productName}<span className="text-ink-soft"> · {m.color}/{m.size}</span></td>
                <td>{m.typeText}{m.note && <span className="block text-[11.5px] text-ink-faint">{m.note}</span>}</td>
                <td className={cx("num", m.quantity < 0 ? "text-danger" : "text-olive-dark")}>{m.quantity > 0 ? `+${m.quantity}` : m.quantity}</td>
                <td className="num">{m.stockAfter}</td>
                <td className="tabular-nums text-ink-soft">{m.reference}</td>
                <td className="text-ink-soft">{m.user}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
    </>
  );
}

function LowStock() {
  const list = useLoad(() => unwrap(api.GET("/api/admin/stock/low")), []);
  useAutoReload(list.reload, { stock: true });
  return (
    <>
      <ErrorNote error={list.error} />
      <table className="tbl">
        <thead><tr><th>Ürün</th><th>Barkod</th><th className="num">Stok</th></tr></thead>
        <tbody>
          {list.data?.map((v) => (
            <tr key={v.variantId}>
              <td>{v.productName}<span className="text-ink-soft"> · {v.color}/{v.size}</span></td>
              <td className="tabular-nums">{v.barcode}</td>
              <td className={cx("num", v.stock === 0 ? "text-danger" : "text-warn")}>{v.stock}</td>
            </tr>
          ))}
          {list.data?.length === 0 && <tr><td colSpan={3} className="text-center text-ink-soft py-8">Az stoklu ürün yok.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export default function StockPage() {
  const { isAdmin } = useAuth();
  const [tab, setTab] = useState<Tab>("kabul");
  const tabs: [Tab, string, boolean][] = [["kabul", "Mal kabul", true], ["sayim", "Sayım", isAdmin], ["duzeltme", "Düzeltme", isAdmin], ["hareketler", "Hareketler", true], ["az", "Az stok", true]];
  return (
    <>
      <PageHead title="Stok" />
      <div className="flex gap-1 px-5 md:px-8 border-b border-line overflow-x-auto">
        {tabs.filter(([, , show]) => show).map(([k, label]) => (
          <button key={k} onClick={() => setTab(k)} className={cx("px-3 py-3 text-[13px] border-b-2 -mb-px whitespace-nowrap", tab === k ? "border-ink" : "border-transparent text-ink-soft hover:text-ink")}>{label}</button>
        ))}
      </div>
      {tab === "kabul" && <ScanList key="kabul" mode="kabul" />}
      {tab === "sayim" && <ScanList key="sayim" mode="sayim" />}
      {tab === "duzeltme" && <Adjust />}
      {tab === "hareketler" && <Movements />}
      {tab === "az" && <LowStock />}
    </>
  );
}

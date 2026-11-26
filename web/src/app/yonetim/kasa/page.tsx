"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useAdmin } from "@/components/admin/admin-context";
import { CameraScanner, useBarcodeScanner } from "@/components/admin/barcode";
import { printReceipt, Receipt } from "@/components/admin/receipt";
import { api, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { cx, tlExact } from "@/lib/format";

type Item = Schemas["VariantLookupDto"];
type Line = Item & { quantity: number };
type Pay = Schemas["PosPaymentMethod"];
type Disc = Schemas["DiscountKind"];

const STORAGE = "kasa-sepet-v1";

export default function PosPage() {
  const [lines, setLines] = useState<Line[]>([]);
  const [code, setCode] = useState("");
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [camera, setCamera] = useState(false);
  const [search, setSearch] = useState<Item[] | null>(null);
  const [discKind, setDiscKind] = useState<Disc>("Yok");
  const [discValue, setDiscValue] = useState("");
  const [pay, setPay] = useState<Pay>("Kart");
  const [cash, setCash] = useState("");
  const [busy, setBusy] = useState(false);
  const [sale, setSale] = useState<Schemas["SaleDto"] | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const { onStock } = useAdmin();

  // Sayfa yenilense de açık sepet kaybolmasın.
  useEffect(() => {
    const s = sessionStorage.getItem(STORAGE);
    // Hidrasyondan sonra tarayıcı deposundan geri yükleme: lazy initializer sunucu/istemci HTML uyuşmazlığı yaratırdı.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (s) setLines(JSON.parse(s));
  }, []);
  useEffect(() => { sessionStorage.setItem(STORAGE, JSON.stringify(lines)); }, [lines]);

  // Başka kasada veya online satılınca stok bilgisi anında güncellenir.
  useEffect(() => onStock((updates) => setLines((ls) => ls.map((l) => {
    const u = updates.find((x) => x.variantId === l.variantId);
    return u ? { ...l, stock: u.stock } : l;
  }))), [onStock]);

  const addItem = useCallback((item: Item) => {
    setLines((ls) => {
      const ex = ls.find((l) => l.variantId === item.variantId);
      return ex ? ls.map((l) => (l.variantId === item.variantId ? { ...l, quantity: l.quantity + 1, stock: item.stock } : l)) : [{ ...item, quantity: 1 }, ...ls];
    });
    setMsg({ ok: true, text: `${item.productName} · ${item.color} / ${item.size} eklendi` });
    setSearch(null);
  }, []);

  const lookup = useCallback(async (barcode: string) => {
    const c = barcode.trim();
    if (!c) return;
    setCode("");
    try {
      if (/^\d{6,14}$/.test(c)) addItem(await unwrap(api.GET("/api/admin/pos/lookup/{barcode}", { params: { path: { barcode: c } } })));
      else {
        const res = await unwrap(api.GET("/api/admin/pos/search", { params: { query: { q: c } } }));
        if (res.length === 1) addItem(res[0]);
        else setSearch(res);
      }
    } catch (e) {
      setMsg({ ok: false, text: errorMessage(e) });
    }
    input.current?.focus();
  }, [addItem]);

  useBarcodeScanner(lookup, !sale && !camera);

  const subtotal = useMemo(() => lines.reduce((s, l) => s + l.price * l.quantity, 0), [lines]);
  const dv = parseFloat(discValue.replace(",", ".")) || 0;
  const discount = discKind === "Tutar" ? Math.min(dv, subtotal) : discKind === "Yuzde" ? Math.round(subtotal * Math.min(dv, 100)) / 100 : 0;
  const total = Math.max(0, subtotal - discount);
  const cashNum = parseFloat(cash.replace(",", ".")) || 0;
  const change = pay === "Nakit" && cashNum >= total ? cashNum - total : null;
  const overStock = lines.some((l) => l.quantity > l.stock);

  const complete = async () => {
    if (pay === "Nakit" && cash && cashNum < total) { setMsg({ ok: false, text: "Alınan nakit toplamdan az." }); return; }
    setBusy(true); setMsg(null);
    try {
      const s = await unwrap(api.POST("/api/admin/pos/sales", {
        body: {
          lines: lines.map((l) => ({ variantId: l.variantId, quantity: l.quantity })),
          discountKind: discKind, discountValue: dv, paymentMethod: pay,
          cashReceived: pay === "Nakit" && cash ? cashNum : null,
        },
      }));
      setSale(s);
      setLines([]); setDiscKind("Yok"); setDiscValue(""); setCash("");
    } catch (e) {
      setMsg({ ok: false, text: errorMessage(e) });
    } finally {
      setBusy(false);
    }
  };

  if (sale) {
    return (
      <div className="p-5 md:p-8 grid md:grid-cols-[1fr_auto] gap-8 items-start">
        <div className="no-print">
          <p className="eyebrow mb-2">Satış tamamlandı</p>
          <h1 className="text-[44px] leading-none mb-2 tabular-nums">{tlExact(sale.total)}</h1>
          {sale.change != null && sale.change > 0 && <p className="text-[22px] mb-6">Para üstü: <b className="font-medium tabular-nums">{tlExact(sale.change)}</b></p>}
          <div className="flex flex-wrap gap-3 mt-8">
            <button className="btn-primary !h-16 !px-10 !text-[15px]" onClick={() => { setSale(null); setTimeout(() => input.current?.focus(), 50); }}>Yeni satış</button>
            <button className="btn-outline !h-16 !px-8 !text-[15px]" onClick={printReceipt}>Fişi yazdır</button>
          </div>
        </div>
        <div className="border border-line shadow-[0_1px_2px_rgba(0,0,0,0.04)]"><Receipt sale={sale} /></div>
      </div>
    );
  }

  return (
    <div className="grid lg:grid-cols-[1fr_400px] min-h-[calc(100dvh-3rem)] lg:min-h-dvh">
      {/* Sol: okutma ve sepet */}
      <section className="flex flex-col border-r border-line min-w-0">
        <form className="flex gap-2 p-4 border-b border-line" onSubmit={(e) => { e.preventDefault(); lookup(code); }}>
          <input ref={input} data-scan="true" autoFocus value={code} onChange={(e) => setCode(e.target.value)}
            placeholder="Barkod okutun veya ürün adı yazın" aria-label="Barkod veya ürün adı"
            className="field !h-14 !text-[17px] flex-1" />
          <button className="btn-outline !h-14 !px-5" type="button" onClick={() => setCamera(true)}>Kamera</button>
          <button className="btn-primary !h-14 !px-6">Ekle</button>
        </form>
        {msg && <p className={cx("mx-4 mt-3", msg.ok ? "notice-ok" : "notice-error")}>{msg.text}</p>}

        {search && (
          <div className="m-4 border border-line-strong">
            <div className="flex justify-between px-4 py-2 border-b border-line text-[12px] text-ink-soft">
              <span>{search.length} sonuç</span><button onClick={() => setSearch(null)}>Kapat</button>
            </div>
            <ul className="max-h-80 overflow-y-auto divide-y divide-line">
              {search.map((s) => (
                <li key={s.variantId}>
                  <button disabled={s.stock <= 0} onClick={() => addItem(s)} className="w-full flex items-center gap-4 px-4 py-3 text-left hover:bg-paper-deep disabled:opacity-40 min-h-14">
                    <span className="flex-1">{s.productName}<span className="text-ink-soft"> · {s.color} / {s.size}</span></span>
                    <span className="text-[12px] text-ink-soft tabular-nums">{s.stock} stok</span>
                    <span className="tabular-nums w-24 text-right">{tlExact(s.price)}</span>
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}

        <ul className="flex-1 overflow-y-auto divide-y divide-line">
          {lines.length === 0 && <li className="p-10 text-center text-ink-soft text-[14px]">Ürün okutun. USB okuyucu için alana tıklamanız gerekmez.</li>}
          {lines.map((l) => (
            <li key={l.variantId} className="flex items-center gap-4 px-4 py-3">
              <div className="w-12 h-16 bg-paper-deep shrink-0">{l.image && <img src={`${l.image}-400.webp`} alt="" className="size-full object-cover" />}</div>
              <div className="flex-1 min-w-0">
                <p className="text-[15px] truncate">{l.productName}</p>
                <p className="text-[13px] text-ink-soft">{l.color} / {l.size} · <span className="tabular-nums">{l.barcode}</span></p>
                {l.quantity > l.stock && <p className="text-[12.5px] text-danger">Stokta {l.stock} adet var</p>}
              </div>
              <div className="flex items-center border border-line-strong">
                <button className="w-12 h-12 text-xl" aria-label="Azalt" onClick={() => setLines((ls) => ls.flatMap((x) => x.variantId !== l.variantId ? [x] : x.quantity > 1 ? [{ ...x, quantity: x.quantity - 1 }] : []))}>−</button>
                <span className="w-10 text-center tabular-nums text-[16px]">{l.quantity}</span>
                <button className="w-12 h-12 text-xl" aria-label="Artır" onClick={() => setLines((ls) => ls.map((x) => (x.variantId === l.variantId ? { ...x, quantity: x.quantity + 1 } : x)))}>+</button>
              </div>
              <span className="w-28 text-right tabular-nums text-[15px]">{tlExact(l.price * l.quantity)}</span>
              <button className="w-10 h-12 text-ink-faint hover:text-danger" aria-label="Satırı sil" onClick={() => setLines((ls) => ls.filter((x) => x.variantId !== l.variantId))}>✕</button>
            </li>
          ))}
        </ul>
      </section>

      {/* Sağ: ödeme */}
      <aside className="bg-paper-deep/50 p-5 flex flex-col gap-5">
        <div>
          <p className="eyebrow mb-2">İndirim</p>
          <div className="grid grid-cols-3 gap-2 mb-2">
            {(["Yok", "Yuzde", "Tutar"] as Disc[]).map((k) => (
              <button key={k} onClick={() => setDiscKind(k)} className={cx("h-12 border text-[14px]", discKind === k ? "border-ink bg-ink text-paper" : "border-line-strong bg-paper")}>
                {k === "Yok" ? "Yok" : k === "Yuzde" ? "%" : "₺"}
              </button>
            ))}
          </div>
          {discKind !== "Yok" && (
            <input inputMode="decimal" value={discValue} onChange={(e) => setDiscValue(e.target.value)} className="field !h-12" placeholder={discKind === "Yuzde" ? "Yüzde" : "Tutar (₺)"} aria-label="İndirim değeri" />
          )}
        </div>

        <div>
          <p className="eyebrow mb-2">Ödeme</p>
          <div className="grid grid-cols-3 gap-2">
            {(["Nakit", "Kart", "Havale"] as Pay[]).map((p) => (
              <button key={p} onClick={() => setPay(p)} className={cx("h-16 border text-[15px]", pay === p ? "border-ink bg-ink text-paper" : "border-line-strong bg-paper")}>{p}</button>
            ))}
          </div>
          {pay === "Nakit" && (
            <div className="mt-3 space-y-2">
              <input inputMode="decimal" value={cash} onChange={(e) => setCash(e.target.value)} className="field !h-12 !text-[17px]" placeholder="Alınan nakit" aria-label="Alınan nakit" />
              <div className="grid grid-cols-4 gap-2">
                {[Math.ceil(total), 500, 1000, 2000].filter((v, i, a) => v > 0 && a.indexOf(v) === i).map((v) => (
                  <button key={v} onClick={() => setCash(String(v))} className="h-11 border border-line-strong bg-paper text-[13px] tabular-nums">{v.toLocaleString("tr-TR")}</button>
                ))}
              </div>
            </div>
          )}
        </div>

        <dl className="mt-auto space-y-2 text-[15px] border-t border-line pt-4">
          <div className="flex justify-between"><dt className="text-ink-soft">Ara toplam</dt><dd className="tabular-nums">{tlExact(subtotal)}</dd></div>
          {discount > 0 && <div className="flex justify-between"><dt className="text-ink-soft">İndirim</dt><dd className="tabular-nums">−{tlExact(discount)}</dd></div>}
          <div className="flex justify-between text-[28px] font-serif pt-2"><dt>Toplam</dt><dd className="tabular-nums">{tlExact(total)}</dd></div>
          {change != null && <div className="flex justify-between text-[17px]"><dt>Para üstü</dt><dd className="tabular-nums">{tlExact(change)}</dd></div>}
        </dl>
        <button disabled={busy || lines.length === 0 || overStock} onClick={complete} className="btn-accent !h-20 !text-[17px] w-full">
          {busy ? "İşleniyor…" : "Satışı tamamla"}
        </button>
        {lines.length > 0 && <button className="text-[13px] text-ink-soft hover:text-ink" onClick={() => setLines([])}>Sepeti temizle</button>}
      </aside>

      {camera && <CameraScanner onScan={(c) => { lookup(c); }} onClose={() => setCamera(false)} />}
    </div>
  );
}

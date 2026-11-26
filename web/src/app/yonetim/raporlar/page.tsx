"use client";

import { useState } from "react";
import { RevenueChart } from "@/components/admin/revenue-chart";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { DateRange, ErrorNote, Stat, useLoad } from "@/components/admin/ui";
import { api, download, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { cx, tl, tlExact, todayLocal } from "@/lib/format";

type Group = Schemas["ReportGrouping"];

function Reports() {
  const [range, setRange] = useState({ from: todayLocal(-29), to: todayLocal() });
  const [group, setGroup] = useState<Group>("Gun");
  const [err, setErr] = useState<string | null>(null);
  const q = { from: range.from, to: range.to };

  const sales = useLoad(() => unwrap(api.GET("/api/admin/reports/sales", { params: { query: { ...q, group } } })), [range, group]);
  const best = useLoad(() => unwrap(api.GET("/api/admin/reports/best-sellers", { params: { query: { ...q, take: 15 } } })), [range]);
  const stock = useLoad(() => unwrap(api.GET("/api/admin/reports/stock-value")), []);
  const s = sales.data;

  const csv = async (path: string, name: string) => {
    try { await download(`/api/admin/reports/${path}?from=${range.from}&to=${range.to}&group=${group}`, name); } catch (e) { setErr(errorMessage(e)); }
  };

  return (
    <>
      <PageHead title="Raporlar">
        <button className="btn-outline btn-sm" onClick={() => csv("sales.csv", `satis-${range.from}-${range.to}.csv`)}>Satış CSV</button>
        <button className="btn-outline btn-sm" onClick={() => csv("best-sellers.csv", `cok-satanlar-${range.from}-${range.to}.csv`)}>Çok satanlar CSV</button>
      </PageHead>
      <div className="px-5 md:px-8 py-3 flex flex-wrap gap-4 items-center justify-between">
        <DateRange from={range.from} to={range.to} onChange={(f, t) => setRange({ from: f, to: t })} />
        <div className="flex gap-1">
          {(["Gun", "Hafta", "Ay"] as Group[]).map((g) => (
            <button key={g} onClick={() => setGroup(g)} className={cx("btn-sm btn", group === g ? "btn-primary" : "btn-outline")}>{g === "Gun" ? "Günlük" : g === "Hafta" ? "Haftalık" : "Aylık"}</button>
          ))}
        </div>
      </div>
      <ErrorNote error={err ?? sales.error ?? best.error} />
      {s && (
        <div className="px-5 md:px-8 py-4 space-y-10">
          <div className="grid grid-cols-2 lg:grid-cols-6 gap-6">
            <Stat label="Ciro" value={tl(s.revenue)} />
            <Stat label="Mağaza" value={tl(s.storeRevenue)} note={s.revenue ? `%${Math.round((s.storeRevenue / s.revenue) * 100)}` : undefined} />
            <Stat label="Online" value={tl(s.onlineRevenue)} note={s.revenue ? `%${Math.round((s.onlineRevenue / s.revenue) * 100)}` : undefined} />
            <Stat label="Brüt kâr" value={tl(s.profit)} note={`Marj %${s.margin}`} />
            <Stat label="İşlem" value={String(s.orders)} note={`${s.items} adet ürün`} />
            <Stat label="Ortalama sepet" value={tl(s.averageBasket)} />
          </div>

          <RevenueChart rows={s.rows} />

          <details>
            <summary className="cursor-pointer text-[13px] text-ink-soft">Tablo olarak göster</summary>
            <div className="overflow-x-auto mt-3">
              <table className="tbl">
                <thead><tr><th>Dönem</th><th className="num">Mağaza</th><th className="num">Online</th><th className="num">Ciro</th><th className="num">Maliyet</th><th className="num">Kâr</th><th className="num">İşlem</th><th className="num">Adet</th></tr></thead>
                <tbody>
                  {s.rows.map((r) => (
                    <tr key={r.start}><td>{r.label}</td><td className="num">{tlExact(r.storeRevenue)}</td><td className="num">{tlExact(r.onlineRevenue)}</td><td className="num">{tlExact(r.revenue)}</td><td className="num">{tlExact(r.cost)}</td><td className="num">{tlExact(r.profit)}</td><td className="num">{r.orders}</td><td className="num">{r.items}</td></tr>
                  ))}
                </tbody>
              </table>
            </div>
          </details>

          <div className="grid xl:grid-cols-2 gap-10">
            <section>
              <h2 className="text-xl mb-3">En çok satanlar</h2>
              <table className="tbl">
                <thead><tr><th>Ürün</th><th className="num">Adet</th><th className="num">Mağaza / Online</th><th className="num">Ciro</th><th className="num">Kâr</th></tr></thead>
                <tbody>
                  {best.data?.map((b) => (
                    <tr key={b.productId}><td>{b.name}</td><td className="num">{b.quantity}</td><td className="num text-ink-soft">{b.storeQuantity} / {b.onlineQuantity}</td><td className="num">{tlExact(b.revenue ?? 0)}</td><td className="num">{tlExact(b.profit ?? 0)}</td></tr>
                  ))}
                  {best.data?.length === 0 && <tr><td colSpan={5} className="text-center text-ink-soft py-6">Bu dönemde satış yok.</td></tr>}
                </tbody>
              </table>
            </section>
            <section>
              <h2 className="text-xl mb-3">Stok değeri</h2>
              {stock.data && (
                <>
                  <div className="grid grid-cols-3 gap-6 mb-5">
                    <Stat label="Maliyet" value={tl(stock.data.costValue)} />
                    <Stat label="Satış değeri" value={tl(stock.data.retailValue)} />
                    <Stat label="Adet" value={stock.data.units.toLocaleString("tr-TR")} note={`${stock.data.variants} varyant`} />
                  </div>
                  <table className="tbl">
                    <thead><tr><th>Kategori</th><th className="num">Adet</th><th className="num">Maliyet</th><th className="num">Satış değeri</th></tr></thead>
                    <tbody>{stock.data.byCategory.map((c) => <tr key={c.category}><td>{c.category}</td><td className="num">{c.units}</td><td className="num">{tlExact(c.costValue)}</td><td className="num">{tlExact(c.retailValue)}</td></tr>)}</tbody>
                  </table>
                </>
              )}
            </section>
          </div>
        </div>
      )}
    </>
  );
}

export default function ReportsPage() {
  return <AdminOnly><Reports /></AdminOnly>;
}

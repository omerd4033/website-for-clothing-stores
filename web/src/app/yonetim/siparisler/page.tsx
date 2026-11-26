"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { useAdmin, useAutoReload } from "@/components/admin/admin-context";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { statusPill } from "@/components/store/account-pages";
import { api, unwrap, type Schemas } from "@/lib/api";
import { cx, fmtDateTime, tlExact } from "@/lib/format";

const statuses: [Schemas["OrderStatus"] | "", string][] = [
  ["", "Tümü"], ["OdemeBekleniyor", "Ödeme bekleniyor"], ["Hazirlaniyor", "Hazırlanıyor"], ["Kargoda", "Kargoda"],
  ["TeslimEdildi", "Teslim edildi"], ["IptalEdildi", "İptal"], ["IadeEdildi", "İade"],
];

export default function OrdersAdminPage() {
  const [status, setStatus] = useState<Schemas["OrderStatus"] | "">("Hazirlaniyor");
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const { clearNewOrders } = useAdmin();
  useEffect(() => { clearNewOrders(); }, [clearNewOrders]);

  const list = useLoad(() => unwrap(api.GET("/api/admin/orders", { params: { query: { status: status || undefined, q: query || undefined, page, pageSize: 50 } } })), [status, query, page]);
  useAutoReload(list.reload, { orders: true });

  return (
    <>
      <PageHead title="Online siparişler">
        <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); setQuery(q); setPage(1); }}>
          <input className="field !h-9 !w-56 !text-[13px]" placeholder="Sipariş no, ad, telefon" value={q} onChange={(e) => setQ(e.target.value)} />
          <button className="btn-outline btn-sm">Ara</button>
        </form>
      </PageHead>
      <div className="flex gap-1 px-5 md:px-8 border-b border-line overflow-x-auto">
        {statuses.map(([s, label]) => (
          <button key={s} onClick={() => { setStatus(s); setPage(1); }} className={cx("px-3 py-3 text-[13px] border-b-2 -mb-px whitespace-nowrap", status === s ? "border-ink" : "border-transparent text-ink-soft hover:text-ink")}>{label}</button>
        ))}
      </div>
      <ErrorNote error={list.error} />
      <div className="overflow-x-auto">
        <table className="tbl">
          <thead><tr><th>Sipariş</th><th>Tarih</th><th>Müşteri</th><th>Ödeme</th><th>Durum</th><th className="num">Adet</th><th className="num">Tutar</th></tr></thead>
          <tbody>
            {list.data?.items.map((o) => (
              <tr key={o.id}>
                <td><Link href={`/yonetim/siparisler/${o.id}`} className="tabular-nums hover:underline underline-offset-4">{o.number}</Link></td>
                <td className="whitespace-nowrap">{fmtDateTime(o.createdAt)}</td>
                <td>{o.customerName}</td>
                <td>{o.paymentMethod === "Havale" ? "Havale" : "Kapıda"}{o.isPaid && <span className="text-olive-dark"> · ödendi</span>}</td>
                <td><span className={statusPill(o.status)}>{o.statusText}</span></td>
                <td className="num">{o.itemCount}</td>
                <td className="num">{tlExact(o.total)}</td>
              </tr>
            ))}
            {list.data?.items.length === 0 && <tr><td colSpan={7} className="text-center text-ink-soft py-8">Sipariş yok.</td></tr>}
          </tbody>
        </table>
      </div>
      {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
    </>
  );
}

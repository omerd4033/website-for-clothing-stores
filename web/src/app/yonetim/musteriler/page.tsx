"use client";

import { useState } from "react";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { api, unwrap } from "@/lib/api";
import { fmtDate, tlExact } from "@/lib/format";

function Customers() {
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const list = useLoad(() => unwrap(api.GET("/api/admin/customers", { params: { query: { q: query || undefined, page, pageSize: 50 } } })), [query, page]);
  return (
    <>
      <PageHead title="Müşteriler">
        <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); setQuery(q); setPage(1); }}>
          <input className="field !h-9 !w-56 !text-[13px]" placeholder="Ad, e-posta, telefon" value={q} onChange={(e) => setQ(e.target.value)} />
          <button className="btn-outline btn-sm">Ara</button>
        </form>
      </PageHead>
      <ErrorNote error={list.error} />
      <div className="overflow-x-auto">
        <table className="tbl">
          <thead><tr><th>Ad soyad</th><th>E-posta</th><th>Telefon</th><th>Üyelik</th><th className="num">Sipariş</th><th className="num">Toplam harcama</th><th>Son sipariş</th></tr></thead>
          <tbody>
            {list.data?.items.map((c) => (
              <tr key={c.id}>
                <td>{c.fullName}</td><td className="text-ink-soft">{c.email}</td><td className="tabular-nums">{c.phone ?? "—"}</td>
                <td>{fmtDate(c.createdAt)}</td><td className="num">{c.orderCount}</td><td className="num">{tlExact(c.totalSpent)}</td>
                <td>{c.lastOrderAt ? fmtDate(c.lastOrderAt) : "—"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
    </>
  );
}

export default function CustomersPage() {
  return <AdminOnly><Customers /></AdminOnly>;
}

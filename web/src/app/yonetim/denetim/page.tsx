"use client";

import { useState } from "react";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { DateRange, ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { api, unwrap } from "@/lib/api";
import { fmtDateTime, todayLocal } from "@/lib/format";

const entities = ["", "Product", "ProductVariant", "ProductImage", "Category", "Brand", "Coupon", "StoreSettings", "Order", "Kullanici"];
const entityNames: Record<string, string> = {
  Product: "Ürün", ProductVariant: "Varyant", ProductImage: "Görsel", Category: "Kategori", Brand: "Marka",
  Coupon: "Kupon", StoreSettings: "Ayarlar", Order: "Sipariş", Kullanici: "Kullanıcı",
};

/** Değişiklik JSON'unu okunur satırlara çevirir: alan: eski → yeni */
function Changes({ json }: { json?: string | null }) {
  if (!json) return null;
  let obj: Record<string, unknown>;
  try { obj = JSON.parse(json); } catch { return <code className="text-[11.5px]">{json}</code>; }
  return (
    <ul className="text-[12px] space-y-0.5">
      {Object.entries(obj).slice(0, 8).map(([k, v]) => {
        const ch = v as { eski?: unknown; yeni?: unknown } | null;
        const fmt = (x: unknown) => (x == null ? "∅" : typeof x === "object" ? JSON.stringify(x) : String(x));
        return (
          <li key={k}><span className="text-ink-soft">{k}:</span>{" "}
            {ch && typeof ch === "object" && "yeni" in ch ? <>{fmt(ch.eski)} → <b className="font-medium">{fmt(ch.yeni)}</b></> : fmt(v)}
          </li>
        );
      })}
    </ul>
  );
}

function Audit() {
  const [range, setRange] = useState({ from: todayLocal(-6), to: todayLocal() });
  const [entity, setEntity] = useState("");
  const [user, setUser] = useState("");
  const [page, setPage] = useState(1);
  const list = useLoad(() => unwrap(api.GET("/api/admin/audit", { params: { query: { from: range.from, to: range.to, entity: entity || undefined, user: user || undefined, page, pageSize: 50 } } })), [range, entity, user, page]);
  return (
    <>
      <PageHead title="Denetim kaydı" />
      <div className="px-5 md:px-8 py-3 flex flex-wrap gap-3 items-center">
        <DateRange from={range.from} to={range.to} onChange={(f, t) => { setRange({ from: f, to: t }); setPage(1); }} />
        <select className="field !h-9 !w-auto !text-[13px]" value={entity} onChange={(e) => { setEntity(e.target.value); setPage(1); }}>
          {entities.map((e) => <option key={e} value={e}>{e ? entityNames[e] : "Tüm kayıtlar"}</option>)}
        </select>
        <input className="field !h-9 !w-48 !text-[13px]" placeholder="Kullanıcı e-postası" value={user} onChange={(e) => { setUser(e.target.value); setPage(1); }} />
      </div>
      <ErrorNote error={list.error} />
      <div className="overflow-x-auto">
        <table className="tbl">
          <thead><tr><th>Zaman</th><th>Kullanıcı</th><th>İşlem</th><th>Kayıt</th><th>Değişiklik</th><th>IP</th></tr></thead>
          <tbody>
            {list.data?.items.map((a) => (
              <tr key={a.id} className="align-top">
                <td className="whitespace-nowrap">{fmtDateTime(a.createdAt)}</td>
                <td>{a.userEmail ?? "sistem"}</td>
                <td>{a.action}</td>
                <td>{entityNames[a.entity] ?? a.entity}<span className="block text-[11px] text-ink-faint tabular-nums">{a.entityId?.slice(0, 8)}</span></td>
                <td className="max-w-lg"><Changes json={a.changes} /></td>
                <td className="text-ink-faint text-[11.5px]">{a.ip}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
    </>
  );
}

export default function AuditPage() {
  return <AdminOnly><Audit /></AdminOnly>;
}

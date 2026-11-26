"use client";

import Link from "next/link";
import { useState } from "react";
import { useAutoReload } from "@/components/admin/admin-context";
import { useBarcodeScanner } from "@/components/admin/barcode";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, Pager, useLoad } from "@/components/admin/ui";
import { api, unwrap } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cx, tlExact } from "@/lib/format";

export default function ProductsAdminPage() {
  const { isAdmin } = useAuth();
  const [q, setQ] = useState("");
  const [query, setQuery] = useState("");
  const [lowStock, setLowStock] = useState(false);
  const [inactive, setInactive] = useState(false);
  const [page, setPage] = useState(1);

  const list = useLoad(() => unwrap(api.GET("/api/admin/products", {
    params: { query: { q: query || undefined, lowStock: lowStock || undefined, inactive: inactive || undefined, page, pageSize: 50 } },
  })), [query, lowStock, inactive, page]);
  useAutoReload(list.reload, { stock: true });
  useBarcodeScanner((code) => { setQ(code); setQuery(code); setPage(1); });

  return (
    <>
      <PageHead title="Ürünler">
        <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); setQuery(q); setPage(1); }}>
          <input className="field !h-9 !w-56 !text-[13px]" placeholder="Ad veya barkod" value={q} onChange={(e) => setQ(e.target.value)} />
          <button className="btn-outline btn-sm">Ara</button>
        </form>
        <label className="flex items-center gap-1.5 text-[12.5px]"><input type="checkbox" checked={lowStock} onChange={(e) => { setLowStock(e.target.checked); setPage(1); }} /> Az stok</label>
        <label className="flex items-center gap-1.5 text-[12.5px]"><input type="checkbox" checked={inactive} onChange={(e) => { setInactive(e.target.checked); setPage(1); }} /> Pasif</label>
        {isAdmin && <Link href="/yonetim/urunler/yeni" className="btn-primary btn-sm">Yeni ürün</Link>}
      </PageHead>
      <ErrorNote error={list.error} />
      <div className="overflow-x-auto">
        <table className="tbl">
          <thead>
            <tr><th className="w-12"></th><th>Ürün</th><th>Kategori</th><th className="num">Fiyat</th>{isAdmin && <th className="num">Maliyet</th>}<th className="num">Stok</th><th className="num">Varyant</th><th></th></tr>
          </thead>
          <tbody>
            {list.data?.items.map((p) => (
              <tr key={p.id}>
                <td><div className="w-9 h-12 bg-paper-deep">{p.image && <img src={`${p.image}-400.webp`} alt="" className="size-full object-cover" loading="lazy" />}</div></td>
                <td><Link href={`/yonetim/urunler/${p.id}`} className="hover:underline underline-offset-4">{p.name}</Link>{p.brand && <span className="block text-[11.5px] text-ink-faint">{p.brand}</span>}</td>
                <td className="text-ink-soft">{p.category}</td>
                <td className="num">{tlExact(p.price)}</td>
                {isAdmin && <td className="num text-ink-soft">{p.cost != null ? tlExact(p.cost) : "—"}</td>}
                <td className={cx("num", p.lowStock && "text-warn")}>{p.totalStock}</td>
                <td className="num">{p.variantCount}</td>
                <td>{!p.isActive && <span className="pill">Pasif</span>}{p.lowStock && <span className="pill pill-warn ml-1">Az stok</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {list.data && <Pager page={page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />}
    </>
  );
}

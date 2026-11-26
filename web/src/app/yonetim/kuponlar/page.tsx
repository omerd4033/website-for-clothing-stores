"use client";

import { useState } from "react";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { api, ApiError, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { fmtDate, tlExact } from "@/lib/format";

type Coupon = Schemas["CouponDto"];
type Form = { id?: string; code: string; type: Schemas["CouponType"]; value: string; minOrderTotal: string; startsAt: string; endsAt: string; usageLimit: string; isActive: boolean };
const blank: Form = { code: "", type: "Yuzde", value: "10", minOrderTotal: "0", startsAt: "", endsAt: "", usageLimit: "", isActive: true };

function Coupons() {
  const list = useLoad(() => unwrap(api.GET("/api/admin/coupons")), []);
  const [f, setF] = useState<Form | null>(null);
  const [err, setErr] = useState<string | null>(null);

  const edit = (c: Coupon) => setF({
    id: c.id, code: c.code, type: c.type, value: String(c.value), minOrderTotal: String(c.minOrderTotal),
    startsAt: c.startsAt?.slice(0, 10) ?? "", endsAt: c.endsAt?.slice(0, 10) ?? "", usageLimit: c.usageLimit ? String(c.usageLimit) : "", isActive: c.isActive,
  });

  const save = async () => {
    if (!f) return;
    setErr(null);
    const body = {
      code: f.code, type: f.type, value: +f.value.replace(",", "."), minOrderTotal: +f.minOrderTotal.replace(",", ".") || 0,
      startsAt: f.startsAt ? new Date(`${f.startsAt}T00:00:00+03:00`).toISOString() : null,
      endsAt: f.endsAt ? new Date(`${f.endsAt}T23:59:59+03:00`).toISOString() : null,
      usageLimit: f.usageLimit ? +f.usageLimit : null, isActive: f.isActive,
    };
    try {
      if (f.id) await unwrap(api.PUT("/api/admin/coupons/{id}", { params: { path: { id: f.id } }, body }));
      else await unwrap(api.POST("/api/admin/coupons", { body }));
      setF(null); list.reload();
    } catch (e) {
      setErr(e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(" ") : errorMessage(e));
    }
  };

  return (
    <>
      <PageHead title="Kuponlar"><button className="btn-primary btn-sm" onClick={() => setF({ ...blank })}>Yeni kupon</button></PageHead>
      <ErrorNote error={list.error ?? err} />
      {f && (
        <div className="px-5 md:px-8 py-5 border-b border-line grid sm:grid-cols-4 gap-3 items-end max-w-5xl">
          <div><label className="label">Kod</label><input className="field uppercase" value={f.code} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} /></div>
          <div><label className="label">Tür</label><select className="field" value={f.type} onChange={(e) => setF({ ...f, type: e.target.value as Form["type"] })}><option value="Yuzde">Yüzde (%)</option><option value="Tutar">Tutar (₺)</option></select></div>
          <div><label className="label">Değer</label><input className="field" inputMode="decimal" value={f.value} onChange={(e) => setF({ ...f, value: e.target.value })} /></div>
          <div><label className="label">En az sepet (₺)</label><input className="field" inputMode="decimal" value={f.minOrderTotal} onChange={(e) => setF({ ...f, minOrderTotal: e.target.value })} /></div>
          <div><label className="label">Başlangıç</label><input type="date" className="field" value={f.startsAt} onChange={(e) => setF({ ...f, startsAt: e.target.value })} /></div>
          <div><label className="label">Bitiş</label><input type="date" className="field" value={f.endsAt} onChange={(e) => setF({ ...f, endsAt: e.target.value })} /></div>
          <div><label className="label">Kullanım limiti</label><input className="field" inputMode="numeric" value={f.usageLimit} onChange={(e) => setF({ ...f, usageLimit: e.target.value.replace(/\D/g, "") })} placeholder="Sınırsız" /></div>
          <label className="flex items-center gap-2 text-[14px] h-11"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> Aktif</label>
          <div className="sm:col-span-4 flex gap-2"><button className="btn-primary btn-sm" onClick={save}>Kaydet</button><button className="btn-outline btn-sm" onClick={() => setF(null)}>Vazgeç</button></div>
        </div>
      )}
      <table className="tbl">
        <thead><tr><th>Kod</th><th>İndirim</th><th className="num">En az sepet</th><th>Geçerlilik</th><th className="num">Kullanım</th><th>Durum</th><th></th></tr></thead>
        <tbody>
          {list.data?.map((c) => (
            <tr key={c.id}>
              <td className="font-medium tracking-wide">{c.code}</td>
              <td>{c.type === "Yuzde" ? `%${c.value}` : tlExact(c.value)}</td>
              <td className="num">{tlExact(c.minOrderTotal)}</td>
              <td className="text-ink-soft">{c.startsAt ? fmtDate(c.startsAt) : "—"} – {c.endsAt ? fmtDate(c.endsAt) : "süresiz"}</td>
              <td className="num">{c.usedCount}{c.usageLimit ? ` / ${c.usageLimit}` : ""}</td>
              <td>{c.isActive ? <span className="pill pill-olive">Aktif</span> : <span className="pill">Pasif</span>}</td>
              <td className="whitespace-nowrap text-[12.5px]">
                <button className="link mr-3" onClick={() => edit(c)}>Düzenle</button>
                <button className="text-ink-faint hover:text-danger" onClick={async () => { if (confirm(`${c.code} silinsin mi? Kullanılmışsa pasife alınır.`)) { await api.DELETE("/api/admin/coupons/{id}", { params: { path: { id: c.id } } }); list.reload(); } }}>Sil</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

export default function CouponsPage() {
  return <AdminOnly><Coupons /></AdminOnly>;
}

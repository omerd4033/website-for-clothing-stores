"use client";

import { useState } from "react";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { api, ApiError, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { fmtDate } from "@/lib/format";

const roleNames: Record<string, string> = { Yonetici: "Yönetici", Kasiyer: "Kasiyer", Musteri: "Müşteri" };

function Users() {
  const list = useLoad(() => unwrap(api.GET("/api/admin/users", { params: { query: { pageSize: 100 } } })), []);
  const [adding, setAdding] = useState(false);
  const [form, setForm] = useState({ email: "", fullName: "", password: "", role: "Kasiyer" });
  const [err, setErr] = useState<string | null>(null);

  const update = async (u: Schemas["UserRow"], patch: Partial<{ roles: string[]; isActive: boolean }>) => {
    setErr(null);
    try {
      await unwrap(api.PUT("/api/admin/users/{id}", { params: { path: { id: u.id } }, body: { fullName: u.fullName, roles: patch.roles ?? u.roles, isActive: patch.isActive ?? u.isActive } }));
      list.reload();
    } catch (e) { setErr(errorMessage(e)); }
  };

  return (
    <>
      <PageHead title="Kullanıcılar ve roller"><button className="btn-primary btn-sm" onClick={() => setAdding(true)}>Personel ekle</button></PageHead>
      <ErrorNote error={list.error ?? err} />
      {adding && (
        <form className="px-5 md:px-8 py-5 border-b border-line grid sm:grid-cols-5 gap-3 items-end max-w-5xl" onSubmit={async (e) => {
          e.preventDefault(); setErr(null);
          try { await unwrap(api.POST("/api/admin/users", { body: form })); setAdding(false); setForm({ email: "", fullName: "", password: "", role: "Kasiyer" }); list.reload(); }
          catch (ex) { setErr(ex instanceof ApiError && ex.errors ? Object.values(ex.errors).flat().join(" ") : errorMessage(ex)); }
        }}>
          <div><label className="label">Ad soyad</label><input className="field" value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} required /></div>
          <div><label className="label">E-posta</label><input type="email" className="field" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} required /></div>
          <div><label className="label">Geçici şifre</label><input className="field" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} required /></div>
          <div><label className="label">Rol</label><select className="field" value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value })}><option value="Kasiyer">Kasiyer</option><option value="Yonetici">Yönetici</option></select></div>
          <div className="flex gap-2"><button className="btn-primary btn-sm">Ekle</button><button type="button" className="btn-outline btn-sm" onClick={() => setAdding(false)}>Vazgeç</button></div>
        </form>
      )}
      <table className="tbl">
        <thead><tr><th>Ad soyad</th><th>E-posta</th><th>Rol</th><th>Eklenme</th><th>Durum</th><th></th></tr></thead>
        <tbody>
          {list.data?.items.map((u) => (
            <tr key={u.id}>
              <td>{u.fullName}</td><td className="text-ink-soft">{u.email}</td>
              <td>
                <select className="field !h-8 !w-auto !text-[12.5px]" value={u.roles.includes("Yonetici") ? "Yonetici" : "Kasiyer"}
                  onChange={(e) => update(u, { roles: [e.target.value] })}>
                  <option value="Kasiyer">{roleNames.Kasiyer}</option><option value="Yonetici">{roleNames.Yonetici}</option>
                </select>
              </td>
              <td>{fmtDate(u.createdAt)}</td>
              <td>{u.isActive ? <span className="pill pill-olive">Aktif</span> : <span className="pill pill-danger">Pasif</span>}</td>
              <td><button className="link text-[12.5px]" onClick={() => update(u, { isActive: !u.isActive })}>{u.isActive ? "Pasifleştir" : "Aktifleştir"}</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="px-5 md:px-8 py-4 text-[12px] text-ink-faint">Rol veya durum değişince kullanıcının açık oturumları en geç 1 dakika içinde geçersiz olur.</p>
    </>
  );
}

export default function UsersPage() {
  return <AdminOnly><Users /></AdminOnly>;
}

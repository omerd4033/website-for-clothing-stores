"use client";

import { useState } from "react";
import { api, ApiError, errorMessage, unwrap, type Schemas } from "@/lib/api";
import { FieldError } from "./account";

export type Address = Schemas["AddressDto"];
type Input = Schemas["AddressInput"];

const empty: Input = { title: "Ev", fullName: "", phone: "", city: "", district: "", line: "", postalCode: null };

export function AddressForm({ initial, onSaved, onCancel }: { initial?: Address; onSaved: (a: Address) => void; onCancel?: () => void }) {
  const [v, setV] = useState<Input>(initial ? { ...initial } : empty);
  const [err, setErr] = useState<ApiError | string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (k: keyof Input) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setV({ ...v, [k]: e.target.value });
  const apiErr = err instanceof ApiError ? err : null;

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true); setErr(null);
    try {
      const body = { ...v, postalCode: v.postalCode || null };
      const saved = initial
        ? await unwrap(api.PUT("/api/me/addresses/{id}", { params: { path: { id: initial.id } }, body }))
        : await unwrap(api.POST("/api/me/addresses", { body }));
      onSaved(saved);
    } catch (ex) {
      setErr(ex instanceof ApiError ? ex : errorMessage(ex));
    } finally {
      setBusy(false);
    }
  };

  return (
    <form onSubmit={submit} className="grid grid-cols-2 gap-4" noValidate>
      {err && <p className="notice-error col-span-2">{typeof err === "string" ? err : err.message}</p>}
      <div><label className="label">Adres başlığı</label><input className="field" value={v.title} onChange={set("title")} placeholder="Ev, iş…" /><FieldError msg={apiErr?.field("title")} /></div>
      <div><label className="label">Ad soyad</label><input className="field" value={v.fullName} onChange={set("fullName")} autoComplete="name" /><FieldError msg={apiErr?.field("fullName")} /></div>
      <div className="col-span-2 sm:col-span-1"><label className="label">Cep telefonu</label><input className="field" value={v.phone} onChange={set("phone")} inputMode="tel" autoComplete="tel" placeholder="05xx xxx xx xx" /><FieldError msg={apiErr?.field("phone")} /></div>
      <div className="col-span-2 sm:col-span-1"><label className="label">Posta kodu (isteğe bağlı)</label><input className="field" value={v.postalCode ?? ""} onChange={set("postalCode")} inputMode="numeric" autoComplete="postal-code" /><FieldError msg={apiErr?.field("postalCode")} /></div>
      <div><label className="label">İl</label><input className="field" value={v.city} onChange={set("city")} autoComplete="address-level1" /><FieldError msg={apiErr?.field("city")} /></div>
      <div><label className="label">İlçe</label><input className="field" value={v.district} onChange={set("district")} autoComplete="address-level2" /><FieldError msg={apiErr?.field("district")} /></div>
      <div className="col-span-2"><label className="label">Açık adres</label><textarea className="field" rows={3} value={v.line} onChange={set("line")} autoComplete="street-address" placeholder="Mahalle, cadde/sokak, bina ve daire no" /><FieldError msg={apiErr?.field("line")} /></div>
      <div className="col-span-2 flex gap-3">
        <button className="btn-primary" disabled={busy}>{busy ? "Kaydediliyor…" : "Adresi kaydet"}</button>
        {onCancel && <button type="button" className="btn-outline" onClick={onCancel}>Vazgeç</button>}
      </div>
    </form>
  );
}

export function AddressText({ a }: { a: { fullName: string; phone: string; city: string; district: string; line: string; postalCode?: string | null } }) {
  return (
    <span className="text-[13.5px] leading-relaxed text-ink-soft">
      <span className="text-ink">{a.fullName}</span> · {a.phone}<br />
      {a.line}<br />{a.district} / {a.city}{a.postalCode ? ` ${a.postalCode}` : ""}
    </span>
  );
}

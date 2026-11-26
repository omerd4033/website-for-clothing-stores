"use client";

import { useState } from "react";
import { AdminOnly, PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { api, ApiError, errorMessage, unwrap, type Schemas } from "@/lib/api";

type S = Schemas["StoreSettings"];

function Settings() {
  const data = useLoad(() => unwrap(api.GET("/api/admin/settings")), []);
  if (!data.data) return <><PageHead title="Mağaza ayarları" /><ErrorNote error={data.error} /></>;
  return <SettingsForm initial={data.data} />;
}

function SettingsForm({ initial }: { initial: S }) {
  const [s, setS] = useState<S>(initial);
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);

  const txt = (k: keyof S, label: string, opts: { wide?: boolean; area?: boolean } = {}) => (
    <div className={opts.wide ? "sm:col-span-2" : ""}>
      <label className="label">{label}</label>
      {opts.area
        ? <textarea className="field" rows={2} value={String(s[k] ?? "")} onChange={(e) => setS({ ...s, [k]: e.target.value })} />
        : <input className="field" value={String(s[k] ?? "")} onChange={(e) => setS({ ...s, [k]: e.target.value })} />}
    </div>
  );
  const numf = (k: keyof S, label: string) => (
    <div><label className="label">{label}</label><input className="field" inputMode="decimal" value={String(s[k])} onChange={(e) => setS({ ...s, [k]: Number(e.target.value.replace(",", ".")) || 0 })} /></div>
  );

  return (
    <>
      <PageHead title="Mağaza ayarları">
        <button className="btn-primary btn-sm" onClick={async () => {
          setMsg(null);
          try { setS(await unwrap(api.PUT("/api/admin/settings", { body: s }))); setMsg({ ok: true, text: "Ayarlar kaydedildi." }); }
          catch (e) { setMsg({ ok: false, text: e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(" ") : errorMessage(e) }); }
        }}>Kaydet</button>
      </PageHead>
      <div className="px-5 md:px-8 py-6 max-w-3xl space-y-8">
        {msg && <p className={msg.ok ? "notice-ok" : "notice-error"}>{msg.text}</p>}
        <section className="grid sm:grid-cols-2 gap-4">
          <h2 className="text-lg sm:col-span-2">Mağaza</h2>
          {txt("storeName", "Mağaza adı")}{txt("phone", "Telefon")}{txt("email", "E-posta")}{txt("address", "Adres", { wide: true })}
          {txt("receiptFooter", "Fiş alt notu", { wide: true, area: true })}
        </section>
        <section className="grid sm:grid-cols-2 gap-4">
          <h2 className="text-lg sm:col-span-2">Kargo ve stok</h2>
          {numf("freeShippingThreshold", "Ücretsiz kargo sınırı (₺)")}{numf("shippingFee", "Kargo ücreti (₺)")}
          {numf("lowStockThreshold", "Az stok uyarısı (adet ve altı)")}
        </section>
        <section className="grid sm:grid-cols-2 gap-4">
          <h2 className="text-lg sm:col-span-2">Havale / EFT</h2>
          {txt("bankAccountName", "Hesap sahibi")}{txt("iban", "IBAN")}
          {numf("bankTransferExpiryHours", "Ödenmezse iptal süresi (saat)")}
        </section>
      </div>
    </>
  );
}

export default function SettingsPage() {
  return <AdminOnly><Settings /></AdminOnly>;
}

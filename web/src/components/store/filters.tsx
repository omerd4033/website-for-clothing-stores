"use client";

import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useState, useTransition } from "react";
import type { Schemas } from "@/lib/api";
import { cx } from "@/lib/format";
import { CloseIcon } from "./icons";

function useParamUpdater() {
  const router = useRouter();
  const pathname = usePathname();
  const sp = useSearchParams();
  const [pending, start] = useTransition();
  const setMany = (values: Record<string, string | null>) => {
    const u = new URLSearchParams(sp.toString());
    for (const [key, value] of Object.entries(values)) {
      if (value) u.set(key, value); else u.delete(key);
    }
    u.delete("sayfa"); // filtre değişince ilk sayfaya dön
    start(() => router.push(`${pathname}?${u.toString()}`, { scroll: false }));
  };
  const set = (key: string, value: string | null) => setMany({ [key]: value });
  const toggleList = (key: string, item: string) => {
    const cur = (sp.get(key) ?? "").split(",").filter(Boolean);
    const next = cur.includes(item) ? cur.filter((x) => x !== item) : [...cur, item];
    set(key, next.length ? next.join(",") : null);
  };
  const list = (key: string) => (sp.get(key) ?? "").split(",").filter(Boolean);
  return { sp, set, setMany, toggleList, list, pending };
}

export function SortSelect() {
  const { sp, set } = useParamUpdater();
  return (
    <label className="flex items-center gap-2 text-[13px]">
      <span className="text-ink-soft">Sırala</span>
      <select value={sp.get("sirala") ?? ""} onChange={(e) => set("sirala", e.target.value || null)}
        className="bg-transparent border-b border-line-strong py-1 pr-1 focus:outline-none focus:border-ink">
        <option value="">Önerilen</option>
        <option value="yeni">En yeniler</option>
        <option value="cok-satan">Çok satanlar</option>
        <option value="fiyat-artan">Fiyat: düşükten yükseğe</option>
        <option value="fiyat-azalan">Fiyat: yüksekten düşüğe</option>
      </select>
    </label>
  );
}

export function Filters({ facets }: { facets: Schemas["FacetsDto"] }) {
  const { sp, set, setMany, toggleList, list, pending } = useParamUpdater();
  const [mobileOpen, setMobileOpen] = useState(false);
  const [min, setMin] = useState(sp.get("min") ?? "");
  const [max, setMax] = useState(sp.get("max") ?? "");
  const sizes = list("beden"), colors = list("renk"), brands = list("marka");
  const activeCount = sizes.length + colors.length + brands.length + (sp.get("min") || sp.get("max") ? 1 : 0) + (sp.get("stokta") ? 1 : 0);

  const body = (
    <div className={cx("space-y-8 text-[14px]", pending && "opacity-60 transition-opacity")}>
      {facets.sizes.length > 0 && (
        <fieldset>
          <legend className="eyebrow mb-3">Beden</legend>
          <div className="flex flex-wrap gap-1.5">
            {facets.sizes.map((s) => (
              <button key={s} onClick={() => toggleList("beden", s)} aria-pressed={sizes.includes(s)}
                className={cx("min-w-10 h-9 px-2 border text-[13px] transition-colors",
                  sizes.includes(s) ? "border-ink bg-ink text-paper" : "border-line-strong hover:border-ink")}>
                {s}
              </button>
            ))}
          </div>
        </fieldset>
      )}

      {facets.colors.length > 0 && (
        <fieldset>
          <legend className="eyebrow mb-3">Renk</legend>
          <ul className="space-y-2">
            {facets.colors.map((c) => (
              <li key={c}>
                <label className="flex items-center gap-2.5 cursor-pointer">
                  <input type="checkbox" checked={colors.includes(c)} onChange={() => toggleList("renk", c)} className="accent-[#1c1c1c] size-3.5" />
                  {c}
                </label>
              </li>
            ))}
          </ul>
        </fieldset>
      )}

      {facets.brands.length > 1 && (
        <fieldset>
          <legend className="eyebrow mb-3">Marka</legend>
          <ul className="space-y-2">
            {facets.brands.map((b) => (
              <li key={b.id}>
                <label className="flex items-center gap-2.5 cursor-pointer">
                  <input type="checkbox" checked={brands.includes(b.slug)} onChange={() => toggleList("marka", b.slug)} className="accent-[#1c1c1c] size-3.5" />
                  {b.name}
                </label>
              </li>
            ))}
          </ul>
        </fieldset>
      )}

      <fieldset>
        <legend className="eyebrow mb-3">Fiyat (₺)</legend>
        <form className="flex items-center gap-2" onSubmit={(e) => { e.preventDefault(); setMany({ min: min || null, max: max || null }); }}>
          <input inputMode="numeric" value={min} onChange={(e) => setMin(e.target.value.replace(/\D/g, ""))} placeholder={String(Math.floor(facets.minPrice))}
            className="field !h-9 !text-[13px]" aria-label="En düşük fiyat" />
          <span className="text-ink-faint">–</span>
          <input inputMode="numeric" value={max} onChange={(e) => setMax(e.target.value.replace(/\D/g, ""))} placeholder={String(Math.ceil(facets.maxPrice))}
            className="field !h-9 !text-[13px]" aria-label="En yüksek fiyat" />
          <button className="btn-outline btn-sm" aria-label="Fiyat filtresini uygula">Tamam</button>
        </form>
      </fieldset>

      <label className="flex items-center gap-2.5 cursor-pointer">
        <input type="checkbox" checked={sp.get("stokta") === "1"} onChange={(e) => set("stokta", e.target.checked ? "1" : null)} className="accent-[#1c1c1c] size-3.5" />
        Yalnızca stoktakiler
      </label>
    </div>
  );

  return (
    <>
      <div className="md:hidden flex items-center justify-between -mt-2">
        <button onClick={() => setMobileOpen(true)} className="btn-outline btn-sm">Filtrele{activeCount > 0 && ` (${activeCount})`}</button>
      </div>
      <aside className="hidden md:block">{body}</aside>
      {mobileOpen && (
        <div className="fixed inset-0 z-50 md:hidden bg-paper flex flex-col" role="dialog" aria-modal aria-label="Filtreler">
          <div className="flex items-center justify-between px-5 h-14 border-b border-line">
            <span className="font-serif text-xl">Filtrele</span>
            <button onClick={() => setMobileOpen(false)} aria-label="Kapat"><CloseIcon /></button>
          </div>
          <div className="flex-1 overflow-y-auto p-5">{body}</div>
          <div className="p-4 border-t border-line"><button className="btn-primary w-full" onClick={() => setMobileOpen(false)}>Sonuçları göster</button></div>
        </div>
      )}
    </>
  );
}

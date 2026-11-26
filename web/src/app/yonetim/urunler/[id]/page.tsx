"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { api, ApiError, errorMessage, unwrap, upload, type Schemas } from "@/lib/api";
import { useAuth } from "@/lib/auth";

type VariantRow = { id?: string; size: string; color: string; barcode: string; stock?: number; initialStock: number };

type Product = Schemas["AdminProductDto"];

export default function ProductEditPage() {
  const { id } = useParams<{ id: string }>();
  const isNew = id === "yeni";
  const product = useLoad(async () => (isNew ? null : unwrap(api.GET("/api/admin/products/{id}", { params: { path: { id } } }))), [id]);
  const [version, setVersion] = useState(0);

  if (!isNew && !product.data) return <><PageHead title="Ürün" /><ErrorNote error={product.error} /></>;
  // Kayıttan sonra sunucudaki güncel hal ile form baştan kurulur (key).
  return (
    <ProductEditor key={`${id}-${version}`} id={id} isNew={isNew} p={product.data}
      onSaved={(saved) => { product.setData(saved); setVersion((v) => v + 1); }} />
  );
}

function ProductEditor({ id, isNew, p, onSaved }: { id: string; isNew: boolean; p: Product | null; onSaved: (p: Product) => void }) {
  const router = useRouter();
  const { isAdmin } = useAuth();
  const cats = useLoad(() => unwrap(api.GET("/api/catalog/categories")), []);
  const brands = useLoad(() => unwrap(api.GET("/api/catalog/brands")), []);

  const [name, setName] = useState(p?.name ?? "");
  const [description, setDescription] = useState(p?.description ?? "");
  const [categoryId, setCategoryId] = useState(p?.categoryId ?? "");
  const [brandId, setBrandId] = useState(p?.brandId ?? "");
  const [price, setPrice] = useState(p ? String(p.price) : "");
  const [compareAt, setCompareAt] = useState(p?.compareAtPrice ? String(p.compareAtPrice) : "");
  const [cost, setCost] = useState(p?.cost != null ? String(p.cost) : "");
  const [active, setActive] = useState(p?.isActive ?? true);
  const [variants, setVariants] = useState<VariantRow[]>(
    p ? p.variants.map((v) => ({ id: v.id, size: v.size, color: v.color, barcode: v.barcode, stock: v.stock, initialStock: 0 }))
      : [{ size: "M", color: "", barcode: "", initialStock: 0 }]);
  const [images, setImages] = useState<Schemas["AdminImageDto"][]>(p?.images ?? []);
  const [err, setErr] = useState<ApiError | string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [bulkSizes, setBulkSizes] = useState("S,M,L,XL");
  const [bulkColor, setBulkColor] = useState("");

  const num = (s: string) => parseFloat(s.replace(",", ".")) || 0;

  const save = async () => {
    setBusy(true); setErr(null); setOk(null);
    try {
      const body = {
        name, description, categoryId, brandId: brandId || null, price: num(price), compareAtPrice: compareAt ? num(compareAt) : null,
        cost: num(cost), isActive: active,
        variants: variants.map((v) => ({ id: v.id ?? null, size: v.size, color: v.color, barcode: v.barcode || null, initialStock: v.initialStock })),
      };
      const saved = isNew
        ? await unwrap(api.POST("/api/admin/products", { body }))
        : await unwrap(api.PUT("/api/admin/products/{id}", { params: { path: { id } }, body }));
      setOk("Kaydedildi.");
      if (isNew) router.replace(`/yonetim/urunler/${saved.id}`);
      else onSaved(saved);
    } catch (e) {
      setErr(e instanceof ApiError ? e : errorMessage(e));
    } finally {
      setBusy(false);
    }
  };

  const onUpload = async (files: FileList | null) => {
    if (!files) return;
    setErr(null);
    for (const f of Array.from(files)) {
      const form = new FormData();
      form.append("file", f);
      try { const img = await upload<Schemas["AdminImageDto"]>(`/api/admin/products/${id}/images`, form); setImages((x) => [...x, img]); }
      catch (e) { setErr(errorMessage(e)); }
    }
  };

  const errors = err instanceof ApiError ? Object.values(err.errors ?? {}).flat() : [];
  const readonly = !isAdmin;

  return (
    <>
      <PageHead title={isNew ? "Yeni ürün" : name || "Ürün"}>
        {!isNew && <Link href={`/yonetim/etiketler?ids=${variants.filter((v) => v.id).map((v) => v.id).join(",")}`} className="btn-outline btn-sm">Etiket yazdır</Link>}
        {p && <Link href={`/urun/${p.slug}`} className="btn-outline btn-sm" target="_blank">Sitede gör</Link>}
        {!readonly && <button className="btn-primary btn-sm" onClick={save} disabled={busy}>{busy ? "Kaydediliyor…" : "Kaydet"}</button>}
      </PageHead>
      <div className="px-5 md:px-8 py-6 space-y-8 max-w-5xl">
        {err && <div className="notice-error">{typeof err === "string" ? err : err.message}{errors.length > 0 && <ul className="mt-1 list-disc pl-5">{errors.map((e) => <li key={e}>{e}</li>)}</ul>}</div>}
        {ok && <p className="notice-ok">{ok}</p>}
        {readonly && <p className="notice-warn">Kasiyer olarak ürünleri görüntüleyebilirsiniz; değişiklik için yönetici yetkisi gerekir.</p>}

        <fieldset disabled={readonly} className="grid md:grid-cols-2 gap-4">
          <div className="md:col-span-2"><label className="label">Ürün adı</label><input className="field" value={name} onChange={(e) => setName(e.target.value)} /></div>
          <div className="md:col-span-2"><label className="label">Açıklama</label><textarea className="field" rows={4} value={description} onChange={(e) => setDescription(e.target.value)} /></div>
          <div>
            <label className="label">Kategori</label>
            <select className="field" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
              <option value="">Seçin</option>
              {cats.data?.filter((c) => !c.parentId).map((top) => (
                <optgroup key={top.id} label={top.name}>
                  <option value={top.id}>{top.name} (genel)</option>
                  {cats.data?.filter((c) => c.parentId === top.id).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </optgroup>
              ))}
            </select>
          </div>
          <div>
            <label className="label">Marka</label>
            <select className="field" value={brandId} onChange={(e) => setBrandId(e.target.value)}>
              <option value="">—</option>
              {brands.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
            </select>
          </div>
          <div><label className="label">Satış fiyatı (₺, KDV dahil)</label><input className="field" inputMode="decimal" value={price} onChange={(e) => setPrice(e.target.value)} /></div>
          <div><label className="label">Eski fiyat (indirim gösterimi, isteğe bağlı)</label><input className="field" inputMode="decimal" value={compareAt} onChange={(e) => setCompareAt(e.target.value)} /></div>
          {isAdmin && <div><label className="label">Birim maliyet (₺)</label><input className="field" inputMode="decimal" value={cost} onChange={(e) => setCost(e.target.value)} />
            {num(price) > 0 && num(cost) > 0 && <p className="text-[12px] text-ink-soft mt-1">Brüt kâr marjı: %{Math.round((1 - num(cost) / num(price)) * 100)}</p>}</div>}
          <label className="flex items-center gap-2 text-[14px] self-end h-11"><input type="checkbox" checked={active} onChange={(e) => setActive(e.target.checked)} /> Satışta (sitede görünür)</label>
        </fieldset>

        <section>
          <div className="flex flex-wrap items-end justify-between gap-3 mb-3">
            <h2 className="text-xl">Beden / renk ve barkod</h2>
            {!readonly && (
              <div className="flex flex-wrap items-end gap-2 text-[12.5px]">
                <div><label className="label">Renk</label><input className="field !h-9 !w-32" value={bulkColor} onChange={(e) => setBulkColor(e.target.value)} placeholder="Ekru" /></div>
                <div><label className="label">Bedenler</label><input className="field !h-9 !w-40" value={bulkSizes} onChange={(e) => setBulkSizes(e.target.value)} /></div>
                <button className="btn-outline btn-sm" onClick={() => {
                  if (!bulkColor.trim()) return;
                  const add = bulkSizes.split(",").map((s) => s.trim()).filter(Boolean)
                    .filter((s) => !variants.some((v) => v.size === s && v.color === bulkColor.trim()))
                    .map((s) => ({ size: s, color: bulkColor.trim(), barcode: "", initialStock: 0 }));
                  setVariants([...variants.filter((v) => v.color || v.id), ...add]);
                }}>Toplu ekle</button>
              </div>
            )}
          </div>
          <table className="tbl">
            <thead><tr><th>Renk</th><th>Beden</th><th>Barkod (boşsa EAN-13 üretilir)</th><th className="num">Stok</th>{!readonly && <th></th>}</tr></thead>
            <tbody>
              {variants.map((v, i) => {
                const upd = (patch: Partial<VariantRow>) => setVariants(variants.map((x, j) => (j === i ? { ...x, ...patch } : x)));
                return (
                  <tr key={v.id ?? `n${i}`}>
                    <td><input disabled={readonly} className="field !h-9" value={v.color} onChange={(e) => upd({ color: e.target.value })} /></td>
                    <td><input disabled={readonly} className="field !h-9 !w-20" value={v.size} onChange={(e) => upd({ size: e.target.value })} /></td>
                    <td className="flex gap-2">
                      <input disabled={readonly} className="field !h-9 tabular-nums" value={v.barcode} onChange={(e) => upd({ barcode: e.target.value.replace(/\D/g, "") })} placeholder="Otomatik" />
                      {!readonly && !v.barcode && <button className="btn-outline btn-sm" onClick={async () => upd({ barcode: (await unwrap(api.POST("/api/admin/products/barcode"))).barcode })}>Üret</button>}
                    </td>
                    <td className="num">
                      {v.id ? <span className="tabular-nums">{v.stock}</span> : (
                        <input disabled={readonly} type="number" min={0} className="field !h-9 !w-20 text-right" value={v.initialStock} onChange={(e) => upd({ initialStock: Math.max(0, +e.target.value) })} aria-label="Açılış stoğu" />
                      )}
                    </td>
                    {!readonly && <td><button className="text-ink-faint hover:text-danger text-[13px]" onClick={() => setVariants(variants.filter((_, j) => j !== i))}>Sil</button></td>}
                  </tr>
                );
              })}
            </tbody>
          </table>
          {!readonly && <button className="link text-[13px] mt-3" onClick={() => setVariants([...variants, { size: "", color: variants.at(-1)?.color ?? "", barcode: "", initialStock: 0 }])}>Satır ekle</button>}
          <p className="text-[12px] text-ink-faint mt-2">Mevcut varyantların stoğu buradan değil, Stok ekranından (mal kabul, sayım, düzeltme) değişir; her hareket kayıt altına alınır.</p>
        </section>

        {!isNew && (
          <section>
            <h2 className="text-xl mb-3">Görseller</h2>
            <div className="flex flex-wrap gap-3">
              {images.map((im, i) => (
                <div key={im.id} className="w-28">
                  <div className="aspect-[3/4] bg-paper-deep"><img src={`${im.base}-400.webp`} alt={im.alt} className="size-full object-cover" /></div>
                  {!readonly && (
                    <div className="flex justify-between text-[11.5px] mt-1">
                      <button disabled={i === 0} className="disabled:opacity-30" onClick={async () => {
                        const next = [...images]; [next[i - 1], next[i]] = [next[i], next[i - 1]]; setImages(next);
                        await api.PUT("/api/admin/products/{id}/images/order", { params: { path: { id } }, body: { ids: next.map((x) => x.id) } });
                      }}>← Öne</button>
                      <button className="text-ink-soft hover:text-danger" onClick={async () => {
                        await api.DELETE("/api/admin/products/{id}/images/{imageId}", { params: { path: { id, imageId: im.id } } });
                        setImages(images.filter((x) => x.id !== im.id));
                      }}>Sil</button>
                    </div>
                  )}
                </div>
              ))}
              {!readonly && (
                <label className="w-28 aspect-[3/4] border border-dashed border-line-strong grid place-items-center text-[12px] text-ink-soft cursor-pointer hover:border-ink text-center p-2">
                  Görsel yükle<br />(otomatik 3:4 küçültülür)
                  <input type="file" accept="image/jpeg,image/png,image/webp" multiple className="hidden" onChange={(e) => onUpload(e.target.files)} />
                </label>
              )}
            </div>
          </section>
        )}
        {isNew && <p className="text-[13px] text-ink-soft">Görselleri ürünü kaydettikten sonra ekleyebilirsiniz.</p>}

        {!isNew && isAdmin && (
          <button className="text-[13px] text-danger" onClick={async () => {
            if (!confirm("Ürün silinsin mi? Satışı yapılmış ürünler silinmez, pasife alınır.")) return;
            await unwrap(api.DELETE("/api/admin/products/{id}", { params: { path: { id } } }));
            router.push("/yonetim/urunler");
          }}>Ürünü sil</button>
        )}
      </div>
    </>
  );
}

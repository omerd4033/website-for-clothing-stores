"use client";

import Link from "next/link";
import { useEffect, useMemo, useState } from "react";
import { api, errorMessage, type Schemas } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useCart } from "@/lib/cart";
import { cx, imgSrc, imgSrcSet, tl } from "@/lib/format";
import { useLiveStock } from "@/lib/use-live-stock";
import { HeartIcon } from "./icons";

type P = Schemas["ProductDetailDto"];

export function ProductView({ product }: { product: P }) {
  const { live, status } = useLiveStock([product.id]);
  const current = live[product.id];
  const variants = current?.variants ?? product.variants;
  const price = current?.price ?? product.price;
  const compareAt = current ? current.compareAtPrice : product.compareAtPrice;

  const colors = useMemo(() => [...new Set(product.variants.map((v) => v.color))], [product.variants]);
  const [color, setColor] = useState(() => colors.find((c) => variants.some((v) => v.color === c && v.stock > 0)) ?? colors[0]);
  const [size, setSize] = useState<string | null>(null);
  const [imgIndex, setImgIndex] = useState(0);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const { add } = useCart();

  const sizes = variants.filter((v) => v.color === color);
  const selected = sizes.find((v) => v.size === size) ?? null;
  // Tek bedenli ürünlerde (çanta, atkı) beden seçtirmeye gerek yok.
  const oneSize = sizes.length === 1;
  const effective = oneSize ? sizes[0] : selected;

  // Seçili beden canlı olarak tükenirse kullanıcıyı uyar (render sırasında türetilir).
  const soldOutNow = selected != null && selected.stock === 0 ? "Seçtiğiniz beden az önce tükendi." : null;

  const onAdd = async () => {
    if (!effective) { setError("Lütfen beden seçin."); return; }
    setAdding(true);
    setError(null);
    try { await add(effective.id, 1); } catch (e) { setError(errorMessage(e)); } finally { setAdding(false); }
  };

  const images = product.images;
  const discount = compareAt && compareAt > price ? Math.round((1 - price / compareAt) * 100) : 0;

  return (
    <div className="grid md:grid-cols-[3fr_2fr] gap-8 md:gap-14">
      {/* Galeri: mobilde yatay kaydırma, masaüstünde büyük görsel + küçük resimler */}
      <div>
        <div className="md:hidden -mx-4 flex overflow-x-auto snap-x snap-mandatory gap-1">
          {images.map((im, i) => (
            <img key={im.base} src={imgSrc(im.base, 800)} srcSet={imgSrcSet(im.base)} sizes="100vw" alt={im.alt}
              loading={i === 0 ? "eager" : "lazy"} className="snap-center shrink-0 w-[88%] aspect-[3/4] object-cover bg-paper-deep" />
          ))}
        </div>
        <div className="hidden md:grid grid-cols-[72px_1fr] gap-4">
          <div className="flex flex-col gap-3">
            {images.map((im, i) => (
              <button key={im.base} onClick={() => setImgIndex(i)} aria-label={`Görsel ${i + 1}`}
                className={cx("aspect-[3/4] bg-paper-deep border transition-colors", i === imgIndex ? "border-ink" : "border-transparent hover:border-line-strong")}>
                <img src={imgSrc(im.base, 400)} alt="" className="size-full object-cover" loading="lazy" />
              </button>
            ))}
          </div>
          <div className="aspect-[3/4] bg-paper-deep overflow-hidden">
            {images[imgIndex] && (
              <img src={imgSrc(images[imgIndex].base, 1200)} srcSet={imgSrcSet(images[imgIndex].base)} sizes="55vw"
                alt={images[imgIndex].alt} fetchPriority="high" className="size-full object-cover" />
            )}
          </div>
        </div>
      </div>

      <div className="md:sticky md:top-28 self-start">
        {product.brand && <p className="eyebrow mb-2">{product.brand}</p>}
        <h1 className="text-[32px] md:text-[38px] leading-tight">{product.name}</h1>
        <p className="mt-3 text-[18px] tabular-nums">
          <span className={discount ? "text-olive-dark" : ""}>{tl(price)}</span>
          {discount > 0 && <><span className="ml-3 text-ink-faint line-through text-[15px]">{tl(compareAt!)}</span><span className="ml-2 text-[13px] text-olive-dark">%{discount} indirim</span></>}
        </p>

        <div className="mt-8">
          <p className="text-[13px] mb-2.5">Renk: <span className="text-ink-soft">{color}</span></p>
          <div className="flex flex-wrap gap-2">
            {colors.map((c) => {
              const anyStock = variants.some((v) => v.color === c && v.stock > 0);
              return (
                <button key={c} onClick={() => { setColor(c); setSize(null); setError(null); }} aria-pressed={c === color}
                  className={cx("h-9 px-3.5 border text-[13px] transition-colors", c === color ? "border-ink" : "border-line-strong hover:border-ink", !anyStock && "text-ink-faint")}>
                  {c}
                </button>
              );
            })}
          </div>
        </div>

        {!oneSize && (
          <div className="mt-6">
            <div className="flex justify-between mb-2.5 text-[13px]"><span>Beden</span><Link href="/bilgi/beden-tablosu" className="link text-ink-soft">Beden tablosu</Link></div>
            <div className="grid grid-cols-5 gap-2">
              {sizes.map((v) => {
                const out = v.stock <= 0;
                return (
                  <button key={v.id} disabled={out} onClick={() => { setSize(v.size); setError(null); }} aria-pressed={v.size === size}
                    title={out ? "Tükendi" : undefined}
                    className={cx("h-11 border text-[14px] tabular-nums transition-colors",
                      v.size === size ? "border-ink bg-ink text-paper" : "border-line-strong hover:border-ink",
                      out && "text-ink-faint/70 border-line line-through decoration-ink-faint/60 cursor-not-allowed hover:border-line")}>
                    {v.size}
                  </button>
                );
              })}
            </div>
          </div>
        )}

        <div className="mt-4 min-h-6 text-[13px]" aria-live="polite">
          {effective && effective.stock > 0 && effective.stock <= 2 && (
            <p className="text-warn">Bu bedende son {effective.stock} adet.</p>
          )}
          {oneSize && effective && effective.stock === 0 && <p className="text-danger">Bu renk tükendi.</p>}
          {(soldOutNow ?? error) && <p className="text-danger">{soldOutNow ?? error}</p>}
          {status === "kopuk" && <p className="text-ink-faint">Canlı stok bağlantısı koptu, yeniden deneniyor…</p>}
        </div>

        <div className="mt-3 flex gap-3">
          <button onClick={onAdd} disabled={adding || (oneSize && sizes[0].stock === 0)} className="btn-primary flex-1 !h-12">
            {adding ? "Ekleniyor…" : "Sepete ekle"}
          </button>
          <FavoriteButton productId={product.id} />
        </div>

        <div className="mt-10 border-t border-line">
          <details className="group border-b border-line py-4" open>
            <summary className="cursor-pointer list-none flex justify-between text-[14px]">Ürün açıklaması<span className="group-open:rotate-45 transition-transform">+</span></summary>
            <p className="mt-3 text-[14px] text-ink-soft leading-relaxed whitespace-pre-line">{product.description}</p>
          </details>
          <details className="group border-b border-line py-4">
            <summary className="cursor-pointer list-none flex justify-between text-[14px]">Kargo ve değişim<span className="group-open:rotate-45 transition-transform">+</span></summary>
            <p className="mt-3 text-[14px] text-ink-soft leading-relaxed">Siparişler 1–2 iş günü içinde kargoya verilir. 14 gün içinde mağazada veya kargoyla değişim yapabilirsiniz.</p>
          </details>
        </div>
      </div>
    </div>
  );
}

function FavoriteButton({ productId }: { productId: string }) {
  const { user } = useAuth();
  const [fav, setFav] = useState(false);

  useEffect(() => {
    if (!user) return;
    api.GET("/api/me/favorites").then(({ data }) => setFav(!!data?.includes(productId)));
  }, [user, productId]);

  if (!user) {
    return <Link href={`/hesap/giris?donus=/urun`} className="btn-outline !h-12 !px-4" aria-label="Favorilere eklemek için giriş yapın"><HeartIcon /></Link>;
  }
  const toggle = async () => {
    const next = !fav;
    setFav(next);
    const r = next
      ? await api.PUT("/api/me/favorites/{productId}", { params: { path: { productId } } })
      : await api.DELETE("/api/me/favorites/{productId}", { params: { path: { productId } } });
    if (!r.response.ok) setFav(!next);
  };
  return (
    <button onClick={toggle} className="btn-outline !h-12 !px-4" aria-pressed={fav} aria-label={fav ? "Favorilerden çıkar" : "Favorilere ekle"}>
      <HeartIcon filled={fav} className={fav ? "text-olive" : ""} />
    </button>
  );
}

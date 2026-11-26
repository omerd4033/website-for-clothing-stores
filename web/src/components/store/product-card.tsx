import Link from "next/link";
import type { Schemas } from "@/lib/api";
import { imgSrc, imgSrcSet, tl } from "@/lib/format";

type Card = Schemas["ProductCardDto"];

/**
 * Fotoğraf önde: 3:4 oran, gölgesiz, üzerine gelince ikinci görsele yumuşak geçiş.
 * `priority` ilk ekrandaki kartlar için tembel yüklemeyi kapatır (LCP).
 */
export function ProductCard({ p, priority = false, sizes = "(min-width: 1024px) 25vw, 50vw" }: { p: Card; priority?: boolean; sizes?: string }) {
  const discount = p.compareAtPrice && p.compareAtPrice > p.price ? Math.round((1 - p.price / p.compareAtPrice) * 100) : 0;
  return (
    <Link href={`/urun/${p.slug}`} className="group block" prefetch={false}>
      <div className="relative aspect-[3/4] overflow-hidden bg-paper-deep">
        {p.image && (
          <img
            src={imgSrc(p.image.base, 800)}
            srcSet={imgSrcSet(p.image.base)}
            sizes={sizes}
            alt={p.image.alt}
            loading={priority ? "eager" : "lazy"}
            fetchPriority={priority ? "high" : "auto"}
            decoding="async"
            className="absolute inset-0 size-full object-cover transition-opacity duration-500 ease-[var(--ease-calm)]"
          />
        )}
        {p.hoverImage && (
          <img
            src={imgSrc(p.hoverImage.base, 800)}
            srcSet={imgSrcSet(p.hoverImage.base)}
            sizes={sizes}
            alt=""
            loading="lazy"
            decoding="async"
            className="absolute inset-0 size-full object-cover opacity-0 group-hover:opacity-100 transition-opacity duration-500 ease-[var(--ease-calm)]"
          />
        )}
        {!p.inStock && (
          <span className="absolute left-3 top-3 bg-paper/90 px-2 py-1 text-[11px] tracking-[0.08em] uppercase">Tükendi</span>
        )}
      </div>
      <div className="pt-3 pb-1 flex items-start justify-between gap-3 text-[14px]">
        <div className="min-w-0">
          {p.brand && <p className="text-[11px] tracking-[0.12em] uppercase text-ink-faint mb-0.5">{p.brand}</p>}
          <h3 className="font-sans text-[14px] leading-snug truncate group-hover:underline underline-offset-4 decoration-line-strong">{p.name}</h3>
          {p.colors.length > 1 && <p className="text-[12px] text-ink-faint mt-0.5">{p.colors.length} renk</p>}
        </div>
        <div className="text-right whitespace-nowrap tabular-nums">
          <span className={discount ? "text-olive-dark" : ""}>{tl(p.price)}</span>
          {discount > 0 && <span className="block text-[12px] text-ink-faint line-through">{tl(p.compareAtPrice!)}</span>}
        </div>
      </div>
    </Link>
  );
}

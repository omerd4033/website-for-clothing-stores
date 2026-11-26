import Link from "next/link";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { getProducts } from "@/lib/server-api";
import { ProductCard } from "./product-card";
import { Filters, SortSelect } from "./filters";

export type SP = Record<string, string | string[] | undefined>;
const one = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v);

/** Sitenin Türkçe URL parametrelerini API sorgusuna çevirir. */
export function toApiQuery(sp: SP, category?: string) {
  const q = new URLSearchParams();
  if (category) q.set("category", category);
  const map: Record<string, string> = { q: "q", beden: "sizes", renk: "colors", marka: "brands", min: "minPrice", max: "maxPrice", sayfa: "page" };
  for (const [k, apiKey] of Object.entries(map)) {
    const v = one(sp[k]);
    if (v) q.set(apiKey, v);
  }
  const sort = one(sp.sirala);
  if (sort) q.set("sort", sort);
  if (one(sp.stokta) === "1") q.set("inStock", "true");
  q.set("pageSize", "24");
  q.sort(); // aynı filtre, aynı cache anahtarı
  return q.toString();
}

export async function Listing({ searchParams, category, title }: { searchParams: Promise<SP>; category?: string; title?: string }) {
  await connection();
  const sp = await searchParams;
  const data = await getProducts(toApiQuery(sp, category)).catch(() => null);
  if (!data) {
    if (category) notFound();
    return <p className="mx-auto max-w-[1400px] px-4 md:px-8 py-20 text-ink-soft">Ürünler şu an yüklenemedi. Lütfen biraz sonra tekrar deneyin.</p>;
  }
  const { products, facets } = data;
  const q = one(sp.q);
  const heading = q ? `"${q}" için sonuçlar` : (data.category?.name ?? title ?? "Tüm ürünler");
  const page = products.page;
  const totalPages = Math.ceil(products.total / Math.max(1, products.pageSize));

  const pageHref = (n: number) => {
    const u = new URLSearchParams(Object.entries(sp).flatMap(([k, v]) => (v ? [[k, one(v)!]] : [])));
    if (n > 1) u.set("sayfa", String(n)); else u.delete("sayfa");
    const s = u.toString();
    return s ? `?${s}` : "?";
  };

  return (
    <div className="mx-auto max-w-[1400px] px-4 md:px-8 pt-8 md:pt-12">
      <div className="flex flex-wrap items-end justify-between gap-4 pb-6 border-b border-line">
        <div>
          <h1 className="text-[34px] md:text-[44px] leading-none">{heading}</h1>
          <p className="text-[13px] text-ink-soft mt-3">{products.total} ürün</p>
        </div>
        <SortSelect />
      </div>

      <div className="grid md:grid-cols-[220px_1fr] gap-8 md:gap-12 pt-8">
        <Filters facets={facets} />
        <div>
          {products.items.length === 0 ? (
            <div className="py-20 text-center">
              <p className="text-ink-soft mb-6">Seçtiğiniz filtrelere uyan ürün bulunamadı.</p>
              <Link href="?" className="btn-outline">Filtreleri temizle</Link>
            </div>
          ) : (
            <div className="grid grid-cols-2 xl:grid-cols-3 gap-x-4 md:gap-x-6 gap-y-10">
              {products.items.map((p, i) => <ProductCard key={p.id} p={p} priority={i < 3} sizes="(min-width: 1280px) 30vw, 50vw" />)}
            </div>
          )}

          {totalPages > 1 && (
            <nav className="flex items-center justify-center gap-1 mt-16 text-[14px]" aria-label="Sayfalar">
              {page > 1 && <Link href={pageHref(page - 1)} className="px-3 py-2 hover:underline underline-offset-4">Önceki</Link>}
              {Array.from({ length: totalPages }, (_, i) => i + 1)
                .filter((n) => n === 1 || n === totalPages || Math.abs(n - page) <= 2)
                .map((n, i, arr) => (
                  <span key={n} className="flex items-center">
                    {i > 0 && arr[i - 1] !== n - 1 && <span className="px-2 text-ink-faint">…</span>}
                    <Link href={pageHref(n)} aria-current={n === page ? "page" : undefined}
                      className={`min-w-9 h-9 grid place-items-center tabular-nums ${n === page ? "border-b border-ink" : "text-ink-soft hover:text-ink"}`}>
                      {n}
                    </Link>
                  </span>
                ))}
              {page < totalPages && <Link href={pageHref(page + 1)} className="px-3 py-2 hover:underline underline-offset-4">Sonraki</Link>}
            </nav>
          )}
        </div>
      </div>
    </div>
  );
}

export function ListingSkeleton() {
  return (
    <div className="mx-auto max-w-[1400px] px-4 md:px-8 pt-12">
      <div className="h-11 w-64 bg-paper-deep mb-10" />
      <div className="grid md:grid-cols-[220px_1fr] gap-12">
        <div className="hidden md:block space-y-3">{Array.from({ length: 6 }).map((_, i) => <div key={i} className="h-5 bg-paper-deep" />)}</div>
        <div className="grid grid-cols-2 xl:grid-cols-3 gap-6">{Array.from({ length: 6 }).map((_, i) => <div key={i} className="aspect-[3/4] bg-paper-deep" />)}</div>
      </div>
    </div>
  );
}

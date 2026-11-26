import Link from "next/link";
import { Suspense } from "react";
import { connection } from "next/server";
import { ProductCard } from "@/components/store/product-card";
import { getCategories, getProducts } from "@/lib/server-api";
import { imgSrc, imgSrcSet } from "@/lib/format";

/*
  Ana sayfa: tek büyük editoryal görsel, kısa ve somut bir metin, sonra kategoriler
  (eşit olmayan ızgara) ve yeni gelenler. Jenerik karşılama metni yok.
*/

async function Hero() {
  await connection();
  const page = await getProducts("category=kadin&sort=yeni&pageSize=1&inStock=true").catch(() => null);
  const p = page?.products.items[0];
  return (
    <section className="mx-auto max-w-[1400px] px-4 md:px-8 pt-6 md:pt-10">
      <div className="grid md:grid-cols-[7fr_5fr] gap-6 md:gap-12 items-end">
        <Link href={p ? `/urun/${p.slug}` : "/urunler"} className="block aspect-[4/5] md:aspect-[5/6] bg-paper-deep overflow-hidden">
          {p?.image && (
            <img src={imgSrc(p.image.base, 1200)} srcSet={imgSrcSet(p.image.base)} sizes="(min-width: 768px) 58vw, 100vw"
              alt={p.image.alt} fetchPriority="high" className="size-full object-cover" />
          )}
        </Link>
        <div className="pb-2 md:pb-10 max-w-md">
          <p className="eyebrow mb-5">Sonbahar – Kış</p>
          <h1 className="text-[40px] md:text-[56px] leading-[1.02] mb-6">Yün, keten ve<br />uzun ömürlü kesimler</h1>
          <p className="text-ink-soft text-[15px] leading-relaxed mb-8">
            Bu sezon kaşmir karışımlı trikolar, astarlı yün kabanlar ve gün boyu rahat eden keten pantolonlar raflarda.
            Kadıköy mağazamızda deneyebilir ya da kapıda ödemeyle sipariş verebilirsiniz.
          </p>
          <div className="flex gap-3">
            <Link href="/kategori/kadin" className="btn-primary">Kadın</Link>
            <Link href="/kategori/erkek" className="btn-outline">Erkek</Link>
          </div>
        </div>
      </div>
    </section>
  );
}

async function CategoryTiles() {
  await connection();
  const [cats, ...covers] = await Promise.all([
    getCategories().catch(() => []),
    getProducts("category=kadin-triko&pageSize=1").catch(() => null),
    getProducts("category=erkek-ceket-mont&pageSize=1").catch(() => null),
    getProducts("category=aksesuar&pageSize=1").catch(() => null),
  ]);
  const tiles = [
    { slug: "kadin-triko", title: "Triko", note: "Kaşmir karışımı ve fitilli örgüler" },
    { slug: "erkek-ceket-mont", title: "Dış giyim", note: "Yün ceketler, kapitone yelekler" },
    { slug: "aksesuar", title: "Aksesuar", note: "Deri çantalar, yün atkılar" },
  ].filter((t) => cats.some((c) => c.slug === t.slug));

  return (
    <section className="mx-auto max-w-[1400px] px-4 md:px-8 mt-24">
      <div className="grid md:grid-cols-[5fr_4fr_3fr] gap-4 md:gap-6">
        {tiles.map((t, i) => {
          const img = covers[i]?.products.items[0]?.image;
          return (
            <Link key={t.slug} href={`/kategori/${t.slug}`} className={`group block ${i === 1 ? "md:mt-16" : i === 2 ? "md:mt-32" : ""}`}>
              <div className="aspect-[3/4] bg-paper-deep overflow-hidden">
                {img && (
                  <img src={imgSrc(img.base, 800)} srcSet={imgSrcSet(img.base)} sizes="(min-width: 768px) 40vw, 100vw" alt={img.alt}
                    loading="lazy" className="size-full object-cover transition-transform duration-700 ease-[var(--ease-calm)] group-hover:scale-[1.02]" />
                )}
              </div>
              <div className="pt-4 flex items-baseline justify-between">
                <h2 className="text-2xl">{t.title}</h2>
                <span className="text-[13px] text-ink-soft">{t.note}</span>
              </div>
            </Link>
          );
        })}
      </div>
    </section>
  );
}

async function NewArrivals() {
  await connection();
  const page = await getProducts("sort=yeni&pageSize=8").catch(() => null);
  if (!page) return <p className="text-ink-soft">Ürünler şu an yüklenemedi.</p>;
  return (
    <div className="grid grid-cols-2 lg:grid-cols-4 gap-x-4 md:gap-x-6 gap-y-10">
      {page.products.items.map((p) => <ProductCard key={p.id} p={p} />)}
    </div>
  );
}

function GridSkeleton({ n = 8 }: { n?: number }) {
  return (
    <div className="grid grid-cols-2 lg:grid-cols-4 gap-x-4 md:gap-x-6 gap-y-10">
      {Array.from({ length: n }).map((_, i) => <div key={i} className="aspect-[3/4] bg-paper-deep" />)}
    </div>
  );
}

export default function HomePage() {
  return (
    <>
      <Suspense fallback={<div className="mx-auto max-w-[1400px] px-4 md:px-8 pt-10"><div className="aspect-[4/5] md:aspect-[16/9] bg-paper-deep" /></div>}>
        <Hero />
      </Suspense>

      <Suspense fallback={null}>
        <CategoryTiles />
      </Suspense>

      <section className="mx-auto max-w-[1400px] px-4 md:px-8 mt-28">
        <div className="flex items-end justify-between mb-8 border-b border-line pb-4">
          <h2 className="text-3xl md:text-4xl">Yeni gelenler</h2>
          <Link href="/urunler?sirala=yeni" className="link text-[13px]">Tümünü gör</Link>
        </div>
        <Suspense fallback={<GridSkeleton />}>
          <NewArrivals />
        </Suspense>
      </section>

      <section className="mx-auto max-w-[1400px] px-4 md:px-8 mt-28 grid md:grid-cols-3 gap-10 text-[14px] border-t border-line pt-12">
        <div>
          <p className="font-serif text-xl mb-2">Mağazada dene</p>
          <p className="text-ink-soft leading-relaxed">Online gördüğünüz her ürünün güncel stoğu mağazayla aynıdır; gelmeden önce bedeninizin olup olmadığını buradan görebilirsiniz.</p>
        </div>
        <div>
          <p className="font-serif text-xl mb-2">Kapıda ödeme</p>
          <p className="text-ink-soft leading-relaxed">Siparişinizi teslim alırken nakit veya kartla ödeyin. İsterseniz havale/EFT ile de ödeyebilirsiniz.</p>
        </div>
        <div>
          <p className="font-serif text-xl mb-2">14 gün değişim</p>
          <p className="text-ink-soft leading-relaxed">Bedeni uymayan ürünü 14 gün içinde mağazamızda veya kargoyla değiştirebilirsiniz.</p>
        </div>
      </section>
    </>
  );
}

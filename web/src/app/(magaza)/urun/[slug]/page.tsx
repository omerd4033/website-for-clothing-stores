import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { connection } from "next/server";
import { Suspense } from "react";
import { ProductCard } from "@/components/store/product-card";
import { ProductView } from "@/components/store/product-view";
import { imgSrc } from "@/lib/format";
import { getProduct } from "@/lib/server-api";

export async function generateMetadata({ params }: PageProps<"/urun/[slug]">): Promise<Metadata> {
  const { slug } = await params;
  const p = await getProduct(slug).catch(() => null);
  if (!p) return { title: "Ürün bulunamadı" };
  const description = p.description.slice(0, 155);
  return {
    title: p.name,
    description,
    alternates: { canonical: `/urun/${p.slug}` },
    openGraph: { title: p.name, description, images: p.images[0] ? [{ url: imgSrc(p.images[0].base, 1200), width: 1200, height: 1600 }] : [] },
  };
}

async function Product({ slug }: { slug: string }) {
  await connection();
  const p = await getProduct(slug).catch(() => null);
  if (!p) notFound();

  const siteUrl = process.env.SITE_URL ?? "http://localhost:3000";
  const inStock = p.variants.some((v) => v.stock > 0);
  const jsonLd = {
    "@context": "https://schema.org",
    "@type": "Product",
    name: p.name,
    description: p.description,
    brand: p.brand ? { "@type": "Brand", name: p.brand } : undefined,
    image: p.images.map((i) => `${siteUrl}${imgSrc(i.base, 1200)}`),
    offers: {
      "@type": "Offer",
      priceCurrency: "TRY",
      price: p.price,
      availability: inStock ? "https://schema.org/InStock" : "https://schema.org/OutOfStock",
      url: `${siteUrl}/urun/${p.slug}`,
    },
  };

  return (
    <>
      <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(jsonLd).replace(/</g, "\\u003c") }} />
      <div className="mx-auto max-w-[1400px] px-4 md:px-8 pt-5">
        <nav aria-label="Konum" className="text-[12px] text-ink-soft mb-5 flex flex-wrap gap-1.5">
          <Link href="/" className="hover:text-ink">Ana sayfa</Link>
          {p.breadcrumb.map((c) => (
            <span key={c.id} className="flex gap-1.5"><span>/</span><Link href={`/kategori/${c.slug}`} className="hover:text-ink">{c.name}</Link></span>
          ))}
        </nav>
        <ProductView product={p} />
      </div>

      {p.similar.length > 0 && (
        <section className="mx-auto max-w-[1400px] px-4 md:px-8 mt-28">
          <h2 className="text-3xl mb-8 pb-4 border-b border-line">Bunlar da ilginizi çekebilir</h2>
          <div className="grid grid-cols-2 lg:grid-cols-4 gap-x-4 md:gap-x-6 gap-y-10">
            {p.similar.slice(0, 4).map((s) => <ProductCard key={s.id} p={s} />)}
          </div>
        </section>
      )}
    </>
  );
}

function ProductSkeleton() {
  return (
    <div className="mx-auto max-w-[1400px] px-4 md:px-8 pt-12 grid md:grid-cols-[3fr_2fr] gap-12">
      <div className="aspect-[3/4] bg-paper-deep" />
      <div className="space-y-4"><div className="h-10 bg-paper-deep w-3/4" /><div className="h-6 bg-paper-deep w-1/4" /></div>
    </div>
  );
}

export default function ProductPage({ params }: PageProps<"/urun/[slug]">) {
  return (
    <Suspense fallback={<ProductSkeleton />}>
      {params.then(({ slug }) => <Product slug={slug} />)}
    </Suspense>
  );
}

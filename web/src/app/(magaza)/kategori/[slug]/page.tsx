import type { Metadata } from "next";
import { Suspense } from "react";
import { Listing, ListingSkeleton } from "@/components/store/listing";
import { getCategories } from "@/lib/server-api";

export async function generateMetadata({ params }: PageProps<"/kategori/[slug]">): Promise<Metadata> {
  const { slug } = await params;
  const cats = await getCategories().catch(() => []);
  const c = cats.find((x) => x.slug === slug);
  const parent = c?.parentId ? cats.find((x) => x.id === c.parentId) : undefined;
  const name = c ? (parent ? `${parent.name} ${c.name}` : c.name) : "Kategori";
  return {
    title: name,
    description: `${name} koleksiyonu: güncel stok, beden ve renk seçenekleri. Kapıda ödeme ve 14 gün değişim.`,
    alternates: { canonical: `/kategori/${slug}` },
  };
}

export default function CategoryPage({ params, searchParams }: PageProps<"/kategori/[slug]">) {
  return (
    <Suspense fallback={<ListingSkeleton />}>
      {params.then(({ slug }) => <Listing searchParams={searchParams} category={slug} />)}
    </Suspense>
  );
}

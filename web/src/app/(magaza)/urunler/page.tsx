import type { Metadata } from "next";
import { Suspense } from "react";
import { Listing, ListingSkeleton } from "@/components/store/listing";

export const metadata: Metadata = {
  title: "Tüm ürünler",
  description: "Kadın, erkek ve aksesuar koleksiyonunun tamamı. Beden, renk ve fiyata göre filtreleyin.",
  alternates: { canonical: "/urunler" },
};

export default function ProductsPage({ searchParams }: PageProps<"/urunler">) {
  return (
    <Suspense fallback={<ListingSkeleton />}>
      <Listing searchParams={searchParams} />
    </Suspense>
  );
}

import type { Metadata } from "next";
import { Suspense } from "react";
import { FavoritesPage } from "@/components/store/account-pages";

export const metadata: Metadata = { title: "Favorilerim", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <FavoritesPage />
    </Suspense>
  );
}

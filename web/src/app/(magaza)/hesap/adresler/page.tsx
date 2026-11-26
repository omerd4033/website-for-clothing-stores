import type { Metadata } from "next";
import { Suspense } from "react";
import { AddressesPage } from "@/components/store/account-pages";

export const metadata: Metadata = { title: "Adreslerim", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <AddressesPage />
    </Suspense>
  );
}

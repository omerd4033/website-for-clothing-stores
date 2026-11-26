import type { Metadata } from "next";
import { Suspense } from "react";
import { OrdersPage } from "@/components/store/account-pages";

export const metadata: Metadata = { title: "Siparişlerim", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <OrdersPage />
    </Suspense>
  );
}

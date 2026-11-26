import type { Metadata } from "next";
import { Suspense } from "react";
import { OrderDetailPage } from "@/components/store/account-pages";

export const metadata: Metadata = { title: "Sipariş", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <OrderDetailPage />
    </Suspense>
  );
}

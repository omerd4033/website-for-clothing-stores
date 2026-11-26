import type { Metadata } from "next";
import { Checkout } from "@/components/store/checkout";

export const metadata: Metadata = { title: "Ödeme", robots: { index: false } };

export default function Page() {
  return <Checkout />;
}

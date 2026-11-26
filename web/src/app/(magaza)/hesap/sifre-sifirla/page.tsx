import type { Metadata } from "next";
import { Suspense } from "react";
import { ResetForm } from "@/components/store/auth-forms";

export const metadata: Metadata = { title: "Yeni şifre", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <ResetForm />
    </Suspense>
  );
}

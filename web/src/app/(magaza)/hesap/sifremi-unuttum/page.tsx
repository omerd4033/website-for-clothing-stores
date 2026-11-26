import type { Metadata } from "next";
import { Suspense } from "react";
import { ForgotForm } from "@/components/store/auth-forms";

export const metadata: Metadata = { title: "Şifremi unuttum", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <ForgotForm />
    </Suspense>
  );
}

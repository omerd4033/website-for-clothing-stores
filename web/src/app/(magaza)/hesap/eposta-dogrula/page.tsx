import type { Metadata } from "next";
import { Suspense } from "react";
import { ConfirmEmail } from "@/components/store/auth-forms";

export const metadata: Metadata = { title: "E-posta doğrulama", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <ConfirmEmail />
    </Suspense>
  );
}

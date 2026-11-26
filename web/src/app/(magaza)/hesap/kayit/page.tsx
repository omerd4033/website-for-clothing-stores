import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthForm } from "@/components/store/auth-forms";

export const metadata: Metadata = { title: "Üye ol", robots: { index: false } };

export default function RegisterPage() {
  return (
    <Suspense>
      <AuthForm mode="kayit" />
    </Suspense>
  );
}

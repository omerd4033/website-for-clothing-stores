import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthForm } from "@/components/store/auth-forms";

export const metadata: Metadata = { title: "Giriş yap", robots: { index: false } };

export default function LoginPage() {
  return (
    <Suspense>
      <AuthForm mode="giris" />
    </Suspense>
  );
}

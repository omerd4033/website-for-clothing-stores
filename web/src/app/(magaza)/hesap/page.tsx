import type { Metadata } from "next";
import { Suspense } from "react";
import { ProfilePage } from "@/components/store/account-pages";

export const metadata: Metadata = { title: "Hesabım", robots: { index: false } };

export default function Page() {
  return (
    <Suspense>
      <ProfilePage />
    </Suspense>
  );
}

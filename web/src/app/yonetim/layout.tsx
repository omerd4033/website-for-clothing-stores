import type { Metadata } from "next";
import { Suspense } from "react";
import { AdminShell } from "@/components/admin/shell";

export const metadata: Metadata = { title: { default: "Yönetim", template: "%s · Yönetim" }, robots: { index: false, follow: false } };

// Yönetim paneli tamamen istemci tarafında ve oturuma bağlı: statik kabukta yalnızca yükleme göstergesi bulunur.
export default function AdminLayout({ children }: LayoutProps<"/yonetim">) {
  return (
    <Suspense fallback={<div className="p-10 text-[13px] text-ink-soft">Yükleniyor…</div>}>
      <AdminShell>{children}</AdminShell>
    </Suspense>
  );
}

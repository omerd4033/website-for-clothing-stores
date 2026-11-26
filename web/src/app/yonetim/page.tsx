"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect } from "react";
import { useAutoReload } from "@/components/admin/admin-context";
import { RevenueChart } from "@/components/admin/revenue-chart";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, Stat, useLoad } from "@/components/admin/ui";
import { api, unwrap } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { tl } from "@/lib/format";

export default function DashboardPage() {
  const { isAdmin } = useAuth();
  const router = useRouter();
  // Kasiyer için özet yerine doğrudan kasa açılır.
  useEffect(() => { if (!isAdmin) router.replace("/yonetim/kasa"); }, [isAdmin, router]);

  const d = useLoad(async () => (isAdmin ? unwrap(api.GET("/api/admin/reports/dashboard")) : null), [isAdmin]);
  useAutoReload(d.reload, { orders: true, stock: true });
  if (!isAdmin) return null;
  const x = d.data;

  return (
    <>
      <PageHead title="Özet">
        <Link href="/yonetim/kasa" className="btn-primary btn-sm">Kasayı aç</Link>
      </PageHead>
      <ErrorNote error={d.error} />
      {x && (
        <div className="px-5 md:px-8 py-6 space-y-10">
          <div className="grid grid-cols-2 lg:grid-cols-5 gap-6">
            <Stat label="Bugün mağaza" value={tl(x.todayStore)} />
            <Stat label="Bugün online" value={tl(x.todayOnline)} />
            <Stat label="Bugünkü işlem" value={String(x.todayOrders)} />
            <Link href="/yonetim/siparisler" className="block hover:opacity-80">
              <Stat label="Hazırlanacak" value={String(x.pendingOrders)} note={x.awaitingPayment > 0 ? `${x.awaitingPayment} havale bekliyor` : undefined} />
            </Link>
            <Link href="/yonetim/stok" className="block hover:opacity-80"><Stat label="Az stoklu varyant" value={String(x.lowStockVariants)} /></Link>
          </div>
          <section>
            <h2 className="text-xl mb-4">Son 14 gün ciro</h2>
            <RevenueChart rows={x.last14Days} />
          </section>
        </div>
      )}
    </>
  );
}

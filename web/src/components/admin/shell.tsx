"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useAuth } from "@/lib/auth";
import { cx } from "@/lib/format";
import { AdminRealtimeProvider, useAdmin } from "./admin-context";

const nav: { href: string; label: string; admin?: boolean }[] = [
  { href: "/yonetim", label: "Özet", admin: true },
  { href: "/yonetim/kasa", label: "Kasa" },
  { href: "/yonetim/fisler", label: "Fişler ve iade" },
  { href: "/yonetim/siparisler", label: "Online siparişler" },
  { href: "/yonetim/urunler", label: "Ürünler" },
  { href: "/yonetim/stok", label: "Stok" },
  { href: "/yonetim/raporlar", label: "Raporlar", admin: true },
  { href: "/yonetim/kuponlar", label: "Kuponlar", admin: true },
  { href: "/yonetim/musteriler", label: "Müşteriler", admin: true },
  { href: "/yonetim/kullanicilar", label: "Kullanıcılar", admin: true },
  { href: "/yonetim/ayarlar", label: "Mağaza ayarları", admin: true },
  { href: "/yonetim/denetim", label: "Denetim kaydı", admin: true },
];

function ConnectionBadge() {
  const { status } = useAdmin();
  if (status === "bagli") return <span className="flex items-center gap-1.5 text-[11.5px] text-ink-soft"><span className="size-1.5 rounded-full bg-olive" />Canlı</span>;
  return (
    <span className="flex items-center gap-1.5 text-[11.5px] text-warn">
      <span className="size-1.5 rounded-full bg-warn animate-pulse" />
      {status === "kopuk" ? "Bağlantı koptu, yeniden deneniyor" : "Bağlanıyor…"}
    </span>
  );
}

function NewOrderToast() {
  const { lastOrder } = useAdmin();
  // Her yeni sipariş için bileşen yeniden oluşur (key), kendi zamanlayıcısıyla kapanır.
  return lastOrder ? <Toast key={lastOrder.id} order={lastOrder} /> : null;
}

function Toast({ order: lastOrder }: { order: NonNullable<ReturnType<typeof useAdmin>["lastOrder"]> }) {
  const [visible, setVisible] = useState(true);
  useEffect(() => {
    const t = setTimeout(() => setVisible(false), 8000);
    return () => clearTimeout(t);
  }, []);
  if (!visible) return null;
  return (
    <Link href={`/yonetim/siparisler/${lastOrder.id}`} onClick={() => setVisible(false)}
      className="no-print fixed bottom-5 right-5 z-50 bg-ink text-paper px-5 py-4 text-[13px] max-w-xs" role="status">
      <span className="block text-[11px] tracking-[0.12em] uppercase text-paper/60 mb-1">Yeni online sipariş</span>
      {lastOrder.number} · {lastOrder.customer} · {lastOrder.total.toLocaleString("tr-TR", { style: "currency", currency: "TRY" })}
    </Link>
  );
}

function Sidebar({ onNavigate }: { onNavigate?: () => void }) {
  const pathname = usePathname();
  const { isAdmin, user, logout } = useAuth();
  const { newOrders, clearNewOrders } = useAdmin();
  const router = useRouter();
  return (
    <div className="flex flex-col h-full">
      <Link href="/" className="font-serif text-[22px] px-5 h-14 flex items-center border-b border-line">Atölye <span className="ml-2 text-[11px] font-sans tracking-[0.14em] uppercase text-ink-soft">Yönetim</span></Link>
      <nav className="flex-1 overflow-y-auto py-3">
        {nav.filter((n) => !n.admin || isAdmin).map((n) => {
          const active = n.href === "/yonetim" ? pathname === n.href : pathname.startsWith(n.href);
          return (
            <Link key={n.href} href={n.href}
              onClick={() => { if (n.href === "/yonetim/siparisler") clearNewOrders(); onNavigate?.(); }}
              className={cx("flex items-center justify-between px-5 py-2 text-[13.5px] border-l-2",
                active ? "border-ink bg-paper-deep text-ink" : "border-transparent text-ink-soft hover:text-ink")}>
              {n.label}
              {n.href === "/yonetim/siparisler" && newOrders > 0 && (
                <span className="min-w-5 h-5 px-1.5 text-[11px] leading-5 text-center bg-olive text-paper rounded-full tabular-nums">{newOrders}</span>
              )}
            </Link>
          );
        })}
      </nav>
      <div className="border-t border-line px-5 py-4 text-[12.5px] space-y-2">
        <ConnectionBadge />
        <p className="truncate">{user?.fullName}</p>
        <button className="text-ink-soft hover:text-ink" onClick={async () => { await logout(); router.push("/hesap/giris"); }}>Çıkış</button>
      </div>
    </div>
  );
}

function Guard({ children }: { children: React.ReactNode }) {
  const { user, loading, isStaff } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  useEffect(() => {
    if (loading) return;
    if (!user) router.replace(`/hesap/giris?donus=${encodeURIComponent(pathname)}`);
  }, [loading, user, router, pathname]);
  if (loading || !user) return <div className="p-10 text-[13px] text-ink-soft">Yükleniyor…</div>;
  if (!isStaff) return <div className="p-10"><p className="notice-error max-w-md">Bu bölüme erişim yetkiniz yok.</p><Link href="/" className="link text-[13px] mt-4 inline-block">Mağazaya dön</Link></div>;
  return <>{children}</>;
}

export function AdminShell({ children }: { children: React.ReactNode }) {
  const [open, setOpen] = useState(false);
  return (
    <Guard>
      <AdminRealtimeProvider>
        <div className="min-h-dvh flex bg-paper">
          <aside className="no-print hidden lg:block w-56 shrink-0 border-r border-line sticky top-0 h-dvh">
            <Sidebar />
          </aside>
          {open && (
            <div className="no-print fixed inset-0 z-40 lg:hidden">
              <div className="absolute inset-0 bg-ink/30" onClick={() => setOpen(false)} />
              <aside className="absolute inset-y-0 left-0 w-64 bg-paper"><Sidebar onNavigate={() => setOpen(false)} /></aside>
            </div>
          )}
          <div className="flex-1 min-w-0">
            <div className="no-print lg:hidden h-12 flex items-center px-4 border-b border-line">
              <button onClick={() => setOpen(true)} className="text-[13px]">Menü</button>
            </div>
            {children}
          </div>
          <NewOrderToast />
        </div>
      </AdminRealtimeProvider>
    </Guard>
  );
}

/** Sayfa başlığı + sağda eylemler. */
export function PageHead({ title, children }: { title: string; children?: React.ReactNode }) {
  return (
    <div className="no-print flex flex-wrap items-center justify-between gap-3 px-5 md:px-8 pt-6 pb-4 border-b border-line">
      <h1 className="text-[26px] leading-none">{title}</h1>
      <div className="flex flex-wrap items-center gap-2">{children}</div>
    </div>
  );
}

export function AdminOnly({ children }: { children: React.ReactNode }) {
  const { isAdmin } = useAuth();
  if (!isAdmin) return <div className="p-8"><p className="notice-error max-w-md">Bu sayfa yalnızca yöneticiler içindir.</p></div>;
  return <>{children}</>;
}

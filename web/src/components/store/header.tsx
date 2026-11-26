import Link from "next/link";
import { Suspense } from "react";
import { connection } from "next/server";
import { getCategories, getSettings } from "@/lib/server-api";
import { HeaderActions, MobileMenu } from "./header-client";

async function NavLinks() {
  await connection();
  const cats = await getCategories().catch(() => []);
  const top = cats.filter((c) => !c.parentId);
  return (
    <>
      <nav className="hidden md:flex items-center gap-7 text-[13px] tracking-[0.04em]">
        {top.map((c) => (
          <Link key={c.id} href={`/kategori/${c.slug}`} className="hover:text-olive transition-colors">
            {c.name}
          </Link>
        ))}
        <Link href="/urunler?sirala=yeni" className="hover:text-olive transition-colors">Yeni gelenler</Link>
      </nav>
      <MobileMenu categories={cats} />
    </>
  );
}

async function ShippingNote() {
  await connection();
  const s = await getSettings().catch(() => null);
  if (!s) return null;
  return <>{s.freeShippingThreshold.toLocaleString("tr-TR")} ₺ ve üzeri siparişlerde kargo ücretsiz · 14 gün içinde değişim</>;
}

export function SiteHeader() {
  return (
    <header className="sticky top-0 z-30 bg-paper/95 backdrop-blur-[2px] border-b border-line">
      <div className="text-center text-[11.5px] tracking-[0.06em] text-ink-soft py-1.5 border-b border-line">
        <Suspense fallback={<>14 gün içinde değişim</>}>
          <ShippingNote />
        </Suspense>
      </div>
      <div className="mx-auto max-w-[1400px] px-4 md:px-8 h-16 grid grid-cols-[1fr_auto_1fr] items-center">
        <div className="flex items-center gap-6">
          <Suspense fallback={<div className="hidden md:block w-64" />}>
            <NavLinks />
          </Suspense>
        </div>
        <Link href="/" className="font-serif text-[26px] leading-none tracking-[-0.02em]" aria-label="Atölye Giyim ana sayfa">
          Atölye
        </Link>
        <HeaderActions />
      </div>
    </header>
  );
}

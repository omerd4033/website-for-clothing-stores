"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import type { Schemas } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useCart } from "@/lib/cart";
import { BagIcon, CloseIcon, HeartIcon, MenuIcon, SearchIcon, UserIcon } from "./icons";

export function HeaderActions() {
  const { count, setOpen } = useCart();
  const { user, isStaff } = useAuth();
  const [searching, setSearching] = useState(false);
  const [q, setQ] = useState("");
  const router = useRouter();
  const input = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (searching) input.current?.focus();
  }, [searching]);

  return (
    <div className="flex items-center justify-end gap-4 md:gap-5">
      {searching ? (
        <form
          role="search"
          className="flex items-center border-b border-ink"
          onSubmit={(e) => {
            e.preventDefault();
            if (q.trim()) router.push(`/urunler?q=${encodeURIComponent(q.trim())}`);
            setSearching(false);
          }}
        >
          <input
            ref={input}
            value={q}
            onChange={(e) => setQ(e.target.value)}
            onBlur={() => !q && setSearching(false)}
            placeholder="Ürün ara"
            aria-label="Ürün ara"
            className="w-32 md:w-48 bg-transparent py-1 text-[14px] outline-none"
          />
          <button type="button" onClick={() => setSearching(false)} aria-label="Aramayı kapat"><CloseIcon className="size-4" /></button>
        </form>
      ) : (
        <button onClick={() => setSearching(true)} aria-label="Ara" className="hover:text-olive"><SearchIcon /></button>
      )}
      {isStaff && (
        <Link href="/yonetim" className="hidden lg:inline text-[12px] tracking-[0.06em] uppercase text-ink-soft hover:text-ink">Yönetim</Link>
      )}
      <Link href={user ? "/hesap" : "/hesap/giris"} aria-label={user ? "Hesabım" : "Giriş yap"} className="hover:text-olive"><UserIcon /></Link>
      <Link href="/favoriler" aria-label="Favoriler" className="hidden sm:block hover:text-olive"><HeartIcon /></Link>
      <button onClick={() => setOpen(true)} aria-label={`Sepet, ${count} ürün`} className="relative hover:text-olive">
        <BagIcon />
        {count > 0 && (
          <span className="absolute -top-1.5 -right-2 min-w-4 h-4 px-1 text-[10px] leading-4 text-center bg-ink text-paper rounded-full tabular-nums">
            {count}
          </span>
        )}
      </button>
    </div>
  );
}

export function MobileMenu({ categories }: { categories: Schemas["CategoryDto"][] }) {
  const [open, setOpen] = useState(false);
  const top = categories.filter((c) => !c.parentId);
  return (
    <>
      <button className="md:hidden" onClick={() => setOpen(true)} aria-label="Menü"><MenuIcon /></button>
      {open && (
        <div className="fixed inset-0 z-50 md:hidden" role="dialog" aria-modal>
          <div className="absolute inset-0 bg-ink/30" onClick={() => setOpen(false)} />
          <div className="absolute inset-y-0 left-0 w-[86%] max-w-sm bg-paper p-6 overflow-y-auto">
            <button onClick={() => setOpen(false)} aria-label="Kapat" className="mb-8"><CloseIcon /></button>
            <ul className="space-y-6">
              {top.map((c) => (
                <li key={c.id}>
                  <Link href={`/kategori/${c.slug}`} onClick={() => setOpen(false)} className="font-serif text-2xl">{c.name}</Link>
                  <ul className="mt-3 space-y-2 pl-0.5">
                    {categories.filter((s) => s.parentId === c.id).map((s) => (
                      <li key={s.id}>
                        <Link href={`/kategori/${s.slug}`} onClick={() => setOpen(false)} className="text-[15px] text-ink-soft">{s.name}</Link>
                      </li>
                    ))}
                  </ul>
                </li>
              ))}
              <li><Link href="/urunler?sirala=yeni" onClick={() => setOpen(false)} className="font-serif text-2xl">Yeni gelenler</Link></li>
              <li className="pt-6 border-t border-line text-[15px] space-y-3">
                <Link href="/hesap" onClick={() => setOpen(false)} className="block">Hesabım</Link>
                <Link href="/favoriler" onClick={() => setOpen(false)} className="block">Favoriler</Link>
              </li>
            </ul>
          </div>
        </div>
      )}
    </>
  );
}

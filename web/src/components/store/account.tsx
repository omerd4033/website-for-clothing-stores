"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cx } from "@/lib/format";

/** Giriş gerektiren sayfalar: oturum yoksa girişe yönlendirir, dönüş adresini korur. */
export function RequireAuth({ children }: { children: React.ReactNode }) {
  const { user, loading } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  useEffect(() => {
    if (!loading && !user) router.replace(`/hesap/giris?donus=${encodeURIComponent(pathname)}`);
  }, [loading, user, router, pathname]);
  if (loading || !user) return <div className="py-24 text-center text-ink-soft text-[14px]">Yükleniyor…</div>;
  return <>{children}</>;
}

const links = [
  { href: "/hesap", label: "Profil" },
  { href: "/hesap/siparisler", label: "Siparişlerim" },
  { href: "/hesap/adresler", label: "Adreslerim" },
  { href: "/favoriler", label: "Favorilerim" },
];

export function AccountShell({ title, children }: { title: string; children: React.ReactNode }) {
  const pathname = usePathname();
  const { user, logout } = useAuth();
  const router = useRouter();
  return (
    <RequireAuth>
      <div className="mx-auto max-w-[1100px] px-4 md:px-8 pt-10 md:pt-14">
        <p className="eyebrow mb-2">Hesabım</p>
        <h1 className="text-[34px] md:text-[42px] leading-none mb-8">{title}</h1>
        <div className="grid md:grid-cols-[200px_1fr] gap-8 md:gap-14">
          <nav className="flex md:flex-col gap-5 md:gap-3 text-[14px] overflow-x-auto border-b md:border-b-0 border-line pb-3 md:pb-0">
            {links.map((l) => (
              <Link key={l.href} href={l.href} className={cx("whitespace-nowrap", pathname === l.href ? "text-ink underline underline-offset-4" : "text-ink-soft hover:text-ink")}>
                {l.label}
              </Link>
            ))}
            <button onClick={async () => { await logout(); router.push("/"); }} className="text-left text-ink-soft hover:text-ink whitespace-nowrap md:mt-6">
              Çıkış yap
            </button>
          </nav>
          <div>
            {user && !user.emailConfirmed && <EmailBanner />}
            {children}
          </div>
        </div>
      </div>
    </RequireAuth>
  );
}

function EmailBanner() {
  return (
    <div className="notice-warn mb-6 flex flex-wrap items-center justify-between gap-2">
      <span>E-posta adresinizi henüz doğrulamadınız.</span>
      <ResendButton />
    </div>
  );
}

function ResendButton() {
  const [sent, setSent] = useState(false);
  if (sent) return <span className="text-[13px]">Doğrulama e-postası gönderildi.</span>;
  return (
    <button className="link text-[13px]" onClick={async () => { await api.POST("/api/auth/resend-confirmation"); setSent(true); }}>
      Tekrar gönder
    </button>
  );
}

export function FieldError({ msg }: { msg?: string | null }) {
  return msg ? <p className="text-[12.5px] text-danger mt-1">{msg}</p> : null;
}

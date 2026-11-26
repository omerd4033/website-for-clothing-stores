"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { api, ApiError, errorMessage, unwrap } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { FieldError } from "./account";

function Shell({ title, children, aside }: { title: string; children: React.ReactNode; aside?: React.ReactNode }) {
  return (
    <div className="mx-auto max-w-[1000px] px-4 md:px-8 pt-12 md:pt-20 grid md:grid-cols-2 gap-12 md:gap-20">
      <div>
        <h1 className="text-[36px] md:text-[44px] leading-none mb-8">{title}</h1>
        {children}
      </div>
      {aside && <div className="md:pt-20 text-[14px] text-ink-soft leading-relaxed">{aside}</div>}
    </div>
  );
}

/** Şifre kuralları istemci tarafında da gösterilir (sunucu asıl doğrulamayı yapar). */
export function passwordProblems(p: string) {
  const r: string[] = [];
  if (p.length < 10) r.push("en az 10 karakter");
  if (!/[a-zçğıöşü]/.test(p)) r.push("bir küçük harf");
  if (!/[A-ZÇĞİÖŞÜ]/.test(p)) r.push("bir büyük harf");
  if (!/\d/.test(p)) r.push("bir rakam");
  return r;
}

export function AuthForm({ mode }: { mode: "giris" | "kayit" }) {
  const { login, register, user, isStaff } = useAuth();
  const router = useRouter();
  const sp = useSearchParams();
  const back = sp.get("donus");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [fullName, setFullName] = useState("");
  const [err, setErr] = useState<ApiError | string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (user) router.replace(back?.startsWith("/") ? back : isStaff ? "/yonetim" : "/hesap");
  }, [user, isStaff, back, router]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErr(null);
    if (mode === "kayit") {
      const probs = passwordProblems(password);
      if (probs.length) { setErr(`Şifre ${probs.join(", ")} içermeli.`); return; }
    }
    setBusy(true);
    try {
      if (mode === "giris") await login(email, password);
      else await register(email, password, fullName);
    } catch (ex) {
      setErr(ex instanceof ApiError ? ex : errorMessage(ex));
    } finally {
      setBusy(false);
    }
  };

  const apiErr = err instanceof ApiError ? err : null;
  const pwHint = mode === "kayit" && password ? passwordProblems(password) : [];

  return (
    <Shell
      title={mode === "giris" ? "Giriş yap" : "Üye ol"}
      aside={mode === "giris" ? (
        <>
          <p className="font-serif text-xl text-ink mb-2">Hesabınız yok mu?</p>
          <p className="mb-5">Üye olunca siparişlerinizi takip edebilir, adreslerinizi kaydedebilir ve favorilerinizi saklayabilirsiniz. Sepetiniz hesabınıza taşınır.</p>
          <Link href={`/hesap/kayit${back ? `?donus=${encodeURIComponent(back)}` : ""}`} className="btn-outline">Üye ol</Link>
        </>
      ) : (
        <>
          <p className="font-serif text-xl text-ink mb-2">Zaten üye misiniz?</p>
          <Link href={`/hesap/giris${back ? `?donus=${encodeURIComponent(back)}` : ""}`} className="btn-outline mt-3">Giriş yap</Link>
        </>
      )}
    >
      <form onSubmit={submit} className="space-y-5" noValidate>
        {err && <p className="notice-error">{typeof err === "string" ? err : err.message}</p>}
        {mode === "kayit" && (
          <div>
            <label className="label" htmlFor="fullName">Ad soyad</label>
            <input id="fullName" className="field" value={fullName} onChange={(e) => setFullName(e.target.value)} autoComplete="name" required />
            <FieldError msg={apiErr?.field("fullName")} />
          </div>
        )}
        <div>
          <label className="label" htmlFor="email">E-posta</label>
          <input id="email" type="email" className="field" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="email" required />
          <FieldError msg={apiErr?.field("email")} />
        </div>
        <div>
          <div className="flex justify-between">
            <label className="label" htmlFor="password">Şifre</label>
            {mode === "giris" && <Link href="/hesap/sifremi-unuttum" className="text-[12px] text-ink-soft link">Şifremi unuttum</Link>}
          </div>
          <input id="password" type="password" className="field" value={password} onChange={(e) => setPassword(e.target.value)}
            autoComplete={mode === "giris" ? "current-password" : "new-password"} required />
          {mode === "kayit" && (
            <p className={`text-[12px] mt-1.5 ${pwHint.length ? "text-ink-soft" : "text-olive-dark"}`}>
              {password && !pwHint.length ? "Şifre uygun." : "En az 10 karakter; büyük harf, küçük harf ve rakam içermeli."}
            </p>
          )}
          <FieldError msg={apiErr?.field("password")} />
        </div>
        <button className="btn-primary w-full" disabled={busy}>{busy ? "Lütfen bekleyin…" : mode === "giris" ? "Giriş yap" : "Üye ol"}</button>
      </form>
    </Shell>
  );
}

export function ForgotForm() {
  const [email, setEmail] = useState("");
  const [msg, setMsg] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  return (
    <Shell title="Şifremi unuttum" aside={<p>E-posta adresinize, şifrenizi yenileyebileceğiniz bir bağlantı göndereceğiz. Bağlantı 3 saat geçerlidir.</p>}>
      {msg ? <p className="notice-ok">{msg}</p> : (
        <form className="space-y-5" onSubmit={async (e) => {
          e.preventDefault(); setBusy(true); setErr(null);
          try { const r = (await unwrap(api.POST("/api/auth/forgot-password", { body: { email } }))) as { message?: string } | undefined; setMsg(r?.message ?? "Bağlantı gönderildi."); }
          catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
        }}>
          {err && <p className="notice-error">{err}</p>}
          <div>
            <label className="label" htmlFor="email">E-posta</label>
            <input id="email" type="email" className="field" value={email} onChange={(e) => setEmail(e.target.value)} required />
          </div>
          <button className="btn-primary w-full" disabled={busy}>Bağlantı gönder</button>
        </form>
      )}
    </Shell>
  );
}

export function ResetForm() {
  const sp = useSearchParams();
  const [password, setPassword] = useState("");
  const [done, setDone] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const email = sp.get("email") ?? "";
  const token = sp.get("token") ?? "";
  return (
    <Shell title="Yeni şifre">
      {done ? (
        <div className="space-y-5"><p className="notice-ok">Şifreniz güncellendi.</p><Link href="/hesap/giris" className="btn-primary">Giriş yap</Link></div>
      ) : (
        <form className="space-y-5" onSubmit={async (e) => {
          e.preventDefault(); setErr(null);
          const probs = passwordProblems(password);
          if (probs.length) { setErr(`Şifre ${probs.join(", ")} içermeli.`); return; }
          setBusy(true);
          try { await unwrap(api.POST("/api/auth/reset-password", { body: { email, token, newPassword: password } })); setDone(true); }
          catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
        }}>
          {err && <p className="notice-error">{err}</p>}
          <p className="text-[14px] text-ink-soft">{email}</p>
          <div>
            <label className="label" htmlFor="pw">Yeni şifre</label>
            <input id="pw" type="password" className="field" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" required />
          </div>
          <button className="btn-primary w-full" disabled={busy || !token}>Şifreyi güncelle</button>
        </form>
      )}
    </Shell>
  );
}

export function ConfirmEmail() {
  const sp = useSearchParams();
  const userId = sp.get("u"), token = sp.get("token");
  const valid = !!userId && !!token;
  const [result, setState] = useState<"bekliyor" | "tamam" | string>("bekliyor");
  // Geçersiz bağlantı render sırasında belirlenir; effect yalnızca API çağrısını yapar.
  const state = valid ? result : "Bağlantı geçersiz.";
  useEffect(() => {
    if (!userId || !token) return;
    unwrap(api.POST("/api/auth/confirm-email", { body: { userId, token } }))
      .then(() => setState("tamam"))
      .catch((e) => setState(errorMessage(e)));
  }, [userId, token]);
  return (
    <Shell title="E-posta doğrulama">
      {state === "bekliyor" ? <p className="text-ink-soft">Doğrulanıyor…</p>
        : state === "tamam" ? <div className="space-y-5"><p className="notice-ok">E-posta adresiniz doğrulandı.</p><Link href="/" className="btn-outline">Alışverişe devam et</Link></div>
        : <p className="notice-error">{state}</p>}
    </Shell>
  );
}

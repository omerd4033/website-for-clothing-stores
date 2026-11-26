const money = new Intl.NumberFormat("tr-TR", { style: "currency", currency: "TRY", minimumFractionDigits: 2 });
const moneyShort = new Intl.NumberFormat("tr-TR", { style: "currency", currency: "TRY", maximumFractionDigits: 0 });
const dateTime = new Intl.DateTimeFormat("tr-TR", { dateStyle: "medium", timeStyle: "short", timeZone: "Europe/Istanbul" });
const date = new Intl.DateTimeFormat("tr-TR", { dateStyle: "long", timeZone: "Europe/Istanbul" });

/** 1.290,00 ₺ – tam sayı fiyatlarda kuruş gösterilmez (vitrin). */
export const tl = (n: number, exact = false) => (exact || n % 1 !== 0 ? money : moneyShort).format(n);
export const tlExact = (n: number) => money.format(n);
export const fmtDateTime = (s: string) => dateTime.format(new Date(s));
export const fmtDate = (s: string) => date.format(new Date(s));

/** İstanbul saatine göre bugünün tarihi (YYYY-MM-DD). */
export function todayLocal(offsetDays = 0) {
  const d = new Date(Date.now() + offsetDays * 86400000);
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Europe/Istanbul" }).format(d);
}

/** Görsel tabanı + genişlik → srcset. */
export const imgSrc = (base: string, w: 400 | 800 | 1200) => `${base}-${w}.webp`;
export const imgSrcSet = (base: string) => `${base}-400.webp 400w, ${base}-800.webp 800w, ${base}-1200.webp 1200w`;

export const cx = (...c: (string | false | null | undefined)[]) => c.filter(Boolean).join(" ");

/** Türkçe çoğul gerektirmez ama sayı + birim biçimi tek yerde. */
export const adet = (n: number) => `${n} adet`;

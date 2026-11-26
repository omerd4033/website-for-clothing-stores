import Link from "next/link";

export default function NotFound() {
  return (
    <div className="flex-1 flex flex-col items-center justify-center px-4 py-32 text-center">
      <p className="eyebrow mb-4">404</p>
      <h1 className="text-[36px] md:text-[44px] leading-tight mb-4">Aradığınız sayfa burada değil</h1>
      <p className="text-ink-soft mb-8 max-w-md">Ürün satıştan kaldırılmış ya da bağlantı değişmiş olabilir.</p>
      <div className="flex gap-3">
        <Link href="/" className="btn-primary">Ana sayfa</Link>
        <Link href="/urunler" className="btn-outline">Tüm ürünler</Link>
      </div>
    </div>
  );
}

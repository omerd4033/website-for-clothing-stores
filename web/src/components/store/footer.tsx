import Link from "next/link";

export function SiteFooter() {
  return (
    <footer className="mt-24 border-t border-line bg-paper-deep/50">
      <div className="mx-auto max-w-[1400px] px-4 md:px-8 py-14 grid gap-10 md:grid-cols-[2fr_1fr_1fr_1fr] text-[14px]">
        <div className="max-w-sm">
          <p className="font-serif text-2xl mb-3">Atölye</p>
          <p className="text-ink-soft leading-relaxed">
            Kadıköy&apos;deki mağazamızda ve online. Keten, yün ve pamuktan; sezon değil, yıllar boyunca giyilecek parçalar.
          </p>
        </div>
        <div>
          <p className="eyebrow mb-4">Alışveriş</p>
          <ul className="space-y-2.5 text-ink-soft">
            <li><Link href="/kategori/kadin" className="hover:text-ink">Kadın</Link></li>
            <li><Link href="/kategori/erkek" className="hover:text-ink">Erkek</Link></li>
            <li><Link href="/kategori/aksesuar" className="hover:text-ink">Aksesuar</Link></li>
            <li><Link href="/urunler?sirala=yeni" className="hover:text-ink">Yeni gelenler</Link></li>
          </ul>
        </div>
        <div>
          <p className="eyebrow mb-4">Yardım</p>
          <ul className="space-y-2.5 text-ink-soft">
            <li><Link href="/hesap/siparisler" className="hover:text-ink">Sipariş takibi</Link></li>
            <li><Link href="/bilgi/iade-degisim" className="hover:text-ink">İade ve değişim</Link></li>
            <li><Link href="/bilgi/kargo" className="hover:text-ink">Kargo ve teslimat</Link></li>
          </ul>
        </div>
        <div>
          <p className="eyebrow mb-4">Mağaza</p>
          <address className="not-italic text-ink-soft leading-relaxed">
            Moda Caddesi No: 1<br />Kadıköy / İstanbul<br />Her gün 10.00 – 20.00
          </address>
        </div>
      </div>
      <div className="border-t border-line">
        <div className="mx-auto max-w-[1400px] px-4 md:px-8 py-5 flex flex-wrap justify-between gap-3 text-[12px] text-ink-faint">
          <span>© Atölye Giyim Tekstil Ltd. Şti.</span>
          <span>Kapıda ödeme · Havale / EFT</span>
        </div>
      </div>
    </footer>
  );
}

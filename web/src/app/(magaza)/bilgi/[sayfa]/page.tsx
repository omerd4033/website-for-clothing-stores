import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { Suspense } from "react";

const pages: Record<string, { title: string; body: React.ReactNode }> = {
  "iade-degisim": {
    title: "İade ve değişim",
    body: (
      <>
        <p>Teslim aldığınız ürünü 14 gün içinde iade edebilir veya değiştirebilirsiniz. Ürün kullanılmamış, etiketleri sökülmemiş olmalıdır.</p>
        <p>Mağazadan aldığınız ürünleri fişinizle Kadıköy mağazamızda değiştirebilirsiniz. Online siparişlerinizi mağazamızda veya anlaşmalı kargoyla iade edebilirsiniz.</p>
        <p>İade onaylandıktan sonra ödeme, kapıda ödemede havale ile, havale/EFT ödemelerinde aynı hesaba 3 iş günü içinde yapılır.</p>
      </>
    ),
  },
  kargo: {
    title: "Kargo ve teslimat",
    body: (
      <>
        <p>Siparişler 1–2 iş günü içinde kargoya verilir ve Türkiye genelinde ortalama 2–3 iş gününde teslim edilir.</p>
        <p>Belirli tutarın üzerindeki siparişlerde kargo ücretsizdir; güncel sınır sepet sayfasında gösterilir.</p>
        <p>Kargoya verildiğinde takip numarası &quot;Siparişlerim&quot; sayfasında görünür.</p>
      </>
    ),
  },
  "beden-tablosu": {
    title: "Beden tablosu",
    body: (
      <table className="tbl max-w-lg">
        <thead><tr><th>Beden</th><th className="num">Göğüs (cm)</th><th className="num">Bel (cm)</th><th className="num">Basen (cm)</th></tr></thead>
        <tbody>
          {[["XS / 34", 82, 64, 90], ["S / 36", 86, 68, 94], ["M / 38", 90, 72, 98], ["L / 40", 96, 78, 104], ["XL / 42", 102, 84, 110], ["XXL / 44", 108, 90, 116]].map((r) => (
            <tr key={r[0]}><td>{r[0]}</td><td className="num">{r[1]}</td><td className="num">{r[2]}</td><td className="num">{r[3]}</td></tr>
          ))}
        </tbody>
      </table>
    ),
  },
};

export function generateStaticParams() {
  return Object.keys(pages).map((sayfa) => ({ sayfa }));
}

export async function generateMetadata({ params }: PageProps<"/bilgi/[sayfa]">): Promise<Metadata> {
  const { sayfa } = await params;
  return { title: pages[sayfa]?.title ?? "Bilgi" };
}

export default function InfoPage({ params }: PageProps<"/bilgi/[sayfa]">) {
  return <Suspense>{params.then(({ sayfa }) => <Info sayfa={sayfa} />)}</Suspense>;
}

function Info({ sayfa }: { sayfa: string }) {
  const page = pages[sayfa];
  if (!page) notFound();
  return (
    <article className="mx-auto max-w-[720px] px-4 md:px-8 pt-12 md:pt-16">
      <h1 className="text-[36px] md:text-[44px] leading-none mb-8">{page.title}</h1>
      <div className="space-y-4 text-[15px] leading-relaxed text-ink-soft">{page.body}</div>
    </article>
  );
}

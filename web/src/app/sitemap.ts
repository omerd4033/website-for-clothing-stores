import type { MetadataRoute } from "next";
import { connection } from "next/server";
import { getCategories, getSitemapSlugs } from "@/lib/server-api";

export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  await connection(); // derleme sırasında API'ye bağımlı olmasın
  const site = process.env.SITE_URL ?? "http://localhost:3000";
  const [cats, slugs] = await Promise.all([getCategories().catch(() => []), getSitemapSlugs().catch(() => [])]);
  return [
    { url: `${site}/`, changeFrequency: "daily", priority: 1 },
    { url: `${site}/urunler`, changeFrequency: "daily", priority: 0.8 },
    ...cats.map((c) => ({ url: `${site}/kategori/${c.slug}`, changeFrequency: "daily" as const, priority: 0.7 })),
    ...slugs.map((s) => ({ url: `${site}/urun/${s}`, changeFrequency: "weekly" as const, priority: 0.6 })),
  ];
}

import "server-only";
import { cacheLife, cacheTag } from "next/cache";
import type { components } from "./api-types";

type S = components["schemas"];

/** Sunucu bileşenlerinin API'ye doğrudan (iç ağdan) gittiği adres. */
const API = process.env.API_INTERNAL_URL ?? "http://localhost:5080";

async function get<T>(path: string): Promise<T | null> {
  const res = await fetch(`${API}${path}`, { headers: { Accept: "application/json" } });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`API ${res.status}: ${path}`);
  return res.json() as Promise<T>;
}

/*
  Katalog verileri "use cache" ile önbelleğe alınır (API tarafında ayrıca output cache var).
  Stok ve fiyat, sayfa açıldıktan sonra /api/catalog/live ve SignalR ile canlı güncellenir;
  bu yüzden burada kısa ömürlü cache güvenlidir.
*/

export async function getCategories() {
  "use cache";
  cacheLife("minutes");
  cacheTag("catalog");
  return (await get<S["CategoryDto"][]>("/api/catalog/categories")) ?? [];
}

export async function getSettings() {
  "use cache";
  cacheLife("minutes");
  cacheTag("catalog");
  return get<S["PublicSettingsDto"]>("/api/catalog/settings");
}

export async function getProducts(query: string) {
  "use cache";
  cacheLife("seconds");
  cacheTag("catalog");
  return get<S["CatalogPage"]>(`/api/catalog/products${query ? `?${query}` : ""}`);
}

export async function getProduct(slug: string) {
  "use cache";
  cacheLife("seconds");
  cacheTag("catalog");
  return get<S["ProductDetailDto"]>(`/api/catalog/products/${encodeURIComponent(slug)}`);
}

export async function getSitemapSlugs() {
  "use cache";
  cacheLife("hours");
  return (await get<string[]>("/api/catalog/sitemap")) ?? [];
}

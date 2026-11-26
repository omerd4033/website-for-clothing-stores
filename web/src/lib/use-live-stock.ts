"use client";

import { useCallback, useEffect, useState } from "react";
import { api, unwrap, type Schemas } from "./api";
import { useHub, type StockUpdate } from "./realtime";

type Live = Schemas["LiveStockDto"];

/**
 * Sayfadaki ürünlerin stok ve fiyatını canlı tutar:
 * açılışta /api/catalog/live (cache'siz) çağrılır, sonra SignalR ile anlık güncellenir;
 * bağlantı koparsa kullanıcıya bildirilir ve yeniden bağlanınca veri tekrar çekilir.
 */
export function useLiveStock(productIds: string[]) {
  const [live, setLive] = useState<Record<string, Live>>({});
  const key = productIds.join(",");

  const sync = useCallback(() => {
    if (!key) return;
    unwrap(api.GET("/api/catalog/live", { params: { query: { ids: key } } })).then(
      (rows) => setLive(Object.fromEntries(rows.map((r) => [r.productId, r]))),
      () => undefined,
    );
  }, [key]);

  // İlk yüklemede canlı stok/fiyat.
  useEffect(() => {
    if (!key) return;
    let cancelled = false;
    unwrap(api.GET("/api/catalog/live", { params: { query: { ids: key } } })).then(
      (rows) => { if (!cancelled) setLive(Object.fromEntries(rows.map((r) => [r.productId, r]))); },
      () => undefined,
    );
    return () => { cancelled = true; };
  }, [key]);

  const { status } = useHub("/hubs/stock", {
    enabled: !!key,
    onResync: sync,
    setup: (c) =>
      c.on("stock", (updates: StockUpdate[]) =>
        setLive((prev) => {
          const next = { ...prev };
          for (const u of updates) {
            const p = next[u.productId];
            if (!p) continue;
            next[u.productId] = { ...p, variants: p.variants.map((v) => (v.id === u.variantId ? { ...v, stock: u.stock } : v)) };
          }
          return next;
        }),
      ),
    onConnected: (c) => c.invoke("Watch", key.split(",")).catch(() => undefined),
  });

  return { live, status, sync };
}

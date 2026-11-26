"use client";

import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { useEffect, useRef, useState } from "react";
import { refreshAccessToken, tokenStore } from "./api";

export type StockUpdate = { variantId: string; productId: string; stock: number };
export type ConnectionStatus = "baglaniyor" | "bagli" | "yeniden-baglaniyor" | "kopuk";

/** Kopan bağlantı: 0, 2, 5, 10 sn, sonra 30 sn'de bir sonsuza dek dener. */
const retryPolicy = {
  nextRetryDelayInMilliseconds: (ctx: { previousRetryCount: number }) => [0, 2000, 5000, 10000][ctx.previousRetryCount] ?? 30000,
};

function build(url: string, withAuth: boolean) {
  return new HubConnectionBuilder()
    .withUrl(url, withAuth ? { accessTokenFactory: async () => tokenStore.get() ?? (await refreshAccessToken()) ?? "" } : {})
    .withAutomaticReconnect(retryPolicy)
    .configureLogging(LogLevel.Warning)
    .build();
}

/**
 * Bir hub bağlantısını yönetir: durumu izler, yeniden bağlanınca `onResync` çağırarak
 * kopukluk sırasında kaçırılan veriyi eşitlemeyi sağlar.
 */
export function useHub(
  url: string,
  opts: { withAuth?: boolean; enabled?: boolean; onResync?: () => void; setup: (c: HubConnection) => void; onConnected?: (c: HubConnection) => void },
) {
  const [status, setStatus] = useState<ConnectionStatus>("baglaniyor");
  const ref = useRef<HubConnection | null>(null);
  const optsRef = useRef(opts);
  useEffect(() => { optsRef.current = opts; });
  const enabled = opts.enabled ?? true;

  useEffect(() => {
    if (!enabled) return;
    const c = build(url, !!opts.withAuth);
    ref.current = c;
    optsRef.current.setup(c);
    c.onreconnecting(() => setStatus("yeniden-baglaniyor"));
    c.onreconnected(() => {
      setStatus("bagli");
      optsRef.current.onConnected?.(c);
      optsRef.current.onResync?.();
    });
    c.onclose(() => setStatus("kopuk"));

    let stopped = false;
    let timer: ReturnType<typeof setTimeout>;
    const start = async (attempt = 0) => {
      try {
        await c.start();
        if (stopped) return;
        setStatus("bagli");
        optsRef.current.onConnected?.(c);
        if (attempt > 0) optsRef.current.onResync?.();
      } catch {
        if (stopped) return;
        setStatus("kopuk");
        timer = setTimeout(() => start(attempt + 1), Math.min(30000, 2000 * (attempt + 1)));
      }
    };
    start();

    // Sekme tekrar görünür olunca kopuksa hemen dene ve veriyi eşitle.
    const onVisible = () => {
      if (document.visibilityState === "visible" && c.state === HubConnectionState.Disconnected) start(1);
    };
    document.addEventListener("visibilitychange", onVisible);
    return () => {
      stopped = true;
      clearTimeout(timer);
      document.removeEventListener("visibilitychange", onVisible);
      c.stop();
    };
  }, [url, enabled, opts.withAuth]);

  return { status, connection: ref };
}

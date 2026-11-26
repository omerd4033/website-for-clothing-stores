"use client";

import { createContext, useCallback, useContext, useEffect, useEffectEvent, useRef, useState } from "react";
import type { HubConnection } from "@microsoft/signalr";
import { useHub, type ConnectionStatus, type StockUpdate } from "@/lib/realtime";

type NewOrder = { id: string; number: string; total: number; customer: string; createdAt: string };

type AdminRealtime = {
  status: ConnectionStatus;
  newOrders: number;
  clearNewOrders: () => void;
  lastOrder: NewOrder | null;
  /** Kasa ve stok ekranları stok değişikliklerine abone olur. */
  onStock: (fn: (u: StockUpdate[]) => void) => () => void;
  /** Bağlantı geri gelince ekranlar verilerini yeniden çeker. */
  onResync: (fn: () => void) => () => void;
  onOrderChanged: (fn: () => void) => () => void;
};

const Ctx = createContext<AdminRealtime | null>(null);

/** Kısa, rahatsız etmeyen iki tonlu bildirim sesi (dosya gerekmez). */
function chime() {
  try {
    const ac = new AudioContext();
    [880, 1320].forEach((f, i) => {
      const o = ac.createOscillator();
      const g = ac.createGain();
      o.frequency.value = f;
      o.type = "sine";
      g.gain.setValueAtTime(0.0001, ac.currentTime + i * 0.18);
      g.gain.exponentialRampToValueAtTime(0.15, ac.currentTime + i * 0.18 + 0.02);
      g.gain.exponentialRampToValueAtTime(0.0001, ac.currentTime + i * 0.18 + 0.35);
      o.connect(g).connect(ac.destination);
      o.start(ac.currentTime + i * 0.18);
      o.stop(ac.currentTime + i * 0.18 + 0.4);
    });
  } catch { /* ses izni yoksa sessiz geç */ }
}

export function AdminRealtimeProvider({ children }: { children: React.ReactNode }) {
  const [newOrders, setNewOrders] = useState(0);
  const [lastOrder, setLastOrder] = useState<NewOrder | null>(null);
  const stockSubs = useRef(new Set<(u: StockUpdate[]) => void>());
  const resyncSubs = useRef(new Set<() => void>());
  const orderSubs = useRef(new Set<() => void>());

  const setup = useCallback((c: HubConnection) => {
    c.on("stock", (u: StockUpdate[]) => stockSubs.current.forEach((f) => f(u)));
    c.on("order", (o: NewOrder) => {
      setNewOrders((n) => n + 1);
      setLastOrder(o);
      chime();
      orderSubs.current.forEach((f) => f());
    });
    c.on("orderChanged", () => orderSubs.current.forEach((f) => f()));
  }, []);

  const { status } = useHub("/hubs/admin", {
    withAuth: true,
    setup,
    onResync: () => resyncSubs.current.forEach((f) => f()),
  });

  // Sekme başlığında rozet
  useEffect(() => {
    const base = "Yönetim · Atölye";
    document.title = newOrders > 0 ? `(${newOrders}) ${base}` : base;
  }, [newOrders]);

  const onStock = useCallback((fn: (u: StockUpdate[]) => void) => { stockSubs.current.add(fn); return () => { stockSubs.current.delete(fn); }; }, []);
  const onResync = useCallback((fn: () => void) => { resyncSubs.current.add(fn); return () => { resyncSubs.current.delete(fn); }; }, []);
  const onOrderChanged = useCallback((fn: () => void) => { orderSubs.current.add(fn); return () => { orderSubs.current.delete(fn); }; }, []);
  const clearNewOrders = useCallback(() => setNewOrders(0), []);

  return (
    <Ctx.Provider value={{ status, newOrders, lastOrder, clearNewOrders, onStock, onResync, onOrderChanged }}>
      {children}
    </Ctx.Provider>
  );
}

export function useAdmin() {
  const c = useContext(Ctx);
  if (!c) throw new Error("AdminRealtimeProvider eksik");
  return c;
}

/** Bir ekranın, bağlantı yeniden kurulunca ve (isteğe bağlı) stok/sipariş değişince yeniden yüklenmesi. */
export function useAutoReload(load: () => void, opts: { stock?: boolean; orders?: boolean } = {}) {
  const { onResync, onStock, onOrderChanged } = useAdmin();
  const run = useEffectEvent(() => load());
  useEffect(() => {
    const offs = [onResync(() => run())];
    if (opts.stock) offs.push(onStock(() => run()));
    if (opts.orders) offs.push(onOrderChanged(() => run()));
    return () => offs.forEach((o) => o());
  }, [onResync, onStock, onOrderChanged, opts.stock, opts.orders]);
}

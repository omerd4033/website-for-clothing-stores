"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import { api, unwrap, type Schemas } from "./api";
import { useAuth } from "./auth";

export type Cart = Schemas["CartDto"];

type CartState = {
  cart: Cart | null;
  count: number;
  open: boolean;
  setOpen: (v: boolean) => void;
  add: (variantId: string, quantity?: number) => Promise<void>;
  update: (itemId: string, quantity: number) => Promise<void>;
  remove: (itemId: string) => Promise<void>;
  applyCoupon: (code: string) => Promise<void>;
  removeCoupon: () => Promise<void>;
  reload: () => Promise<void>;
  /** Girişten sonra misafir sepetini hesaba aktarır. */
  merge: () => Promise<void>;
};

const CartContext = createContext<CartState | null>(null);

export function CartProvider({ children }: { children: React.ReactNode }) {
  const [cart, setCart] = useState<Cart | null>(null);
  const [open, setOpen] = useState(false);
  const { loading, user } = useAuth();
  const userId = user?.id;

  const reload = useCallback(async () => {
    setCart(await unwrap(api.GET("/api/cart")));
  }, []);

  // Oturum durumu netleşince ve kullanıcı değiştikçe (giriş/çıkış) doğru sepeti yükle.
  useEffect(() => {
    if (loading) return;
    let cancelled = false;
    unwrap(api.GET("/api/cart")).then((c) => { if (!cancelled) setCart(c); }, () => undefined);
    return () => { cancelled = true; };
  }, [loading, userId]);

  const add = useCallback(async (variantId: string, quantity = 1) => {
    setCart(await unwrap(api.POST("/api/cart/items", { body: { variantId, quantity } })));
    setOpen(true);
  }, []);

  const update = useCallback(async (itemId: string, quantity: number) => {
    setCart(await unwrap(api.PUT("/api/cart/items/{itemId}", { params: { path: { itemId } }, body: { quantity } })));
  }, []);

  const remove = useCallback(async (itemId: string) => {
    setCart(await unwrap(api.DELETE("/api/cart/items/{itemId}", { params: { path: { itemId } } })));
  }, []);

  const applyCoupon = useCallback(async (code: string) => {
    setCart(await unwrap(api.POST("/api/cart/coupon", { body: { code } })));
  }, []);

  const removeCoupon = useCallback(async () => {
    setCart(await unwrap(api.DELETE("/api/cart/coupon")));
  }, []);

  const merge = useCallback(async () => {
    setCart(await unwrap(api.POST("/api/cart/merge")));
  }, []);

  const value = useMemo(
    () => ({ cart, count: cart?.itemCount ?? 0, open, setOpen, add, update, remove, applyCoupon, removeCoupon, reload, merge }),
    [cart, open, add, update, remove, applyCoupon, removeCoupon, reload, merge],
  );
  return <CartContext.Provider value={value}>{children}</CartContext.Provider>;
}

export function useCart() {
  const ctx = useContext(CartContext);
  if (!ctx) throw new Error("CartProvider eksik");
  return ctx;
}

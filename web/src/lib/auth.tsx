"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import { api, refreshAccessToken, setSessionListener, tokenStore, unwrap, type Schemas } from "./api";

export type Me = Schemas["MeDto"];
type AuthState = {
  user: Me | null;
  /** İlk açılışta oturum geri yükleniyor mu? */
  loading: boolean;
  login: (email: string, password: string) => Promise<Me>;
  register: (email: string, password: string, fullName: string) => Promise<Me>;
  logout: () => Promise<void>;
  setUser: (u: Me) => void;
  isStaff: boolean;
  isAdmin: boolean;
};

const AuthContext = createContext<AuthState | null>(null);

/** Misafir sepetini hesaba aktar (çerezdeki cart_id). Hata girişi engellemez. */
const mergeGuestCart = () => api.POST("/api/cart/merge").catch(() => undefined);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    setSessionListener((a) => setUser(a.user));
    // Sayfa yenilendiğinde httpOnly çerezdeki refresh token ile oturumu sessizce geri yükle.
    refreshAccessToken().finally(() => setLoading(false));
    const unsubscribe = tokenStore.subscribe((t) => {
      if (!t) setUser(null);
    });
    return () => {
      unsubscribe();
    };
  }, []);

  const login = useCallback(
    async (email: string, password: string) => {
      const res = await unwrap(api.POST("/api/auth/login", { body: { email, password } }));
      tokenStore.set(res.accessToken);
      await mergeGuestCart(); // kullanıcı ayarlanmadan önce: sepet yeniden yüklendiğinde birleşmiş hali gelir
      setUser(res.user);
      return res.user;
    },
    [],
  );

  const register = useCallback(
    async (email: string, password: string, fullName: string) => {
      const res = await unwrap(api.POST("/api/auth/register", { body: { email, password, fullName } }));
      tokenStore.set(res.accessToken);
      await mergeGuestCart();
      setUser(res.user);
      return res.user;
    },
    [],
  );

  const logout = useCallback(async () => {
    await api.POST("/api/auth/logout").catch(() => undefined);
    tokenStore.set(null);
    setUser(null);
  }, []);

  const value = useMemo<AuthState>(() => {
    const roles = user?.roles ?? [];
    return {
      user, loading, login, register, logout, setUser,
      isAdmin: roles.includes("Yonetici"),
      isStaff: roles.includes("Yonetici") || roles.includes("Kasiyer"),
    };
  }, [user, loading, login, register, logout]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("AuthProvider eksik");
  return ctx;
}

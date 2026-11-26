import createClient from "openapi-fetch";
import type { components, paths } from "./api-types";

export type Schemas = components["schemas"];

/** ASP.NET ProblemDetails yanıtı. */
export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public errors?: Record<string, string[]>,
  ) {
    super(message);
  }
  /** Form alanı için ilk hata mesajı. */
  field(name: string) {
    return this.errors?.[name]?.[0];
  }
}

// ------------------------------------------------------------------ token yönetimi (yalnızca bellek)
// Access token bellekte tutulur (XSS ile localStorage'dan çalınamaz); refresh token httpOnly çerezde.
let accessToken: string | null = null;
let refreshing: Promise<string | null> | null = null;
const listeners = new Set<(token: string | null) => void>();

export const tokenStore = {
  get: () => accessToken,
  set(t: string | null) {
    accessToken = t;
    listeners.forEach((l) => l(t));
  },
  subscribe(l: (t: string | null) => void) {
    listeners.add(l);
    return () => listeners.delete(l);
  },
};

export type AuthResponse = Schemas["AuthResponse"];

/** Aynı anda gelen 401'ler tek bir yenileme isteğini paylaşır. */
export function refreshAccessToken(): Promise<string | null> {
  refreshing ??= fetch("/api/auth/refresh", { method: "POST", credentials: "include" })
    .then(async (r) => {
      if (!r.ok) {
        tokenStore.set(null);
        return null;
      }
      const data = (await r.json()) as AuthResponse;
      tokenStore.set(data.accessToken);
      onSessionRefreshed?.(data);
      return data.accessToken;
    })
    .catch(() => null)
    .finally(() => {
      refreshing = null;
    });
  return refreshing;
}

let onSessionRefreshed: ((a: AuthResponse) => void) | undefined;
export function setSessionListener(fn: (a: AuthResponse) => void) {
  onSessionRefreshed = fn;
}

async function authFetch(input: Request): Promise<Response> {
  const retry = input.clone();
  if (accessToken) input.headers.set("Authorization", `Bearer ${accessToken}`);
  const res = await fetch(input, { credentials: "include" });
  if (res.status !== 401 || input.url.includes("/api/auth/")) return res;
  const token = await refreshAccessToken();
  if (!token) return res;
  retry.headers.set("Authorization", `Bearer ${token}`);
  return fetch(retry, { credentials: "include" });
}

/** Tarayıcı tarafı tipli istemci. */
export const api = createClient<paths>({ baseUrl: "", fetch: authFetch });

/** openapi-fetch sonucunu açar; hata varsa ApiError fırlatır. */
export async function unwrap<T>(p: Promise<{ data?: T; error?: unknown; response: Response }>): Promise<T> {
  const { data, error, response } = await p;
  if (response.ok) return data as T;
  const pd = (error ?? {}) as { title?: string; errors?: Record<string, string[]> };
  const fallback =
    response.status === 401 ? "Giriş yapmanız gerekiyor."
    : response.status === 403 ? "Bu işlem için yetkiniz yok."
    : response.status === 429 ? "Çok fazla deneme yaptınız. Lütfen biraz bekleyin."
    : "Bir sorun oluştu. Lütfen tekrar deneyin.";
  throw new ApiError(response.status, pd.title ?? fallback, pd.errors);
}

export function errorMessage(e: unknown): string {
  if (e instanceof ApiError) return e.message;
  if (e instanceof TypeError) return "Sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edin.";
  return "Bir sorun oluştu. Lütfen tekrar deneyin.";
}

/** Dosya indirme (CSV) – yetkili istek. */
export async function download(url: string, filename: string) {
  const res = await authFetch(new Request(url));
  if (!res.ok) throw new ApiError(res.status, "Dosya indirilemedi.");
  const blob = await res.blob();
  const a = document.createElement("a");
  a.href = URL.createObjectURL(blob);
  a.download = filename;
  a.click();
  URL.revokeObjectURL(a.href);
}

/** Çok parçalı yükleme (görsel) – openapi-fetch yerine düz fetch. */
export async function upload<T>(url: string, form: FormData): Promise<T> {
  const res = await authFetch(new Request(url, { method: "POST", body: form }));
  if (!res.ok) {
    const pd = await res.json().catch(() => ({}));
    throw new ApiError(res.status, pd.title ?? "Yükleme başarısız.");
  }
  return res.json();
}

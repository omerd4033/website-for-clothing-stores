"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { errorMessage } from "@/lib/api";
import { todayLocal } from "@/lib/format";

/** Veri yükleme: hata durumu + yeniden yükleme. Bağımlılık değişince yeniden çeker; eski yanıtlar yok sayılır. */
export function useLoad<T>(fn: () => Promise<T>, deps: unknown[]) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const fnRef = useRef(fn);
  const seq = useRef(0);
  useEffect(() => { fnRef.current = fn; });

  const reload = useCallback(() => {
    const my = ++seq.current;
    return fnRef.current().then(
      (d) => { if (my === seq.current) { setData(d); setError(null); } },
      (e) => { if (my === seq.current) setError(errorMessage(e)); },
    );
  }, []);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { reload(); }, deps);
  return { data, error, reload, setData };
}

export function Pager({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  if (pages <= 1) return <p className="text-[12px] text-ink-faint px-5 md:px-8 py-3">{total} kayıt</p>;
  return (
    <div className="flex items-center justify-between px-5 md:px-8 py-3 text-[12.5px] text-ink-soft">
      <span>{total} kayıt · sayfa {page}/{pages}</span>
      <div className="flex gap-2">
        <button className="btn-outline btn-sm" disabled={page <= 1} onClick={() => onPage(page - 1)}>Önceki</button>
        <button className="btn-outline btn-sm" disabled={page >= pages} onClick={() => onPage(page + 1)}>Sonraki</button>
      </div>
    </div>
  );
}

export function DateRange({ from, to, onChange }: { from: string; to: string; onChange: (from: string, to: string) => void }) {
  const presets: [string, number][] = [["Bugün", 0], ["7 gün", 6], ["30 gün", 29], ["90 gün", 89]];
  return (
    <div className="flex flex-wrap items-center gap-2 text-[12.5px]">
      {presets.map(([label, d]) => (
        <button key={label} className="btn-outline btn-sm" onClick={() => onChange(todayLocal(-d), todayLocal())}>{label}</button>
      ))}
      <input type="date" value={from} onChange={(e) => onChange(e.target.value, to)} className="field !h-9 !w-auto !text-[13px]" aria-label="Başlangıç" />
      <span className="text-ink-faint">–</span>
      <input type="date" value={to} onChange={(e) => onChange(from, e.target.value)} className="field !h-9 !w-auto !text-[13px]" aria-label="Bitiş" />
    </div>
  );
}

export function ErrorNote({ error }: { error: string | null }) {
  return error ? <p className="notice-error mx-5 md:mx-8 mt-4">{error}</p> : null;
}

export function Stat({ label, value, note }: { label: string; value: string; note?: string }) {
  return (
    <div className="border-t border-ink pt-3">
      <p className="text-[11px] tracking-[0.1em] uppercase text-ink-soft">{label}</p>
      <p className="font-serif text-[30px] leading-tight tabular-nums mt-1">{value}</p>
      {note && <p className="text-[12px] text-ink-faint mt-0.5">{note}</p>}
    </div>
  );
}

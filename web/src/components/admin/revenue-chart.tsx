"use client";

import { useState } from "react";
import type { Schemas } from "@/lib/api";
import { tlExact } from "@/lib/format";

/*
  Mağaza / online ciro – yığılmış çubuk. Renkler doğrulama betiğiyle test edildi
  (açık zeminde kroma, renk körlüğü ayrımı geçer). Açık ton düşük kontrastlı olduğundan
  lejant her zaman görünür ve aynı veri altta tablo olarak da verilir.
*/
const STORE = "#5e6e22";
const ONLINE = "#a6b55a";

type Row = Schemas["PeriodRow"];

export function RevenueChart({ rows, height = 220 }: { rows: Row[]; height?: number }) {
  const [hover, setHover] = useState<number | null>(null);
  const max = Math.max(1, ...rows.map((r) => r.storeRevenue + r.onlineRevenue));
  const nice = niceMax(max);
  const W = 100 / Math.max(rows.length, 1); // yüzde genişlik
  const ticks = [0, 0.5, 1].map((t) => t * nice);
  const labelEvery = Math.ceil(rows.length / 10);

  return (
    <figure className="relative">
      <div className="flex gap-5 text-[12px] text-ink-soft mb-3" aria-hidden>
        <span className="flex items-center gap-1.5"><span className="size-2.5 rounded-[2px]" style={{ background: STORE }} />Mağaza</span>
        <span className="flex items-center gap-1.5"><span className="size-2.5 rounded-[2px]" style={{ background: ONLINE }} />Online</span>
      </div>
      <div className="grid grid-cols-[64px_1fr] gap-2">
        <div className="relative text-[11px] text-ink-faint tabular-nums" style={{ height }}>
          {ticks.map((t) => (
            <span key={t} className="absolute right-0 -translate-y-1/2" style={{ top: `${(1 - t / nice) * 100}%` }}>{compact(t)}</span>
          ))}
        </div>
        <div className="relative" style={{ height }} onMouseLeave={() => setHover(null)}>
          {ticks.map((t) => (
            <div key={t} className="absolute inset-x-0 border-t border-line" style={{ top: `${(1 - t / nice) * 100}%` }} />
          ))}
          <svg className="absolute inset-0 size-full overflow-visible" preserveAspectRatio="none" viewBox={`0 0 100 ${height}`} role="img"
            aria-label="Günlük ciro, mağaza ve online">
            {rows.map((r, i) => {
              const sH = (r.storeRevenue / nice) * height;
              const oH = (r.onlineRevenue / nice) * height;
              const x = i * W + W * 0.18;
              const w = W * 0.64;
              const gap = sH > 0 && oH > 0 ? 2 : 0; // segmentler arası 2px zemin boşluğu
              return (
                <g key={i} opacity={hover == null || hover === i ? 1 : 0.45}>
                  {sH > 0 && <rect x={x} y={height - sH} width={w} height={sH} fill={STORE} />}
                  {oH > 0 && <rect x={x} y={height - sH - oH - gap} width={w} height={Math.max(oH, 0)} fill={ONLINE} />}
                </g>
              );
            })}
          </svg>
          {/* Tıklama/hover hedefleri çubuktan geniş: tüm sütun */}
          <div className="absolute inset-0 flex">
            {rows.map((r, i) => (
              <div key={i} className="flex-1 h-full" onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} tabIndex={0}
                aria-label={`${r.label}: mağaza ${tlExact(r.storeRevenue)}, online ${tlExact(r.onlineRevenue)}`} />
            ))}
          </div>
          {hover != null && rows[hover] && (
            <div className="pointer-events-none absolute z-10 bg-paper border border-line-strong px-3 py-2 text-[12px] whitespace-nowrap shadow-[0_1px_2px_rgba(0,0,0,0.06)]"
              style={{ left: `min(calc(${(hover + 0.5) * W}% + 8px), calc(100% - 180px))`, top: 0 }}>
              <p className="text-ink mb-1">{rows[hover].label}</p>
              <p className="flex justify-between gap-6"><span className="flex items-center gap-1.5"><span className="size-2 rounded-[2px]" style={{ background: STORE }} />Mağaza</span><span className="tabular-nums">{tlExact(rows[hover].storeRevenue)}</span></p>
              <p className="flex justify-between gap-6"><span className="flex items-center gap-1.5"><span className="size-2 rounded-[2px]" style={{ background: ONLINE }} />Online</span><span className="tabular-nums">{tlExact(rows[hover].onlineRevenue)}</span></p>
              <p className="flex justify-between gap-6 border-t border-line mt-1 pt-1"><span>Toplam</span><span className="tabular-nums">{tlExact(rows[hover].revenue)}</span></p>
            </div>
          )}
        </div>
        <div />
        <div className="flex text-[10.5px] text-ink-faint">
          {rows.map((r, i) => (
            <span key={i} className="flex-1 text-center truncate">{i % labelEvery === 0 ? r.label.split(" ").slice(0, 2).join(" ") : ""}</span>
          ))}
        </div>
      </div>
    </figure>
  );
}

function niceMax(v: number) {
  const p = Math.pow(10, Math.floor(Math.log10(v)));
  const n = v / p;
  return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * p;
}

function compact(n: number) {
  if (n >= 1_000_000) return `${(n / 1_000_000).toLocaleString("tr-TR", { maximumFractionDigits: 1 })} mn ₺`;
  if (n >= 1000) return `${(n / 1000).toLocaleString("tr-TR", { maximumFractionDigits: 1 })} b ₺`;
  return `${n} ₺`;
}

"use client";

import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { BarcodeSvg } from "@/components/admin/barcode";
import { PageHead } from "@/components/admin/shell";
import { ErrorNote, useLoad } from "@/components/admin/ui";
import { api, unwrap } from "@/lib/api";
import { tl } from "@/lib/format";

function Labels() {
  const ids = (useSearchParams().get("ids") ?? "").split(",").filter(Boolean);
  const [copies, setCopies] = useState(1);
  const data = useLoad(() => unwrap(api.POST("/api/admin/products/labels", { body: { variantIds: ids } })), [ids.join(",")]);

  return (
    <>
      <PageHead title="Etiket yazdır">
        <label className="text-[12.5px] flex items-center gap-2">Her birinden
          <input type="number" min={1} max={50} value={copies} onChange={(e) => setCopies(Math.max(1, +e.target.value))} className="field !h-9 !w-16" /> adet
        </label>
        <button className="btn-primary btn-sm" onClick={() => window.print()}>Yazdır</button>
      </PageHead>
      <ErrorNote error={data.error} />
      {/* 50 × 30 mm etiket; A4'e ızgara olarak da basılabilir */}
      <style>{`@media print { @page { margin: 6mm; } .label-grid { gap: 0 !important; } }`}</style>
      <div className="label-grid p-5 md:p-8 flex flex-wrap gap-3">
        {data.data?.flatMap((l) => Array.from({ length: copies }, (_, i) => (
          <div key={`${l.barcode}-${i}`} className="w-[50mm] h-[30mm] border border-line print:border-black/20 px-2 py-1.5 flex flex-col justify-between bg-white text-black break-inside-avoid">
            <div className="flex justify-between text-[8.5pt] leading-tight">
              <span className="truncate pr-1">{l.productName}</span>
              <b className="whitespace-nowrap">{tl(l.price)}</b>
            </div>
            <div className="text-[7.5pt]">{l.color} · {l.size}</div>
            <div className="flex justify-center"><BarcodeSvg value={l.barcode} height={26} width={1.15} /></div>
          </div>
        )))}
      </div>
    </>
  );
}

export default function LabelsPage() {
  return <Suspense><Labels /></Suspense>;
}

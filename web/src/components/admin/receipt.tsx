"use client";

import type { Schemas } from "@/lib/api";
import { fmtDateTime, tlExact } from "@/lib/format";
import { BarcodeSvg } from "./barcode";

/** 80 mm termal yazıcıya uygun fiş. Yazdırırken sayfadaki diğer her şey gizlenir. */
export function Receipt({ sale }: { sale: Schemas["SaleDto"] }) {
  const r = sale.receipt;
  return (
    <div id="receipt" className="w-[72mm] mx-auto bg-white text-black font-mono text-[11px] leading-snug p-3">
      <div className="text-center mb-2">
        <p className="font-serif text-[18px] font-normal">{r.storeName}</p>
        {r.address && <p>{r.address}</p>}
        {r.phone && <p>Tel: {r.phone}</p>}
      </div>
      <p className="border-t border-dashed border-black pt-1">Fiş No: {sale.number}</p>
      <p>{fmtDateTime(sale.createdAt)}</p>
      {sale.cashier && <p>Kasiyer: {sale.cashier}</p>}
      <table className="w-full my-2 border-t border-dashed border-black">
        <tbody>
          {sale.lines.map((l) => (
            <tr key={l.id} className="align-top">
              <td className="py-0.5">
                {l.productName}<br />
                <span className="text-[10px]">{l.color}/{l.size} {l.quantity} x {tlExact(l.unitPrice)}</span>
                {l.returnedQuantity > 0 && <span className="text-[10px]"> (iade: {l.returnedQuantity})</span>}
              </td>
              <td className="text-right whitespace-nowrap py-0.5">{tlExact(l.unitPrice * l.quantity)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="border-t border-dashed border-black pt-1 space-y-0.5">
        <p className="flex justify-between"><span>Ara toplam</span><span>{tlExact(sale.subtotal)}</span></p>
        {sale.discount > 0 && <p className="flex justify-between"><span>İndirim</span><span>-{tlExact(sale.discount)}</span></p>}
        <p className="flex justify-between font-bold text-[13px]"><span>TOPLAM</span><span>{tlExact(sale.total)}</span></p>
        <p className="flex justify-between"><span>{sale.paymentMethodText}</span><span>{tlExact(sale.cashReceived ?? sale.total)}</span></p>
        {sale.change != null && sale.change > 0 && <p className="flex justify-between"><span>Para üstü</span><span>{tlExact(sale.change)}</span></p>}
        {sale.returns.map((x) => (
          <p key={x.id} className="flex justify-between"><span>İade ({fmtDateTime(x.createdAt)})</span><span>-{tlExact(x.refundAmount)}</span></p>
        ))}
      </div>
      <p className="text-[10px] mt-2">Fiyatlara KDV dahildir. Bu belge bilgi fişidir; mali belge yerine geçmez.</p>
      <div className="flex justify-center my-2"><BarcodeSvg value={sale.number} height={30} width={1.2} /></div>
      <p className="text-center text-[10px]">{r.footer}</p>
    </div>
  );
}

/** Yalnızca fişi yazdırır. */
export function printReceipt() {
  const style = document.createElement("style");
  style.textContent = `@media print { body * { visibility: hidden !important; } #receipt, #receipt * { visibility: visible !important; } #receipt { position: absolute; left: 0; top: 0; } @page { size: 80mm auto; margin: 0; } }`;
  document.head.appendChild(style);
  window.print();
  setTimeout(() => style.remove(), 500);
}

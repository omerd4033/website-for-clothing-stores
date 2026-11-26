"use client";

import { useEffect, useEffectEvent, useRef, useState } from "react";

/**
 * USB/Bluetooth barkod okuyucular klavye gibi davranır: karakterleri çok hızlı (< 35 ms arayla)
 * yazar ve Enter ile bitirir. Bu kanca, sayfa genelinde bu deseni yakalar; kullanıcı bir form
 * alanına yazarken (yavaş tuşlama) devreye girmez. Barkod alanına odaklı olmak gerekmez.
 */
export function useBarcodeScanner(onScan: (code: string) => void, enabled = true) {
  const buf = useRef("");
  const last = useRef(0);
  const emit = useEffectEvent((code: string) => onScan(code));

  useEffect(() => {
    if (!enabled) return;
    const handler = (e: KeyboardEvent) => {
      const now = performance.now();
      const gap = now - last.current;
      last.current = now;
      const target = e.target as HTMLElement | null;
      const inScanField = target?.dataset?.scan === "true";
      const inOtherField = !inScanField && !!target && ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName);

      if (e.key === "Enter") {
        const code = buf.current;
        buf.current = "";
        // En az 6 hane ve hızlı yazılmışsa okuyucudan gelmiştir.
        if (code.length >= 6 && (gap < 80 || inScanField) && !inOtherField) {
          e.preventDefault();
          emit(code);
        }
        return;
      }
      if (e.key.length !== 1) return;
      if (gap > 80) buf.current = ""; // yavaş tuşlama: insan, sıfırla
      buf.current += e.key;
    };
    window.addEventListener("keydown", handler, true);
    return () => window.removeEventListener("keydown", handler, true);
  }, [enabled]);
}

type Detector = { detect: (src: CanvasImageSource) => Promise<{ rawValue: string }[]> };

/**
 * Kamera ile okuma. Destekleyen tarayıcılarda (Chrome/Android) yerleşik BarcodeDetector,
 * desteklemeyenlerde (iOS Safari, Firefox) ZXing kullanılır.
 */
export function CameraScanner({ onScan, onClose }: { onScan: (code: string) => void; onClose: () => void }) {
  const video = useRef<HTMLVideoElement>(null);
  const [error, setError] = useState<string | null>(null);
  const [engine, setEngine] = useState<string>("");
  const onCode = useEffectEvent((code: string) => onScan(code));

  useEffect(() => {
    let stop = false;
    let stream: MediaStream | null = null;
    let zxingControls: { stop: () => void } | null = null;
    let lastCode = "";
    let lastAt = 0;
    const emit = (code: string) => {
      const now = Date.now();
      if (code === lastCode && now - lastAt < 2000) return; // aynı ürünü art arda iki kez sayma
      lastCode = code; lastAt = now;
      navigator.vibrate?.(60);
      onCode(code);
    };

    (async () => {
      try {
        const W = window as unknown as { BarcodeDetector?: new (o: { formats: string[] }) => Detector };
        if (W.BarcodeDetector) {
          setEngine("BarcodeDetector");
          stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: "environment" } });
          if (!video.current) return;
          video.current.srcObject = stream;
          await video.current.play();
          const det = new W.BarcodeDetector({ formats: ["ean_13", "ean_8", "code_128", "upc_a", "upc_e"] });
          const loop = async () => {
            if (stop || !video.current) return;
            try {
              const found = await det.detect(video.current);
              if (found[0]) emit(found[0].rawValue);
            } catch { /* kare atla */ }
            setTimeout(loop, 150);
          };
          loop();
        } else {
          setEngine("ZXing");
          const { BrowserMultiFormatReader } = await import("@zxing/browser");
          const reader = new BrowserMultiFormatReader();
          zxingControls = await reader.decodeFromConstraints({ video: { facingMode: "environment" } }, video.current!, (res) => {
            if (res) emit(res.getText());
          });
        }
      } catch (e) {
        setError(e instanceof DOMException && e.name === "NotAllowedError"
          ? "Kamera izni verilmedi. Tarayıcı ayarlarından izin verin."
          : "Kamera açılamadı. Bu cihazda kamera olmayabilir; USB okuyucu veya elle giriş kullanın.");
      }
    })();

    return () => {
      stop = true;
      zxingControls?.stop();
      stream?.getTracks().forEach((t) => t.stop());
    };
  }, []);

  return (
    <div className="fixed inset-0 z-50 bg-ink/80 flex items-center justify-center p-4" role="dialog" aria-modal aria-label="Kamera ile okut">
      <div className="bg-paper w-full max-w-md">
        <div className="relative aspect-[4/3] bg-ink">
          <video ref={video} className="size-full object-cover" playsInline muted />
          <div className="absolute inset-x-10 top-1/2 -translate-y-1/2 h-24 border-2 border-paper/80" />
        </div>
        <div className="p-4 flex items-center justify-between gap-3">
          <p className="text-[12.5px] text-ink-soft">{error ?? `Barkodu çerçeveye hizalayın. (${engine || "başlatılıyor"})`}</p>
          <button className="btn-outline btn-sm" onClick={onClose}>Kapat</button>
        </div>
      </div>
    </div>
  );
}

/** EAN-13 (veya diğer) barkodu SVG olarak çizer; etiket yazdırmada kullanılır. */
export function BarcodeSvg({ value, height = 40, width = 1.4 }: { value: string; height?: number; width?: number }) {
  const ref = useRef<SVGSVGElement>(null);
  useEffect(() => {
    let cancelled = false;
    import("jsbarcode").then(({ default: JsBarcode }) => {
      if (cancelled || !ref.current) return;
      try {
        JsBarcode(ref.current, value, { format: /^\d{13}$/.test(value) ? "EAN13" : "CODE128", height, width, fontSize: 12, margin: 0, background: "transparent" });
      } catch {
        JsBarcode(ref.current, value, { format: "CODE128", height, width, fontSize: 12, margin: 0 });
      }
    });
    return () => { cancelled = true; };
  }, [value, height, width]);
  return <svg ref={ref} />;
}

// İnce çizgili, tek renk ikonlar (emoji yerine). 1.25px çizgi, 20px kutu.
type P = { className?: string };
const base = { width: 20, height: 20, viewBox: "0 0 20 20", fill: "none", stroke: "currentColor", strokeWidth: 1.25 } as const;

export const BagIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><path d="M4 6.5h12l-1 10.5H5L4 6.5Z" /><path d="M7.5 6.5V5a2.5 2.5 0 0 1 5 0v1.5" /></svg>
);
export const UserIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><circle cx="10" cy="7" r="3.2" /><path d="M3.5 17c.8-3.2 3.4-5 6.5-5s5.7 1.8 6.5 5" /></svg>
);
export const HeartIcon = ({ className, filled }: P & { filled?: boolean }) => (
  <svg {...base} className={className} fill={filled ? "currentColor" : "none"} aria-hidden>
    <path d="M10 16.5s-6.5-3.9-6.5-8.4A3.4 3.4 0 0 1 10 6.2a3.4 3.4 0 0 1 6.5 1.9c0 4.5-6.5 8.4-6.5 8.4Z" />
  </svg>
);
export const SearchIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><circle cx="8.8" cy="8.8" r="5.3" /><path d="m12.8 12.8 3.7 3.7" /></svg>
);
export const MenuIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><path d="M3 6h14M3 10h14M3 14h14" /></svg>
);
export const CloseIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><path d="m5 5 10 10M15 5 5 15" /></svg>
);
export const ChevronIcon = ({ className }: P) => (
  <svg {...base} className={className} aria-hidden><path d="m7.5 4.5 5.5 5.5-5.5 5.5" /></svg>
);

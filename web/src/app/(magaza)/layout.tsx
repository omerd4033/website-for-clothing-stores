import { CartDrawer } from "@/components/store/cart-drawer";
import { SiteFooter } from "@/components/store/footer";
import { SiteHeader } from "@/components/store/header";

export default function StoreLayout({ children }: LayoutProps<"/">) {
  return (
    <>
      <SiteHeader />
      <main className="flex-1">{children}</main>
      <SiteFooter />
      <CartDrawer />
    </>
  );
}

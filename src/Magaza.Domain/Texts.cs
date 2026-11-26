namespace Magaza.Domain;

public static class Texts
{
    public static string Of(OrderStatus s) => s switch
    {
        OrderStatus.OdemeBekleniyor => "Ödeme bekleniyor",
        OrderStatus.Hazirlaniyor => "Hazırlanıyor",
        OrderStatus.Kargoda => "Kargoda",
        OrderStatus.TeslimEdildi => "Teslim edildi",
        OrderStatus.IptalEdildi => "İptal edildi",
        OrderStatus.IadeEdildi => "İade edildi",
        _ => s.ToString(),
    };

    public static string Of(OnlinePaymentMethod m) => m switch
    {
        OnlinePaymentMethod.KapidaOdeme => "Kapıda ödeme",
        OnlinePaymentMethod.Havale => "Havale / EFT",
        _ => m.ToString(),
    };

    public static string Of(PosPaymentMethod m) => m switch
    {
        PosPaymentMethod.Nakit => "Nakit",
        PosPaymentMethod.Kart => "Kart",
        PosPaymentMethod.Havale => "Havale",
        _ => m.ToString(),
    };

    public static string Of(StockMovementType t) => t switch
    {
        StockMovementType.MalKabul => "Mal kabul",
        StockMovementType.MagazaSatis => "Mağaza satışı",
        StockMovementType.MagazaIade => "Mağaza iadesi",
        StockMovementType.OnlineSiparis => "Online sipariş",
        StockMovementType.OnlineIptal => "Online iptal",
        StockMovementType.OnlineIade => "Online iade",
        StockMovementType.Sayim => "Sayım",
        StockMovementType.Duzeltme => "Düzeltme",
        _ => t.ToString(),
    };
}

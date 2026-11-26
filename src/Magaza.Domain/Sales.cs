namespace Magaza.Domain;

public enum CouponType { Yuzde = 1, Tutar = 2 }

public class Coupon : Entity, IAuditable
{
    public required string Code { get; set; }
    public CouponType Type { get; set; }
    public decimal Value { get; set; }
    public decimal MinOrderTotal { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public int? UsageLimit { get; set; }
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Kupon uygulanamıyorsa nedenini döner, uygulanabiliyorsa null.</summary>
    public string? Validate(decimal subtotal, DateTime now)
    {
        if (!IsActive) return "Kupon geçerli değil.";
        if (StartsAt is { } s && now < s) return "Kupon henüz başlamadı.";
        if (EndsAt is { } e && now > e) return "Kuponun süresi doldu.";
        if (UsageLimit is { } l && UsedCount >= l) return "Kupon kullanım limiti doldu.";
        if (subtotal < MinOrderTotal) return $"Bu kupon {MinOrderTotal:N2} ₺ ve üzeri alışverişte geçerli.";
        return null;
    }

    public decimal DiscountFor(decimal subtotal) => Money.Round(Type switch
    {
        CouponType.Yuzde => Math.Min(subtotal, subtotal * Value / 100m),
        CouponType.Tutar => Math.Min(subtotal, Value),
        _ => 0m,
    });
}

public class Cart : Entity
{
    public Guid? UserId { get; set; }
    public string? CouponCode { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<CartItem> Items { get; set; } = [];
}

public class CartItem : Entity
{
    public Guid CartId { get; set; }
    public Guid VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public int Quantity { get; set; }
}

public class Address : Entity
{
    public Guid UserId { get; set; }
    public required string Title { get; set; }
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public required string City { get; set; }
    public required string District { get; set; }
    public required string Line { get; set; }
    public string? PostalCode { get; set; }
}

/// <summary>Siparişe kopyalanan adres – sonradan adres değişse de sipariş etkilenmez.</summary>
public class AddressSnapshot
{
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public required string City { get; set; }
    public required string District { get; set; }
    public required string Line { get; set; }
    public string? PostalCode { get; set; }
}

public enum OrderStatus
{
    OdemeBekleniyor = 1,
    Hazirlaniyor = 2,
    Kargoda = 3,
    TeslimEdildi = 4,
    IptalEdildi = 5,
    IadeEdildi = 6,
}

public enum OnlinePaymentMethod { KapidaOdeme = 1, Havale = 2 }

public class Order : Entity, IAuditable
{
    public required string Number { get; set; }
    public Guid UserId { get; set; }
    public OrderStatus Status { get; set; }
    public OnlinePaymentMethod PaymentMethod { get; set; }
    public bool IsPaid { get; set; }
    public required AddressSnapshot ShippingAddress { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal Total { get; set; }
    public string? CouponCode { get; set; }
    public string? TrackingNumber { get; set; }
    public string? CustomerNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public List<OrderLine> Lines { get; set; } = [];
    public List<OrderStatusChange> History { get; set; } = [];

    private static readonly Dictionary<OrderStatus, OrderStatus[]> Allowed = new()
    {
        [OrderStatus.OdemeBekleniyor] = [OrderStatus.Hazirlaniyor, OrderStatus.IptalEdildi],
        [OrderStatus.Hazirlaniyor] = [OrderStatus.Kargoda, OrderStatus.IptalEdildi],
        [OrderStatus.Kargoda] = [OrderStatus.TeslimEdildi, OrderStatus.IadeEdildi],
        [OrderStatus.TeslimEdildi] = [OrderStatus.IadeEdildi],
        [OrderStatus.IptalEdildi] = [],
        [OrderStatus.IadeEdildi] = [],
    };

    public bool CanMoveTo(OrderStatus next) => Allowed[Status].Contains(next);

    /// <summary>Durumu değiştirir; stoğun geri eklenmesi gerekiyorsa true döner.</summary>
    public bool MoveTo(OrderStatus next, Guid? byUser, DateTime now, string? note = null)
    {
        if (!CanMoveTo(next))
            throw new DomainException($"Sipariş '{Status}' durumundan '{next}' durumuna geçemez.");
        Status = next;
        UpdatedAt = now;
        History.Add(new OrderStatusChange { OrderId = Id, Status = next, UserId = byUser, Note = note, CreatedAt = now });
        return next is OrderStatus.IptalEdildi or OrderStatus.IadeEdildi;
    }

    public static decimal ShippingFor(decimal amountAfterDiscount, decimal threshold, decimal fee)
        => amountAfterDiscount >= threshold ? 0m : fee;
}

public class OrderLine : Entity
{
    public Guid OrderId { get; set; }
    public Guid VariantId { get; set; }
    public required string ProductName { get; set; }
    public required string Size { get; set; }
    public required string Color { get; set; }
    public required string Barcode { get; set; }
    public Guid ProductId { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class OrderStatusChange : Entity
{
    public Guid OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public Guid? UserId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum PosPaymentMethod { Nakit = 1, Kart = 2, Havale = 3 }

/// <summary>Mağaza (kasa) satışı.</summary>
public class Sale : Entity
{
    public required string Number { get; set; }
    public Guid CashierId { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public PosPaymentMethod PaymentMethod { get; set; }
    public decimal? CashReceived { get; set; }
    public decimal? Change { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<SaleLine> Lines { get; set; } = [];
    public List<SaleReturn> Returns { get; set; } = [];
}

public class SaleLine : Entity
{
    public Guid SaleId { get; set; }
    public Guid VariantId { get; set; }
    public Guid ProductId { get; set; }
    public required string ProductName { get; set; }
    public required string Size { get; set; }
    public required string Color { get; set; }
    public required string Barcode { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>Satış geneli indirimin bu satıra düşen payı dahil, birim net fiyat.</summary>
    public decimal NetUnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    public int Quantity { get; set; }
    public int ReturnedQuantity { get; set; }
}

public class SaleReturn : Entity
{
    public Guid SaleId { get; set; }
    public Guid UserId { get; set; }
    public decimal RefundAmount { get; set; }
    public PosPaymentMethod RefundMethod { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<SaleReturnLine> Lines { get; set; } = [];
}

public class SaleReturnLine : Entity
{
    public Guid SaleReturnId { get; set; }
    public Guid SaleLineId { get; set; }
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
    public decimal Cost { get; set; }
}

public static class DiscountAllocator
{
    /// <summary>
    /// Toplam indirimi satırlara tutarlarıyla orantılı dağıtır; kuruş farkı son satıra yazılır.
    /// İadede doğru tutarın geri ödenmesi için gereklidir.
    /// </summary>
    public static decimal[] Allocate(IReadOnlyList<(decimal unitPrice, int qty)> lines, decimal discount)
    {
        var subtotal = lines.Sum(l => l.unitPrice * l.qty);
        var result = new decimal[lines.Count];
        if (subtotal <= 0 || discount <= 0)
        {
            for (var i = 0; i < lines.Count; i++) result[i] = lines[i].unitPrice;
            return result;
        }
        decimal allocated = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var lineTotal = lines[i].unitPrice * lines[i].qty;
            var share = i == lines.Count - 1 ? discount - allocated : Money.Round(discount * lineTotal / subtotal);
            allocated += share;
            result[i] = (lineTotal - share) / lines[i].qty; // birim net (4 basamak hassasiyette saklanır)
        }
        return result;
    }
}

public class StoreSettings
{
    public int Id { get; set; } = 1;
    public string StoreName { get; set; } = "Atölye Giyim";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public decimal FreeShippingThreshold { get; set; } = 1500m;
    public decimal ShippingFee { get; set; } = 89.90m;
    public int LowStockThreshold { get; set; } = 3;
    public string BankAccountName { get; set; } = "";
    public string Iban { get; set; } = "";
    public int BankTransferExpiryHours { get; set; } = 48;
    public string ReceiptFooter { get; set; } = "Değişim için fişinizi saklayınız. 14 gün içinde değişim yapılır.";
}

public class AuditLog
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public string? UserEmail { get; set; }
    public required string Action { get; set; }
    public required string Entity { get; set; }
    public string? EntityId { get; set; }
    /// <summary>JSON: { alan: { eski, yeni } }</summary>
    public string? Changes { get; set; }
    public string? Ip { get; set; }
    public DateTime CreatedAt { get; set; }
}

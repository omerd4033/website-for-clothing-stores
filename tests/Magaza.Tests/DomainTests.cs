using Magaza.Application.Carts;
using Magaza.Domain;

namespace Magaza.Tests;

public class DomainTests
{
    [Theory]
    [InlineData("869000000001", 2)]   // 8+18+9+3 = 38 → (10-8) = 2
    [InlineData("400638133393", 1)]   // 4006381333931 – bilinen geçerli EAN-13
    public void Ean13_check_digit(string first12, int expected) => Assert.Equal(expected, Ean13.CheckDigit(first12));

    [Fact]
    public void Ean13_generated_codes_are_valid_and_internal()
    {
        for (long i = 1; i < 2000; i += 37)
        {
            var code = Ean13.FromSequence(i);
            Assert.Equal(13, code.Length);
            Assert.StartsWith(Ean13.InternalPrefix, code);
            Assert.True(Ean13.IsValid(code));
        }
        Assert.False(Ean13.IsValid("4006381333932"));
    }

    [Theory]
    [InlineData("Gömlek İPEK Şal", "gomlek-ipek-sal")]
    [InlineData("  Çanta & Kemer  ", "canta-kemer")]
    [InlineData("Yün Karışımlı Ceket", "yun-karisimli-ceket")]
    public void Slug_handles_turkish(string input, string expected) => Assert.Equal(expected, Slug.From(input));

    [Fact]
    public void Search_normalize_matches_both_spellings() =>
        Assert.Equal(Search.Normalize("gomlek"), Search.Normalize("GÖMLEK"));

    [Fact]
    public void Sizes_sort_naturally() =>
        Assert.Equal(["XS", "S", "M", "L", "XL", "36", "38", "40", "STD"], Sizes.Order(["L", "38", "STD", "XS", "40", "M", "S", "XL", "36"]).ToArray());

    [Fact]
    public void Coupon_percent_and_limits()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var c = new Coupon { Code = "X", Type = CouponType.Yuzde, Value = 10, MinOrderTotal = 500, UsageLimit = 1 };
        Assert.NotNull(c.Validate(400, now));
        Assert.Null(c.Validate(500, now));
        Assert.Equal(55.56m, c.DiscountFor(555.55m));
        c.UsedCount = 1;
        Assert.Equal("Kupon kullanım limiti doldu.", c.Validate(1000, now));
    }

    [Fact]
    public void Fixed_coupon_never_exceeds_subtotal() =>
        Assert.Equal(80m, new Coupon { Code = "X", Type = CouponType.Tutar, Value = 150 }.DiscountFor(80m));

    [Fact]
    public void Free_shipping_applies_after_discount()
    {
        var s = new StoreSettings { FreeShippingThreshold = 1500, ShippingFee = 89.90m };
        var coupon = new Coupon { Code = "Y", Type = CouponType.Tutar, Value = 100 };
        var now = DateTime.UtcNow;
        var t = Pricing.Calculate(1550, coupon, s, now);  // 1450 < 1500 → kargo ücretli
        Assert.Equal(89.90m, t.Shipping);
        Assert.Equal(1539.90m, t.Total);
        Assert.Equal(0m, Pricing.Calculate(1600, coupon, s, now).Shipping);
        Assert.Equal(0m, Pricing.Calculate(0, null, s, now).Total);
    }

    [Fact]
    public void Discount_allocation_sums_exactly()
    {
        var lines = new List<(decimal, int)> { (999.99m, 1), (149.90m, 3), (10m, 7) };
        var net = DiscountAllocator.Allocate(lines, 123.45m);
        var subtotal = lines.Sum(l => l.Item1 * l.Item2);
        var netTotal = lines.Select((l, i) => net[i] * l.Item2).Sum();
        Assert.Equal(subtotal - 123.45m, Math.Round(netTotal, 2));
    }

    [Fact]
    public void Order_status_transitions()
    {
        var o = new Order { Number = "T", Status = OrderStatus.Hazirlaniyor, ShippingAddress = new AddressSnapshot { FullName = "", Phone = "", City = "", District = "", Line = "" } };
        Assert.False(o.CanMoveTo(OrderStatus.TeslimEdildi));
        Assert.False(o.MoveTo(OrderStatus.Kargoda, null, DateTime.UtcNow));
        Assert.Throws<DomainException>(() => o.MoveTo(OrderStatus.IptalEdildi, null, DateTime.UtcNow));
        Assert.True(o.MoveTo(OrderStatus.IadeEdildi, null, DateTime.UtcNow)); // iade → stok geri eklenmeli
        Assert.DoesNotContain(Enum.GetValues<OrderStatus>(), o.CanMoveTo); // iade son durumdur
    }
}

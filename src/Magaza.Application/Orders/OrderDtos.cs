using FluentValidation;
using Magaza.Domain;

namespace Magaza.Application.Orders;

public sealed record AddressDto(Guid Id, string Title, string FullName, string Phone, string City, string District, string Line, string? PostalCode);
public sealed record AddressInput(string Title, string FullName, string Phone, string City, string District, string Line, string? PostalCode);

public sealed class AddressInputValidator : AbstractValidator<AddressInput>
{
    public AddressInputValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(40).WithName("Adres başlığı");
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100).WithName("Ad soyad");
        RuleFor(x => x.Phone).NotEmpty().Matches(@"^(\+90|0)?\s*5\d{2}\s*\d{3}\s*\d{2}\s*\d{2}$")
            .WithMessage("Geçerli bir cep telefonu giriniz (05xx xxx xx xx).");
        RuleFor(x => x.City).NotEmpty().MaximumLength(40).WithName("İl");
        RuleFor(x => x.District).NotEmpty().MaximumLength(60).WithName("İlçe");
        RuleFor(x => x.Line).NotEmpty().MinimumLength(10).MaximumLength(300).WithName("Açık adres");
        RuleFor(x => x.PostalCode).Matches(@"^\d{5}$").When(x => !string.IsNullOrEmpty(x.PostalCode)).WithMessage("Posta kodu 5 haneli olmalı.");
    }
}

public sealed record CheckoutRequest(Guid AddressId, OnlinePaymentMethod PaymentMethod, string? Note);

public sealed class CheckoutValidator : AbstractValidator<CheckoutRequest>
{
    public CheckoutValidator()
    {
        RuleFor(x => x.AddressId).NotEmpty().WithMessage("Teslimat adresi seçiniz.");
        RuleFor(x => x.PaymentMethod).IsInEnum().WithMessage("Ödeme yöntemi seçiniz.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed record OrderLineDto(Guid VariantId, Guid ProductId, string ProductName, string Size, string Color, string Barcode, decimal UnitPrice, int Quantity, decimal LineTotal, string? Image);
public sealed record OrderHistoryDto(OrderStatus Status, string StatusText, string? Note, DateTime CreatedAt);

public sealed record OrderSummaryDto(
    Guid Id, string Number, OrderStatus Status, string StatusText, OnlinePaymentMethod PaymentMethod, bool IsPaid,
    decimal Total, int ItemCount, DateTime CreatedAt, string? CustomerName, string? CustomerEmail);

public sealed record OrderDetailDto(
    Guid Id, string Number, OrderStatus Status, string StatusText, OnlinePaymentMethod PaymentMethod, string PaymentMethodText,
    bool IsPaid, AddressSnapshot ShippingAddress, decimal Subtotal, decimal Discount, decimal ShippingFee, decimal Total,
    string? CouponCode, string? TrackingNumber, string? CustomerNote, DateTime CreatedAt,
    IReadOnlyList<OrderLineDto> Lines, IReadOnlyList<OrderHistoryDto> History, IReadOnlyList<OrderStatus> NextStatuses,
    PaymentInstructions? PaymentInstructions, string? CustomerEmail);

public sealed record PaymentMethodDto(OnlinePaymentMethod Method, string Name);
public sealed record OrderAdminQuery(OrderStatus? Status, string? Q, DateTime? From, DateTime? To, int? Page, int? PageSize);
public sealed record ChangeOrderStatusRequest(OrderStatus Status, string? Note, string? TrackingNumber);

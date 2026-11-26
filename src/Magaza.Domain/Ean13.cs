namespace Magaza.Domain;

public static class Ean13
{
    /// <summary>
    /// Mağaza içi barkodlar için GS1'in "iç kullanım" önekleri (20–29) kullanılır;
    /// gerçek ürün barkodlarıyla çakışmaz.
    /// </summary>
    public const string InternalPrefix = "29";

    public static int CheckDigit(ReadOnlySpan<char> first12)
    {
        if (first12.Length != 12) throw new ArgumentException("12 hane gerekli.");
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            var d = first12[i] - '0';
            if (d is < 0 or > 9) throw new ArgumentException("Yalnızca rakam.");
            sum += i % 2 == 0 ? d : d * 3;
        }
        return (10 - sum % 10) % 10;
    }

    public static bool IsValid(string? code) =>
        code is { Length: 13 } && code.All(char.IsAsciiDigit) && CheckDigit(code.AsSpan(0, 12)) == code[12] - '0';

    /// <summary>Sıra numarasından (1..9_999_999_999) iç kullanım EAN-13 üretir.</summary>
    public static string FromSequence(long sequence)
    {
        if (sequence is < 1 or > 9_999_999_999) throw new ArgumentOutOfRangeException(nameof(sequence));
        var body = InternalPrefix + sequence.ToString("D10");
        return body + CheckDigit(body);
    }
}

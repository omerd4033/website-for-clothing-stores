using System.Data;
using Magaza.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Magaza.Application;

public static class Transactions
{
    /// <summary>
    /// İşi tek bir veritabanı transaction'ında çalıştırır. Başarıda commit edip stok bildirimlerini yayınlar;
    /// hata olursa geri alır ve bekleyen bildirimleri atar.
    /// </summary>
    public static async Task<T> RunAsync<T>(this IAppDbContext db, StockService stock, Func<Task<T>> work, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var result = await work();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await stock.PublishAsync(CancellationToken.None);
            return result;
        }
        catch
        {
            stock.Discard();
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}

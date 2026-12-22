using Inventory_Management_System.Domain.Enums;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize(Roles = "Admin,Manager")]
[Route("api/v1/reports")]
public sealed class ReportsController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("inventory")]
    public async Task<IActionResult> Inventory(CancellationToken cancellationToken) => Ok(await db.Products.AsNoTracking().Where(product => !product.IsArchived).Select(product => new { product.Id, product.Name, product.QuantityInStock, product.Price, StockValue = product.QuantityInStock * product.Price }).ToListAsync(cancellationToken));

    [HttpGet("sales")]
    public async Task<IActionResult> Sales(DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var query = db.Transactions.AsNoTracking().Where(item => item.Type == TransactionType.Sale);
        if (from.HasValue) query = query.Where(item => item.Date >= from.Value);
        if (to.HasValue) query = query.Where(item => item.Date <= to.Value);
        return Ok(new { totalSales = await query.SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0, totalRevenue = await query.SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0, transactionCount = await query.CountAsync(cancellationToken), mostPopularProducts = await query.GroupBy(item => new { item.ProductId, item.Product.Name }).Select(group => new { group.Key.ProductId, group.Key.Name, Quantity = group.Sum(item => item.Quantity) }).OrderByDescending(item => item.Quantity).ToListAsync(cancellationToken) });
    }

    [HttpGet("purchases")]
    public async Task<IActionResult> Purchases(DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var query = db.Transactions.AsNoTracking().Where(item => item.Type == TransactionType.Purchase);
        if (from.HasValue) query = query.Where(item => item.Date >= from.Value);
        if (to.HasValue) query = query.Where(item => item.Date <= to.Value);
        return Ok(new { totalPurchases = await query.SumAsync(item => (decimal?)item.TotalAmount, cancellationToken) ?? 0, quantitiesPurchased = await query.GroupBy(item => new { item.ProductId, item.Product.Name }).Select(group => new { group.Key.ProductId, group.Key.Name, Quantity = group.Sum(item => item.Quantity) }).ToListAsync(cancellationToken) });
    }

    [HttpGet("products/performance")]
    public async Task<IActionResult> Performance(CancellationToken cancellationToken) => Ok(await db.Transactions.AsNoTracking().GroupBy(item => new { item.ProductId, item.Product.Name }).Select(group => new { group.Key.ProductId, group.Key.Name, SalesQuantity = group.Where(item => item.Type == TransactionType.Sale).Sum(item => (int?)item.Quantity) ?? 0, PurchaseQuantity = group.Where(item => item.Type == TransactionType.Purchase).Sum(item => (int?)item.Quantity) ?? 0, Revenue = group.Where(item => item.Type == TransactionType.Sale).Sum(item => (decimal?)item.TotalAmount) ?? 0 }).OrderByDescending(item => item.Revenue).ToListAsync(cancellationToken));
}

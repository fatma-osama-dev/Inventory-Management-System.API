using System.Text;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize(Roles = "Admin,Manager")]
[Route("api/v1/exports")]
public sealed class ExportsController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("products.csv")]
    public async Task<IActionResult> Products(CancellationToken cancellationToken) => Csv("products.csv", "Id,Name,Description,Price,QuantityInStock,CategoryId,Supplier\n" + string.Join('\n', (await db.Products.AsNoTracking().ToListAsync(cancellationToken)).Select(product => string.Join(',', product.Id, Escape(product.Name), Escape(product.Description), product.Price, product.QuantityInStock, product.CategoryId, Escape(product.Supplier)))));

    [HttpGet("transactions.csv")]
    public async Task<IActionResult> Transactions(CancellationToken cancellationToken) => Csv("transactions.csv", "Id,ProductId,Quantity,Type,Date,UserId,TotalAmount\n" + string.Join('\n', (await db.Transactions.AsNoTracking().ToListAsync(cancellationToken)).Select(item => string.Join(',', item.Id, item.ProductId, item.Quantity, item.Type, item.Date.ToString("O"), item.UserId, item.TotalAmount))));

    [HttpGet("reports/inventory.csv")]
    public async Task<IActionResult> Inventory(CancellationToken cancellationToken) => Csv("inventory.csv", "Id,Name,Quantity,Price,StockValue\n" + string.Join('\n', (await db.Products.AsNoTracking().Where(product => !product.IsArchived).ToListAsync(cancellationToken)).Select(product => string.Join(',', product.Id, Escape(product.Name), product.QuantityInStock, product.Price, product.QuantityInStock * product.Price))));

    [HttpGet("reports/sales.csv")]
    public async Task<IActionResult> Sales(CancellationToken cancellationToken) => Csv("sales.csv", "Id,ProductId,Quantity,Date,TotalAmount\n" + string.Join('\n', (await db.Transactions.AsNoTracking().Where(item => item.Type == Domain.Enums.TransactionType.Sale).ToListAsync(cancellationToken)).Select(item => string.Join(',', item.Id, item.ProductId, item.Quantity, item.Date.ToString("O"), item.TotalAmount))));

    private FileContentResult Csv(string name, string content) => File(Encoding.UTF8.GetBytes(content), "text/csv; charset=utf-8", name);
    private static string Escape(string? value) { var text = value ?? string.Empty; if (text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text; return '"' + text.Replace("\"", "\"\"") + '"'; }
}

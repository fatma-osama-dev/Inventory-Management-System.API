using System.Globalization;
using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Domain.Enums;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize(Roles = "Admin,Manager")]
[Route("api/v1/imports")]
public sealed class ImportsController(ApplicationDbContext db) : ControllerBase
{
    [HttpPost("products")]
    public async Task<IActionResult> Products(IFormFile file, [FromQuery] bool validateOnly = false, CancellationToken cancellationToken = default)
    {
        if (file.Length == 0 || !Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)) return BadRequest(new { message = "A non-empty CSV file is required." });
        using var reader = new StreamReader(file.OpenReadStream()); var lines = new List<string>(); while (!reader.EndOfStream) lines.Add(await reader.ReadLineAsync(cancellationToken) ?? string.Empty);
        var errors = new List<object>(); var products = new List<Product>();
        for (var index = 1; index < lines.Count; index++) { var columns = lines[index].Split(','); if (columns.Length < 6 || !decimal.TryParse(columns[2], NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || !int.TryParse(columns[3], out var stock) || !int.TryParse(columns[4], out var categoryId)) { errors.Add(new { row = index + 1, message = "Invalid product row." }); continue; } products.Add(new Product { Name = columns[0].Trim(), Description = columns[1].Trim(), Price = price, QuantityInStock = stock, CategoryId = categoryId, Supplier = columns[5].Trim(), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }); }
        if (errors.Count > 0 || validateOnly) return Ok(new { valid = errors.Count == 0, errors, imported = validateOnly ? 0 : products.Count });
        if (products.Any(product => !db.Categories.Any(category => category.Id == product.CategoryId))) return BadRequest(new { message = "One or more category references are invalid." });
        db.Products.AddRange(products); await db.SaveChangesAsync(cancellationToken); return Ok(new { imported = products.Count, errors = Array.Empty<object>() });
    }

    [HttpPost("transactions")]
    public async Task<IActionResult> Transactions(IFormFile file, [FromQuery] bool validateOnly = false, CancellationToken cancellationToken = default)
    {
        if (file.Length == 0 || !Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)) return BadRequest(new { message = "A non-empty CSV file is required." });
        using var reader = new StreamReader(file.OpenReadStream()); var lines = new List<string>(); while (!reader.EndOfStream) lines.Add(await reader.ReadLineAsync(cancellationToken) ?? string.Empty);
        var errors = new List<object>(); var transactions = new List<Transaction>(); var userId = int.Parse(User.FindFirst("sub")?.Value ?? "0");
        for (var index = 1; index < lines.Count; index++) { var columns = lines[index].Split(','); if (columns.Length < 4 || !int.TryParse(columns[0], out var productId) || !int.TryParse(columns[1], out var quantity) || !Enum.TryParse<TransactionType>(columns[2], true, out var type) || !decimal.TryParse(columns[3], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)) { errors.Add(new { row = index + 1, message = "Invalid transaction row." }); continue; } transactions.Add(new Transaction { ProductId = productId, Quantity = quantity, Type = type, TotalAmount = amount, Date = DateTime.UtcNow, UserId = userId }); }
        if (errors.Count > 0 || validateOnly) return Ok(new { valid = errors.Count == 0, errors, imported = 0 });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var item in transactions)
        {
            var product = await db.Products.FromSqlInterpolated($"SELECT * FROM Products WITH (UPDLOCK, ROWLOCK) WHERE Id = {item.ProductId}").SingleOrDefaultAsync(cancellationToken);
            if (product is null || product.IsArchived)
            {
                await transaction.RollbackAsync(cancellationToken);
                return BadRequest(new { message = $"Product {item.ProductId} was not found.", errors = new[] { new { row = transactions.IndexOf(item) + 2, message = "Invalid product reference." } } });
            }

            if (item.Quantity <= 0 || item.Type == TransactionType.Sale && product.QuantityInStock < item.Quantity)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Conflict(new { message = $"Transaction row for product {item.ProductId} cannot be applied." });
            }

            product.QuantityInStock += item.Type == TransactionType.Purchase ? item.Quantity : -item.Quantity;
            product.UpdatedAt = DateTime.UtcNow;
            db.Transactions.Add(item);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(new { imported = transactions.Count, errors = Array.Empty<object>() });
    }
}

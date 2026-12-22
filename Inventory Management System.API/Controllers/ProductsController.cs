using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Route("api/v1/products")]
public sealed class ProductsController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll([FromQuery] ProductQuery query, CancellationToken cancellationToken)
    {
        var products = db.Products.AsNoTracking().Where(product => !product.IsArchived);
        if (!string.IsNullOrWhiteSpace(query.Search))
            products = products.Where(product => product.Name.Contains(query.Search) || (product.Description != null && product.Description.Contains(query.Search)));
        if (query.CategoryId.HasValue) products = products.Where(product => product.CategoryId == query.CategoryId.Value);
        if (!string.IsNullOrWhiteSpace(query.Supplier)) products = products.Where(product => product.Supplier == query.Supplier);
        if (query.LowStockOnly == true) products = products.Where(product => product.QuantityInStock <= db.LowStockAlerts.Where(alert => alert.ProductId == product.Id).OrderByDescending(alert => alert.Date).Select(alert => (int?)alert.Threshold).FirstOrDefault());
        products = query.Sort?.ToLowerInvariant() switch
        {
            "price" => query.Desc ? products.OrderByDescending(product => product.Price) : products.OrderBy(product => product.Price),
            "stock" => query.Desc ? products.OrderByDescending(product => product.QuantityInStock) : products.OrderBy(product => product.QuantityInStock),
            _ => query.Desc ? products.OrderByDescending(product => product.Name) : products.OrderBy(product => product.Name)
        };
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var total = await products.CountAsync(cancellationToken);
        var items = await products.Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        return Ok(new { items, page, pageSize = size, totalCount = total });
    }

    [HttpGet("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && !item.IsArchived, cancellationToken);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Create(ProductRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Categories.AnyAsync(category => category.Id == request.CategoryId, cancellationToken)) return ValidationProblem("Category does not exist.");
        var now = DateTime.UtcNow;
        var product = new Product { Name = request.Name.Trim(), Description = request.Description?.Trim(), Price = request.Price, QuantityInStock = request.QuantityInStock, CategoryId = request.CategoryId, Supplier = request.Supplier?.Trim(), CreatedAt = now, UpdatedAt = now };
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = product.Id }, product);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Update(int id, ProductRequest request, CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(item => item.Id == id && !item.IsArchived, cancellationToken);
        if (product is null) return NotFound();
        if (!await db.Categories.AnyAsync(category => category.Id == request.CategoryId, cancellationToken)) return ValidationProblem("Category does not exist.");
        if (request.RowVersion is null || !product.RowVersion.SequenceEqual(request.RowVersion)) return Conflict(new { message = "Product was modified by another request." });
        product.Name = request.Name.Trim(); product.Description = request.Description?.Trim(); product.Price = request.Price; product.QuantityInStock = request.QuantityInStock; product.CategoryId = request.CategoryId; product.Supplier = request.Supplier?.Trim(); product.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(cancellationToken); } catch (DbUpdateConcurrencyException) { return Conflict(new { message = "Product was modified by another request." }); }
        return Ok(product);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Archive(int id, CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(item => item.Id == id && !item.IsArchived, cancellationToken);
        if (product is null) return NotFound();
        product.IsArchived = true; product.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record ProductRequest(string Name, string? Description, decimal Price, int QuantityInStock, int CategoryId, string? Supplier, byte[]? RowVersion);
    public sealed class ProductQuery { public string? Search { get; init; } public int? CategoryId { get; init; } public string? Supplier { get; init; } public bool? LowStockOnly { get; init; } public string? Sort { get; init; } public bool Desc { get; init; } public int Page { get; init; } = 1; public int PageSize { get; init; } = 20; }
}

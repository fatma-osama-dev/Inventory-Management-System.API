using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Domain.Enums;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using System.Collections.Concurrent;
using Inventory_Management_System.API.Hubs;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/transactions")]
public sealed class TransactionsController(ApplicationDbContext db, IHubContext<InventoryAlertsHub> hub) : ControllerBase
{
    private static readonly ConcurrentDictionary<string, int> Idempotency = new();

    [HttpPost]
    [Authorize(Roles = "Admin,Manager,Staff")]
    public async Task<IActionResult> Create(CreateTransactionRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (request.Quantity <= 0 || request.TotalAmount < 0) return BadRequest(new { message = "Quantity and amount are invalid." });
        var userId = int.Parse(User.FindFirst("sub")?.Value ?? "0");
        var cacheKey = idempotencyKey is null ? null : $"{userId}:{idempotencyKey}";
        if (cacheKey is not null && Idempotency.TryGetValue(cacheKey, out var existingId)) return Ok(await db.Transactions.AsNoTracking().SingleAsync(item => item.Id == existingId, cancellationToken));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var product = await db.Products.FromSqlInterpolated($"SELECT * FROM Products WITH (UPDLOCK, ROWLOCK) WHERE Id = {request.ProductId}").SingleOrDefaultAsync(cancellationToken);
        if (product is null || product.IsArchived) return NotFound(new { message = "Product was not found." });
        if (request.Type == TransactionType.Sale && product.QuantityInStock < request.Quantity) return Conflict(new { message = "Insufficient stock." });
        product.QuantityInStock += request.Type == TransactionType.Purchase ? request.Quantity : -request.Quantity;
        product.UpdatedAt = DateTime.UtcNow;
        var entity = new Transaction { ProductId = product.Id, Quantity = request.Quantity, Type = request.Type, Date = DateTime.UtcNow, UserId = userId, TotalAmount = request.TotalAmount };
        db.Transactions.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        if (request.InitialPayment is not null)
        {
            if (request.InitialPayment.Amount <= 0 || request.InitialPayment.PaymentStatus == PaymentStatus.Completed && request.InitialPayment.Amount > entity.TotalAmount) return BadRequest(new { message = "Initial payment is invalid." });
            db.Payments.Add(new Payment { TransactionId = entity.Id, Amount = request.InitialPayment.Amount, PaymentMethod = request.InitialPayment.PaymentMethod, PaymentStatus = request.InitialPayment.PaymentStatus });
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        if (cacheKey is not null) Idempotency.TryAdd(cacheKey, entity.Id);
        await hub.Clients.All.SendAsync("StockLevelChanged", new { productId = product.Id, quantityInStock = product.QuantityInStock }, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = entity.Id }, entity);
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> GetAll([FromQuery] TransactionQuery query, CancellationToken cancellationToken)
    {
        var items = db.Transactions.AsNoTracking().Include(item => item.Product).AsQueryable();
        if (query.ProductId.HasValue) items = items.Where(item => item.ProductId == query.ProductId.Value);
        if (query.Type.HasValue) items = items.Where(item => item.Type == query.Type.Value);
        if (query.UserId.HasValue) items = items.Where(item => item.UserId == query.UserId.Value);
        if (query.From.HasValue) items = items.Where(item => item.Date >= query.From.Value);
        if (query.To.HasValue) items = items.Where(item => item.Date <= query.To.Value);
        var page = Math.Max(1, query.Page); var size = Math.Clamp(query.PageSize, 1, 100); var total = await items.CountAsync(cancellationToken);
        return Ok(new { items = await items.OrderByDescending(item => item.Date).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken), page, pageSize = size, totalCount = total });
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var entity = await db.Transactions.AsNoTracking().Include(item => item.Product).Include(item => item.Payments).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return entity is null ? NotFound() : Ok(entity);
    }

    public sealed record CreateTransactionRequest(int ProductId, int Quantity, TransactionType Type, decimal TotalAmount, InitialPaymentRequest? InitialPayment);
    public sealed record InitialPaymentRequest(PaymentMethod PaymentMethod, decimal Amount, PaymentStatus PaymentStatus);
    public sealed class TransactionQuery { public int? ProductId { get; init; } public TransactionType? Type { get; init; } public int? UserId { get; init; } public DateTime? From { get; init; } public DateTime? To { get; init; } public int Page { get; init; } = 1; public int PageSize { get; init; } = 20; }
}

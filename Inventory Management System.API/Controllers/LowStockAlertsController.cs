using Inventory_Management_System.Application.Authentication;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Inventory_Management_System.Infrastructure.Identity;
using Inventory_Management_System.API.Hubs;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Route("api/v1/lowstockalerts")]
[Authorize]
public sealed class LowStockAlertsController(ApplicationDbContext db, IHubContext<InventoryAlertsHub> hub, IEmailSender emailSender, IOptions<SmtpOptions> smtp) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) => Ok(await db.LowStockAlerts.AsNoTracking().Include(alert => alert.Product).OrderByDescending(alert => alert.Date).ToListAsync(cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var alert = await db.LowStockAlerts.AsNoTracking().Include(item => item.Product).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return alert is null ? NotFound() : Ok(alert);
    }

    [HttpPost("evaluate")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Evaluate(CancellationToken cancellationToken)
    {
        var products = await db.Products.Where(product => !product.IsArchived).ToListAsync(cancellationToken);
        var detected = new List<object>(); var resolved = new List<object>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var product in products)
        {
            var latest = await db.LowStockAlerts.Where(alert => alert.ProductId == product.Id).OrderByDescending(alert => alert.Date).FirstOrDefaultAsync(cancellationToken);
            var threshold = latest?.Threshold ?? 0;
            var low = threshold > 0 && product.QuantityInStock <= threshold;
            if (low && (latest is null || !latest.AlertSent))
            {
                var alert = new Domain.Entities.LowStockAlert { ProductId = product.Id, Threshold = threshold, AlertSent = true, Date = DateTime.UtcNow };
                db.LowStockAlerts.Add(alert); detected.Add(new { product.Id, product.Name, product.QuantityInStock, threshold });
            }
            else if (!low && latest is not null && latest.AlertSent)
            {
                latest.AlertSent = false; latest.Date = DateTime.UtcNow; resolved.Add(new { product.Id, product.Name, product.QuantityInStock });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        foreach (var item in detected) { await hub.Clients.All.SendAsync("LowStockDetected", item, cancellationToken); }
        foreach (var item in resolved) { await hub.Clients.All.SendAsync("LowStockResolved", item, cancellationToken); }
        if (detected.Count > 0 && !string.IsNullOrWhiteSpace(smtp.Value.AlertRecipient)) await emailSender.SendAsync(smtp.Value.AlertRecipient, "IMS low-stock alert", "Low-stock products require attention.", cancellationToken);
        return Ok(new { detected, resolved });
    }
}

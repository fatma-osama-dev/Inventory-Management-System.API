using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Domain.Enums;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize]
public sealed class PaymentsController(ApplicationDbContext db, ILogger<PaymentsController> logger) : ControllerBase
{
    [HttpGet("api/v1/transactions/{transactionId:int}/payments")]
    public async Task<IActionResult> GetForTransaction(int transactionId, CancellationToken cancellationToken) => Ok(await db.Payments.AsNoTracking().Where(payment => payment.TransactionId == transactionId).OrderBy(payment => payment.Id).ToListAsync(cancellationToken));

    [HttpPost("api/v1/transactions/{transactionId:int}/payments")]
    [Authorize(Roles = "Admin,Manager,Staff")]
    public async Task<IActionResult> Create(int transactionId, CreatePaymentRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var target = await db.Transactions.FromSqlInterpolated($"SELECT * FROM Transactions WITH (UPDLOCK, ROWLOCK) WHERE Id = {transactionId}").SingleOrDefaultAsync(cancellationToken);
        if (target is null) return NotFound();
        if (request.Amount <= 0) return BadRequest(new { message = "Payment amount must be greater than zero." });
        var completed = await db.Payments.Where(payment => payment.TransactionId == transactionId && payment.PaymentStatus == PaymentStatus.Completed).SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0;
        if (request.PaymentStatus == PaymentStatus.Completed && completed + request.Amount > target.TotalAmount) return Conflict(new { message = "Payment would overpay the transaction." });
        var payment = new Payment { TransactionId = transactionId, Amount = request.Amount, PaymentMethod = request.PaymentMethod, PaymentStatus = request.PaymentStatus };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Created($"/api/v1/payments/{payment.Id}", payment);
    }

    [HttpGet("api/v1/payments/{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return payment is null ? NotFound() : Ok(payment);
    }

    [HttpGet("api/v1/transactions/{transactionId:int}/payment-summary")]
    public async Task<IActionResult> Summary(int transactionId, CancellationToken cancellationToken)
    {
        var target = await db.Transactions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == transactionId, cancellationToken);
        if (target is null) return NotFound();
        var payments = db.Payments.Where(payment => payment.TransactionId == transactionId);
        var paid = await payments.Where(payment => payment.PaymentStatus == PaymentStatus.Completed).SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0;
        var state = paid == 0 ? FinancialState.Unpaid : paid < target.TotalAmount ? FinancialState.PartiallyPaid : FinancialState.FullyPaid;
        return Ok(new { totalAmount = target.TotalAmount, totalCompletedPayments = paid, remainingBalance = Math.Max(0, target.TotalAmount - paid), financialState = state });
    }

    [HttpPatch("api/v1/payments/{id:int}/status")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ChangeStatus(int id, StatusRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var payment = await db.Payments.Include(item => item.Transaction).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (payment is null) return NotFound();
        if (payment.PaymentStatus != PaymentStatus.Pending || request.Status is not (PaymentStatus.Completed or PaymentStatus.Failed)) return BadRequest(new { message = "Only Pending payments may transition to Completed or Failed." });
        if (request.Status == PaymentStatus.Completed)
        {
            var paid = await db.Payments.Where(item => item.TransactionId == payment.TransactionId && item.PaymentStatus == PaymentStatus.Completed).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0;
            if (paid + payment.Amount > payment.Transaction.TotalAmount) return Conflict(new { message = "Payment would overpay the transaction." });
        }
        payment.PaymentStatus = request.Status;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Payment status changed. PaymentId: {PaymentId}, Status: {Status}", id, request.Status);
        return Ok(payment);
    }

    public sealed record CreatePaymentRequest(PaymentMethod PaymentMethod, decimal Amount, PaymentStatus PaymentStatus);
    public sealed record StatusRequest(PaymentStatus Status);
}

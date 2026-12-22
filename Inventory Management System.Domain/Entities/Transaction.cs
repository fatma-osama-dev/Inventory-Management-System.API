using Inventory_Management_System.Domain.Enums;

namespace Inventory_Management_System.Domain.Entities;

public class Transaction
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public TransactionType Type { get; set; }
    public DateTime Date { get; set; }
    public int UserId { get; set; }
    public decimal TotalAmount { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Product Product { get; set; } = null!;
    public User User { get; set; } = null!;
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public decimal TotalCompletedPayments =>
        Payments.Where(payment => payment.PaymentStatus == PaymentStatus.Completed)
            .Sum(payment => payment.Amount);

    public decimal RemainingBalance => Math.Max(0, TotalAmount - TotalCompletedPayments);

    public FinancialState FinancialState => TotalCompletedPayments switch
    {
        0 => FinancialState.Unpaid,
        var paid when paid < TotalAmount => FinancialState.PartiallyPaid,
        _ => FinancialState.FullyPaid
    };
}

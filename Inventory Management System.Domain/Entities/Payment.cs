using Inventory_Management_System.Domain.Enums;

namespace Inventory_Management_System.Domain.Entities;

public class Payment
{
    public int Id { get; set; }
    public int TransactionId { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus PaymentStatus { get; set; }

    public Transaction Transaction { get; set; } = null!;
}

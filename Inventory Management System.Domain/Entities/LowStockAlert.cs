namespace Inventory_Management_System.Domain.Entities;

public class LowStockAlert
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int Threshold { get; set; }
    public bool AlertSent { get; set; }
    public DateTime Date { get; set; }

    public Product Product { get; set; } = null!;
}

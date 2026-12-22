using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Domain.Enums;

namespace Inventory_Management_System.Tests;

public sealed class TransactionPaymentTests
{
    [Fact]
    public void NoPaymentsAreUnpaid()
    {
        var transaction = CreateTransaction(100m);

        Assert.Equal(0m, transaction.TotalCompletedPayments);
        Assert.Equal(100m, transaction.RemainingBalance);
        Assert.Equal(FinancialState.Unpaid, transaction.FinancialState);
    }

    [Fact]
    public void PendingAndFailedPaymentsDoNotReduceBalance()
    {
        var transaction = CreateTransaction(100m);
        transaction.Payments.Add(new Payment { Amount = 40m, PaymentStatus = PaymentStatus.Pending });
        transaction.Payments.Add(new Payment { Amount = 20m, PaymentStatus = PaymentStatus.Failed });

        Assert.Equal(0m, transaction.TotalCompletedPayments);
        Assert.Equal(FinancialState.Unpaid, transaction.FinancialState);
    }

    [Fact]
    public void MultipleCompletedPaymentsCanFullySettleTransaction()
    {
        var transaction = CreateTransaction(100m);
        transaction.Payments.Add(new Payment { Amount = 40m, PaymentStatus = PaymentStatus.Completed });
        transaction.Payments.Add(new Payment { Amount = 60m, PaymentStatus = PaymentStatus.Completed });

        Assert.Equal(100m, transaction.TotalCompletedPayments);
        Assert.Equal(0m, transaction.RemainingBalance);
        Assert.Equal(FinancialState.FullyPaid, transaction.FinancialState);
    }

    [Fact]
    public void PartialCompletedPaymentLeavesRemainingBalance()
    {
        var transaction = CreateTransaction(100m);
        transaction.Payments.Add(new Payment { Amount = 35m, PaymentStatus = PaymentStatus.Completed });

        Assert.Equal(35m, transaction.TotalCompletedPayments);
        Assert.Equal(65m, transaction.RemainingBalance);
        Assert.Equal(FinancialState.PartiallyPaid, transaction.FinancialState);
    }

    private static Transaction CreateTransaction(decimal totalAmount) => new()
    {
        TotalAmount = totalAmount
    };
}

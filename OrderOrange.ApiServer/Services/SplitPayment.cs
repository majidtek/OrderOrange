using OrderOrange.Shared;

namespace OrderOrange.ApiServer.Services;

/// <summary>
/// Mixed payment: one invoice paid two ways (part cash, part card). The invoice keeps its main
/// PaymentMethod; SplitAmount of the total went through SplitMethod instead.
/// </summary>
public static class SplitPayment
{
    /// <summary>Why the split a till sent cannot be saved; null when it is fine (or there is none).</summary>
    public static string? Problem(PaymentMethod method, PaymentMethod? splitMethod, decimal? splitAmount, decimal total, bool paid)
    {
        if (splitMethod is null && splitAmount is null) return null;
        if (splitMethod is not { } second || splitAmount is not { } amount)
            return "A mixed payment needs both the second payment type and its amount.";
        if (!paid) return "A mixed payment is for an invoice that is paid now.";
        if (!Enum.IsDefined(second) || second == PaymentMethod.CardOnline) return "Unknown payment type.";
        if (second == method) return "Choose two different payment types for a mixed payment.";
        if (amount <= 0 || amount >= total) return "The mixed payment amount must be more than zero and less than the total.";
        return null;
    }

    /// <summary>How much of an invoice each payment type took.</summary>
    public static IEnumerable<(PaymentMethod Method, decimal Amount)> Parts(
        PaymentMethod method, decimal total, PaymentMethod? splitMethod, decimal? splitAmount)
    {
        if (splitMethod is { } second && splitAmount is { } amount && amount > 0 && amount < total)
        {
            yield return (method, total - amount);
            yield return (second, amount);
        }
        else yield return (method, total);
    }
}

using OrderOrange.Shared;

namespace OrderOrange.RestaurantWeb.Services;

/// <summary>
/// One door to the receipt printer. Any component that settles an invoice — the POS,
/// the open-tabs list, the tables board, the assistant — calls <see cref="PrintAsync"/>
/// and does not care who answers. Without this, every closing path grew (or forgot)
/// its own printing.
/// <para>
/// Only the OrderOrange Partner app (Android + Windows) answers: it subscribes in
/// HybridRoot and prints from .NET on its own printers, gated by the store's
/// "print direct" setting. In a BROWSER nothing is subscribed — the web does not print
/// — so a settled invoice reports through this door and nothing happens, by design.
/// </para>
/// </summary>
public class ReceiptPrinter
{
    /// <summary>The Partner app's handler; in a browser there is none.</summary>
    public event Func<OrderDto, Task>? Fire;

    public Task PrintAsync(OrderDto order) => Fire?.Invoke(order) ?? Task.CompletedTask;
}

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

    /// <summary>
    /// The Partner app's handler for a bill asked for by name ("print invoice 1339" to the
    /// assistant): the bill again, on the cashier printer, whatever was printed before.
    /// </summary>
    public event Func<OrderDto, Task<string?>>? Reprint;

    /// <summary>The Partner app's handler for an order's kitchen / bar tickets again, headed REPRINT.</summary>
    public event Func<OrderDto, Task<string?>>? ReprintKitchen;

    /// <summary>
    /// The Partner app's handler for "what you print with has changed": Settings (kitchen
    /// language, print direct, currency), the receipt design or the kitchen-ticket design was
    /// saved on this device, so the very next paper must be drawn with it.
    /// </summary>
    public event Action? StoreChanged;

    /// <summary>Called by a page right after such a save succeeds. Nothing listens in a browser.</summary>
    public void NotifyStoreChanged() { try { StoreChanged?.Invoke(); } catch { /* a printer hiccup never fails a save */ } }

    /// <summary>True where the reprint buttons can do something: the Partner app with a version that answers.</summary>
    public bool CanReprint => Reprint is not null;
    public bool CanReprintKitchen => ReprintKitchen is not null;

    /// <summary>True in the Partner app, false in a browser, which cannot print.</summary>
    public bool CanPrint => Fire is not null || Reprint is not null;

    public Task PrintAsync(OrderDto order) => Fire?.Invoke(order) ?? Task.CompletedTask;

    /// <summary>The bill for one order, now, on request. Null when printed; otherwise why not.</summary>
    public Task<string?> ReprintAsync(OrderDto order) => Reprint?.Invoke(order) ?? Task.FromResult<string?>(null);

    /// <summary>The order's kitchen tickets, now, on request. Null when printed; otherwise why not.</summary>
    public Task<string?> ReprintKitchenAsync(OrderDto order) => ReprintKitchen?.Invoke(order) ?? Task.FromResult<string?>(null);
}

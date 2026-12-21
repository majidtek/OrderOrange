using System.Globalization;
using System.Net;
using System.Text;
using OrderOrange.PartnerApp.Till.Models;
using OrderOrange.Shared;

namespace OrderOrange.PartnerApp.Till.Services;

/// <summary>
/// Builds the customer's bill as the VERY SAME HTML and CSS the web POS renders in the
/// partner panel's invoice designer (ReceiptView.razor + the .rcpt rules from food.css).
/// Copied from LocalHandler/Services/HtmlReceipt.cs without changing its output; here an
/// off-screen WebView rasterises it and the bitmap goes to the printer as ESC/POS.
/// </summary>
public static class HtmlReceipt
{
    /// <summary>The CSS pixel width of the receipt block, which the renderer scales to the paper.</summary>
    public static int CssWidth(int paperWidth) => paperWidth == 58 ? 219 : 302;

    /// <summary>The official rial glyph, inline SVG (same as the site's Fmt.RialSvg).</summary>
    private const string RialSvg =
        "<svg class=\"omr-i\" viewBox=\"0 0 922 480\" xmlns=\"http://www.w3.org/2000/svg\" style=\"height:.9em;width:.9em;vertical-align:-.05em;fill:currentColor\">" +
        "<path d=\"M922.01,236.09l-59.34,95.95-333.24-.07c25.34,15.62,52.07,30.01,80.14,40.23,7.12,2.58,30.02,10.71,36.24,10.71h179.3l-56.94,96.38c-12.64.7-651.61-.33-755.19-.49-5.78,0-9.89,0-12.13,0h-.85l55.44-95.88h343.63c.12,0-26.38-33.78-38.46-50.94l-264.7-.49,56.43-95.39h173.31c-.8-61.59,16.04-121.33,49.53-172.7,31.83-48.8,63.2-75.17,125.05-58.28,41.3,11.29,78.52,39.73,107.65,70.21l-36.5,142.79c-1.77.36-12.58-12.88-16.95-17.5-37.63-39.81-102.37-90.88-160.53-66.57-14.35,6-29.47,19.14-30.02,35.91-.73,22.61,27.02,49.43,40.69,65.64l517.44.5Z\"/></svg>";

    /// <summary>The receipt stylesheet, lifted verbatim from food.css (offline, so no site dependency).</summary>
    private const string Css = """
.rcpt{width:302px;background:#fff;color:#111;font-family:Consolas,"Courier New",monospace;font-size:12.5px;line-height:1.45;padding:18px 14px;border:1px solid #e3ded7;border-radius:8px;margin:0 auto}
.rcpt .c{text-align:center}
.rcpt .lg{font-size:30px;line-height:1.2}
.rcpt .nm{font-size:16px;font-weight:800;letter-spacing:.5px}
.rcpt .nm2{font-size:14px;font-weight:800}
.rcpt .sm{font-size:11.5px;color:#333}
.rcpt .xs{font-size:10.5px;color:#666}
.rcpt .dash{border-top:1px dashed #999;margin:8px 0}
.rcpt .row{display:flex;justify-content:space-between;gap:8px}
.rcpt .row.total{font-size:16px;font-weight:800}
.rcpt .item{display:flex;gap:6px;align-items:baseline}
.rcpt .item .q{flex:0 0 auto;min-width:26px;padding-inline-end:4px;white-space:nowrap;font-weight:700}
.rcpt .item .n{flex:1;word-break:break-word}
.rcpt .item .p{flex:0 0 auto;font-variant-numeric:tabular-nums}
.rcpt .inote{margin-inline-start:32px;font-size:11px;color:#555}
.rcpt .wrap{word-break:break-word}
.rcpt .pay{margin-top:6px;font-weight:800;font-size:12.5px}
.rcpt .ttl{font-weight:800;letter-spacing:1.5px;font-size:12px;margin-bottom:4px}
.rcpt .mono{letter-spacing:2px}
.rcpt .bar{height:34px;margin:4px 10px 2px;background:repeating-linear-gradient(90deg,#111 0 2px,transparent 2px 4px,#111 4px 5px,transparent 5px 9px,#111 9px 12px,transparent 12px 14px,#111 14px 15px,transparent 15px 18px)}
.rcpt.f-sans{font-family:"Segoe UI",system-ui,sans-serif}
.rcpt.f-serif{font-family:Georgia,"Times New Roman",serif}
.rcpt.f-cairo{font-family:"Cairo","Segoe UI",sans-serif}
.rcpt.s-small{font-size:11px}
.rcpt.s-small .nm{font-size:14px}
.rcpt.s-small .row.total{font-size:14px}
.rcpt.s-large{font-size:14px}
.rcpt.s-large .nm{font-size:18px}
.rcpt.s-large .row.total{font-size:18px}
.rcpt.p58{width:219px;padding:14px 10px}
.rcpt .rlogo{max-width:130px;max-height:72px;object-fit:contain;filter:grayscale(1) contrast(1.2)}
.rcpt .tag{font-style:italic}
.rcpt .promo{font-weight:700}
.rcpt .dash.sep-dots{border-top:2px dotted #777}
.rcpt .dash.sep-solid{border-top:1.5px solid #222}
.rcpt .sepstars{text-align:center;color:#444;font-size:9px;letter-spacing:2px;margin:7px 0;user-select:none}
.rcpt .row.total.inv-total{background:#111;color:#fff;padding:6px 10px;border-radius:4px;margin:2px -4px}
.rcpt.sp-compact{line-height:1.28}
.rcpt.sp-compact .dash,.rcpt.sp-compact .sepstars{margin:5px 0}
.rcpt.sp-relaxed{line-height:1.75}
.rcpt.sp-relaxed .dash,.rcpt.sp-relaxed .sepstars{margin:12px 0}
.rcpt.hs-big .nm{font-size:21px;letter-spacing:1px;text-transform:uppercase}
.rcpt.hs-boxed .nm{display:inline-block;border:2px solid #111;padding:3px 14px;margin:2px auto 4px}
.rcpt.hs-boxed{text-align:center}
.rcpt.hs-boxed>:not(.c):not(.dash):not(.sepstars):not(table):not(.stamp){text-align:initial}
.rcpt.fr-box{border:2px solid #111!important}
.rcpt.fr-double{border:1px solid #111!important;outline:1px solid #111;outline-offset:-5px}
.rcpt.ink-bold{font-weight:700}
.rcpt.ink-bold .sm,.rcpt.ink-bold .xs{font-weight:600}
.rcpt.ls-small .rlogo{max-width:80px;max-height:44px}
.rcpt.ls-large .rlogo{max-width:190px;max-height:110px}
.rcpt{position:relative}
.rcpt .stamp{position:absolute;left:50%;top:52%;translate:-50% -50%;rotate:-12deg;border:2px double #444;border-radius:7px;padding:3px 12px;font-weight:900;font-size:15px;letter-spacing:2px;color:#444;opacity:.82;pointer-events:none;z-index:5;white-space:nowrap}
.rcpt .stamp.paid{color:#1b5e20;border-color:#1b5e20}
.rcpt .ritems{width:100%;border-collapse:collapse;margin:2px 0}
.rcpt .ritems th{font-size:.82em;text-align:start;border-top:1px solid #111;border-bottom:1px solid #111;padding:3px 2px}
.rcpt .ritems td{padding:3px 2px;vertical-align:top;border-bottom:1px dotted #bbb}
.rcpt .ritems tr:last-child td{border-bottom:none}
.rcpt .ritems .tq{text-align:center;width:14%;white-space:nowrap}
.rcpt .ritems .tp{text-align:end;width:20%;font-variant-numeric:tabular-nums;white-space:nowrap}
.rcpt .qrimg{display:block;margin:6px auto 2px;image-rendering:pixelated}
.rcpt .qrimg.qr-small{width:86px}
.rcpt .qrimg.qr-normal{width:116px}
.rcpt .qrimg.qr-large{width:152px}
.rcpt.p58 .qrimg.qr-small{width:70px}
.rcpt.p58 .qrimg.qr-normal{width:92px}
.rcpt.p58 .qrimg.qr-large{width:118px}
.rcpt{direction:ltr}
.rcpt .rprint{font-weight:900;font-size:15px;letter-spacing:1.5px;border:2px solid #111;border-radius:4px;padding:3px 6px;margin:0 0 8px}
""";

    /// <param name="itemName">A product's name in the receipt's own language, when the shop typed one; null = as sold.</param>
    public static string Build(OrderDto order, StoreProfile store, ReceiptDesignDto d, bool reprint = false,
        Func<string, string>? itemName = null)
    {
        // The words of the receipt: English, English / Arabic, or the shop's own language
        // (Majed 2026-12-21: a shop asked for receipts in Russian or Tajik).
        var style = d.LabelStyle;
        string Lb(string en, string ar) => ReceiptText.Label(style, en, ar);
        string T(string en) => ReceiptText.T(style, en);
        string Pay(PaymentMethod m) => T(PayEn(m));
        string Item(string name) => itemName is null ? name : itemName(name);
        // Mixed payment: part of the total went through a second payment type.
        var split = order.SplitMethod is { } sm && order.SplitAmount is { } sa && sa > 0 && sa < order.Total
            ? (Method: sm, Amount: sa) : ((PaymentMethod Method, decimal Amount)?)null;
        var payName = split is { } sp ? $"{Pay(sp.Method)} + {Pay(order.PaymentMethod)}" : Pay(order.PaymentMethod);

        var b = new StringBuilder();
        var cls = $"rcpt mf-ascii f-{d.Font} s-{d.FontSize} sp-{d.Spacing} hs-{d.HeaderStyle} fr-{d.Frame} ink-{d.Ink} ls-{d.LogoSize}"
                + (d.PaperWidth == 58 ? " p58" : "");
        b.Append($"<div class=\"{cls}\">");

        // Asked for again by hand from the POS or the invoices page: the bill says so on top
        // (Majed 2026-11-18: "show in header title this is reprint").
        if (reprint)
            b.Append($"<div class=\"c rprint\">*** {Lb("REPRINT", "إعادة طباعة")} ***</div>");

        // stamp
        if (d.Stamp == "auto")
            b.Append($"<div class=\"stamp {(order.IsPaid ? "paid" : "cash")}\">{(order.IsPaid ? T("PAID") + " &#10004;" : payName)}</div>");

        // logo
        if (!string.IsNullOrEmpty(d.Logo))
            b.Append($"<div class=\"c\"><img class=\"rlogo\" src=\"{d.Logo}\" alt=\"\"></div>");

        b.Append($"<div class=\"c nm\">{Enc(store.Name)}</div>");
        if (!string.IsNullOrWhiteSpace(d.HeaderMessage))
            b.Append($"<div class=\"c sm tag\">{Enc(d.HeaderMessage!)}</div>");
        if (d.ShowAddress)
        {
            b.Append($"<div class=\"c sm\">{Enc(store.Area)} &middot; {Enc(store.Street)}</div>");
            b.Append($"<div class=\"c sm\">{T("Tel")}: <span>{Enc(store.Phone)}</span> &middot; Muscat, Oman</div>");
        }
        if (d.ShowVat && (store.CrNumber.Length > 0 || store.VatNumber.Length > 0))
        {
            var reg = (store.CrNumber.Length > 0 ? $"CR No: {Enc(store.CrNumber)}" : "")
                    + (store.CrNumber.Length > 0 && store.VatNumber.Length > 0 ? " &middot; " : "")
                    + (store.VatNumber.Length > 0 ? $"VAT No: {Enc(store.VatNumber)}" : "");
            b.Append($"<div class=\"c xs\">{reg}</div>");
        }
        b.Append(Sep(d));

        // No "TAX INVOICE" heading (Majed 2026-10-24: "remove this"); the order rows follow the separator.
        Row(b, Lb("Order", "الطلب"), $"<b>{Enc(order.Number)}</b>");
        Row(b, Lb("Receipt #", "رقم الإيصال"), order.Id.ToString("D6"));
        Row(b, Lb("Date", "التاريخ"), order.PlacedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        Row(b, Lb("Type", "النوع"), $"{Lb(TypeEn(order), TypeAr(order))} {TypeIcon(order)}");
        if (order.TableName is { Length: > 0 })
            Row(b, Lb("Table", "الطاولة"), $"<b>{Enc(order.TableName!)}</b>");
        // Who registered the invoice at the till (Majed 2026-12-20).
        if (order.RegisteredBy is { Length: > 0 })
            Row(b, Lb("Cashier", "الكاشير"), $"<b>{Enc(order.RegisteredBy)}</b>");
        b.Append(Sep(d));

        Row(b, Lb("Customer", "العميل"), $"<b>{Enc(order.CustomerName)}</b>");
        if (order.CustomerPhone is { Length: > 0 } ph && ph.Trim('0', ' ', '-').Length > 0)
            Row(b, Lb("Phone", "الهاتف"), Enc(order.CustomerPhone));
        if (IsDelivery(order) && !string.IsNullOrWhiteSpace(order.DeliveryAddress))
            b.Append($"<div class=\"wrap sm\">{Enc(order.DeliveryAddress)}</div>");
        if (d.ShowCourier && order.DriverName is not null)
        {
            Row(b, Lb("Courier", "المندوب"), $"<b>{Enc(order.DriverName)}</b>");
            if (order.DriverPlate is not null) Row(b, Lb("Plate", "اللوحة"), $"<b>{Enc(order.DriverPlate)}</b>");
        }
        b.Append(Sep(d));

        if (d.ItemStyle == "table")
        {
            b.Append("<table class=\"ritems\"><thead><tr>");
            b.Append($"<th>{Lb("ITEM", "الصنف")}</th><th class=\"tq\">{Lb("QTY", "كمية")}</th><th class=\"tp\">{Lb("PRICE", "السعر")}</th><th class=\"tp\">{Lb("AMT", "المبلغ")}</th>");
            b.Append("</tr></thead><tbody>");
            foreach (var it in order.Items)
            {
                b.Append("<tr><td>").Append(Enc(Item(Measures.Plain(it.Name, it.Measure, it.Unit))));
                if (!string.IsNullOrWhiteSpace(it.Notes)) b.Append($"<div class=\"inote\">* {Enc(it.Notes!)}</div>");
                b.Append("</td>");
                // The real amount and the price of one: 1.5 at 2.000, not "1" at 3.000 (Majed 2026-12-21).
                b.Append($"<td class=\"tq\">{Measures.Qty(it.Quantity, it.Measure, it.Unit)}</td>");
                b.Append($"<td class=\"tp\">{Measures.PerUnit(it.UnitPrice, it.Measure).ToString("0.000", CultureInfo.InvariantCulture)}</td>");
                b.Append($"<td class=\"tp\">{(it.UnitPrice * it.Quantity).ToString("0.000", CultureInfo.InvariantCulture)}</td></tr>");
            }
            b.Append("</tbody></table>");
        }
        else
        {
            foreach (var it in order.Items)
            {
                b.Append($"<div class=\"item\"><span class=\"q\">{Measures.Times(it.Quantity, it.Measure, it.Unit)}</span><span class=\"n\">{Enc(Item(Measures.Plain(it.Name, it.Measure, it.Unit)))}</span><span class=\"p\">{Rial(it.UnitPrice * it.Quantity)}</span></div>");
                if (!string.IsNullOrWhiteSpace(it.Notes)) b.Append($"<div class=\"inote\">* {Enc(it.Notes!)}</div>");
            }
        }
        b.Append(Sep(d));

        Row(b, Lb("Items", "العناصر"), Measures.Num(order.Items.Sum(i => Measures.Pieces(i.Quantity, i.Measure, i.Unit))));
        Row(b, Lb("Subtotal", "المجموع"), Rial(order.Subtotal));
        if (order.DeliveryFee > 0) Row(b, Lb("Delivery", "التوصيل"), Rial(order.DeliveryFee));
        if (order.ServiceFee > 0) Row(b, Lb("Service", "الخدمة"), Rial(order.ServiceFee));
        if (order.TaxAmount > 0)
            Row(b, style == "bilingual" ? Lb($"VAT {order.TaxPercent:0.#}%", $"الضريبة {order.TaxPercent:0.#}٪") : $"{T("VAT")} {order.TaxPercent:0.#}%", Rial(order.TaxAmount));
        if (order.Discount > 0) Row(b, Lb("Discount", "الخصم"), "-" + Rial(order.Discount));
        b.Append(Sep(d));
        b.Append($"<div class=\"row total {(d.TotalStyle == "invert" ? "inv-total" : "")}\"><span>{Lb("TOTAL", "الإجمالي")}</span><span>{Rial(order.Total)}</span></div>");
        if (IsOpenBill(order) && order.PaymentRef != OpenBillPickedRef)
        {
            // The table is still open and nobody knows yet how it will be paid: no payment type.
            b.Append($"<div class=\"c pay\">*** {Lb("OPEN BILL — NOT PAID", "فاتورة مفتوحة — غير مدفوعة")} ***</div>");
        }
        else
        {
            if (split is { } part)
            {
                // Mixed payment: each payment type on its own row, with what it took.
                Row(b, Lb("Payment", "الدفع"), "");
                Row(b, Lb(PayEn(part.Method), PayAr(part.Method)), Rial(part.Amount));
                Row(b, Lb(PayEn(order.PaymentMethod), PayAr(order.PaymentMethod)), Rial(order.Total - part.Amount));
            }
            else Row(b, Lb("Payment", "الدفع"), Lb(PayEn(order.PaymentMethod), PayAr(order.PaymentMethod)));
            b.Append($"<div class=\"c pay\">{(order.IsPaid ? $"*** {T("PAID")} &mdash; {payName} ***" : $"*** {payName} &mdash; {T("COLLECT")} {Money(order.Total)} ***")}</div>");
        }

        if (!string.IsNullOrWhiteSpace(order.Notes))
        {
            b.Append(Sep(d));
            b.Append($"<div class=\"wrap sm\">{Lb("Note", "ملاحظة")}: {Enc(order.Notes!)}</div>");
        }

        if (d.ShowBarcode)
        {
            b.Append(Sep(d));
            b.Append("<div class=\"bar\"></div>");
            b.Append($"<div class=\"c xs mono\">*{Enc(order.Number)}*</div>");
        }
        // No QR on an open table's bill: it is not an invoice yet, there is nothing to verify.
        if (d.ShowQr && !IsOpenBill(order) && Qr(order, store, d) is { } qr)
        {
            b.Append($"<div class=\"c\"><img class=\"qrimg qr-{d.QrSize}\" src=\"{qr}\" alt=\"QR\"></div>");
            b.Append($"<div class=\"c xs\">{Enc(T(QrCaption(d)))}</div>");
            if (d.QrMode == "verify") b.Append($"<div class=\"c xs mono\">{Enc(BillCode.For(order.Id))}</div>");
        }
        b.Append(Sep(d));
        b.Append($"<div class=\"c sm\">{Enc(string.IsNullOrWhiteSpace(d.FooterMessage) ? T("Thank you — see you soon!") : d.FooterMessage!)}</div>");
        if (!string.IsNullOrWhiteSpace(d.Promo)) b.Append($"<div class=\"c sm promo\">{Enc(d.Promo!)}</div>");
        b.Append($"<div class=\"c sm\">{Enc(T("Keep this receipt for your order."))}</div>");
        b.Append("<div class=\"c nm2\">OrderOrange</div>");
        b.Append($"<div class=\"c xs\">{T("Printed")} {DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}</div>");
        b.Append("</div>");

        return "<!doctype html><html><head><meta charset=\"utf-8\">"
             + "<style>*{box-sizing:border-box}html,body{margin:0;padding:0;background:#fff}"
             + "@media print{@page{margin:0}.rcpt{border:none!important;border-radius:0;margin:0}}"
             + Css + "</style></head><body>" + b + "</body></html>";
    }

    // ---------- helpers (mirror ReceiptView.razor) ----------

    private static void Row(StringBuilder b, string left, string right) =>
        b.Append($"<div class=\"row\"><span>{left}</span><span>{right}</span></div>");

    private static string Sep(ReceiptDesignDto d) => d.Separator == "stars"
        ? "<div class=\"sepstars\">✱ ✱ ✱ ✱ ✱ ✱ ✱ ✱</div>"
        : $"<div class=\"dash sep-{d.Separator}\"></div>";

    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Amount(decimal v)
    {
        var t = v.ToString("0.000", CultureInfo.InvariantCulture);
        if (!t.Contains('.')) return t;
        t = t.TrimEnd('0').TrimEnd('.');
        return t.Length == 0 || t == "-" ? "0" : t;
    }
    private static string Rial(decimal v) => $"{Amount(v)} {RialSvg}";
    private static string Money(decimal v) => $"{Amount(v)} OMR";

    /// <summary>
    /// Marks the running bill of a table that is still open (the till wraps the open table as an
    /// order only to reuse this layout). Such a bill has no payment type and no QR
    /// (Majed 2026-12-20: "when table open user not know payment type", "open table not have qr").
    /// </summary>
    public const string OpenBillRef = "OPEN-BILL";
    /// <summary>The same open bill, when the cashier already picked how it will be paid: the type is printed.</summary>
    public const string OpenBillPickedRef = "OPEN-BILL-PICKED";
    private static bool IsOpenBill(OrderDto o) => !o.IsPaid && (o.PaymentRef == OpenBillRef || o.PaymentRef == OpenBillPickedRef);

    private static bool IsDineIn(OrderDto o) => o.TableName is { Length: > 0 }
        || o.DeliveryAddress?.StartsWith("Dine-in", StringComparison.OrdinalIgnoreCase) == true;
    private static bool IsCounter(OrderDto o) => !IsDineIn(o) && o.DeliveryAddress?.Equals("Counter", StringComparison.OrdinalIgnoreCase) == true;
    private static bool IsDelivery(OrderDto o) => !IsDineIn(o) && !IsCounter(o) && o.OrderType == OrderType.Delivery;

    private static string TypeEn(OrderDto o) => IsDineIn(o) ? "DINE-IN" : IsCounter(o) ? "COUNTER" : IsDelivery(o) ? "DELIVERY" : "PICKUP";
    private static string TypeAr(OrderDto o) => IsDineIn(o) ? "محلي" : IsCounter(o) ? "كاونتر" : IsDelivery(o) ? "توصيل" : "استلام";
    private static string TypeIcon(OrderDto o) => IsDineIn(o) ? "\U0001F37D️" : IsCounter(o) ? "\U0001F9FE" : IsDelivery(o) ? "\U0001F6F5" : "\U0001F3EA";

    private static string PayEn(PaymentMethod m) => m switch
    { PaymentMethod.CardOnline => "ONLINE", PaymentMethod.CardOnDelivery => "CARD", PaymentMethod.MobileTransfer => "MOBILE TRANSFER", _ => "CASH" };
    private static string PayAr(PaymentMethod m) => m switch
    { PaymentMethod.CardOnline => "أونلاين", PaymentMethod.CardOnDelivery => "بطاقة", PaymentMethod.MobileTransfer => "تحويل عبر الهاتف", _ => "نقداً" };

    private static string QrCaption(ReceiptDesignDto d) => !string.IsNullOrWhiteSpace(d.QrCaption)
        ? d.QrCaption! : d.QrMode == "verify" ? "Scan to verify this bill" : "Scan me";

    private static string? Qr(OrderDto order, StoreProfile store, ReceiptDesignDto d)
    {
        try
        {
            var link = d.QrMode switch
            {
                "link" when !string.IsNullOrWhiteSpace(d.QrLink) => d.QrLink!,
                "store" => $"{store.ClientUrl.TrimEnd('/')}/restaurant/{store.Id}",
                _ => BillCode.LinkFor(order.Id, store.ClientUrl),
            };
            var dots = d.QrSize switch { "small" => 3, "large" => 6, _ => 4 };
            return QrDataUri(link, dots);
        }
        catch { return null; }
    }

    /// <summary>A QR as a PNG data URI, for any HTML the till renders.</summary>
    public static string QrDataUri(string text, int dots = 4)
    {
        using var gen = new QRCoder.QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(dots);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}

namespace OrderOrange.Shared;

/// <summary>
/// The words a customer receipt prints on its own, in the language the shop picked in the
/// invoice designer (Majed 2026-12-21: a shop asked for receipts in Russian or Tajik).
/// LabelStyle: "en" = English, "bilingual" = English / Arabic, or one of <see cref="Languages"/>
/// = that language alone. Every renderer asks by the English text, so a word missing from a
/// table prints in English instead of failing.
/// </summary>
public static class ReceiptText
{
    /// <summary>The label languages besides English, as the designer offers them. "tg" (Tajik)
    /// is a receipt language only: the screens do not have it.</summary>
    public static readonly (string Code, string Name)[] Languages =
    [
        ("ar", "العربية"), ("fa", "فارسی"), ("tr", "Türkçe"), ("ur", "اردو"), ("hi", "हिन्दी"),
        ("de", "Deutsch"), ("es", "Español"), ("fr", "Français"), ("it", "Italiano"), ("ja", "日本語"),
        ("pt", "Português"), ("ru", "Русский"), ("tg", "Тоҷикӣ"), ("zh", "中文"),
    ];

    /// <summary>True for a LabelStyle the server may store.</summary>
    public static bool IsStyle(string? style) =>
        style is "en" or "bilingual" || (style is not null && Tables.ContainsKey(style));

    /// <summary>A label: English, "English / Arabic", or the shop's language.</summary>
    public static string Label(string? style, string en, string ar) =>
        style == "bilingual" ? $"{en} / {ar}" : T(style, en);

    /// <summary>The English text in the receipt's language; English when there is no such word.</summary>
    public static string T(string? style, string en) =>
        style is not null && Tables.TryGetValue(style, out var table) && table.TryGetValue(en, out var word) ? word : en;

    // The English texts, in the order every table below follows.
    private static readonly string[] Keys =
    [
        "REPRINT", "Order", "Receipt #", "Date", "Type", "Table", "Cashier", "Customer", "Phone", "Courier", "Plate",
        "ITEM", "QTY", "PRICE", "AMT", "Items", "Subtotal", "Delivery", "Service", "VAT", "Discount", "TOTAL",
        "Payment", "Note", "OPEN BILL — NOT PAID", "DINE-IN", "COUNTER", "DELIVERY", "PICKUP",
        "CASH", "CARD", "ONLINE", "MOBILE TRANSFER", "PAID", "COLLECT",
        "Thank you — see you soon!", "Keep this receipt for your order.", "Printed", "Tel",
        "Scan to verify this bill", "Scan me",
    ];

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new()
    {
        ["ar"] = Table(
            "إعادة طباعة", "الطلب", "رقم الإيصال", "التاريخ", "النوع", "الطاولة", "الكاشير", "العميل", "الهاتف", "المندوب", "اللوحة",
            "الصنف", "كمية", "السعر", "المبلغ", "العناصر", "المجموع", "التوصيل", "الخدمة", "الضريبة", "الخصم", "الإجمالي",
            "الدفع", "ملاحظة", "فاتورة مفتوحة — غير مدفوعة", "محلي", "كاونتر", "توصيل", "استلام",
            "نقداً", "بطاقة", "أونلاين", "تحويل عبر الهاتف", "مدفوع", "المطلوب",
            "شكراً لكم — نراكم قريباً!", "احتفظ بهذا الإيصال.", "طُبع", "هاتف",
            "امسح للتحقق من الفاتورة", "امسح الرمز"),
        ["fa"] = Table(
            "چاپ مجدد", "سفارش", "شماره رسید", "تاریخ", "نوع", "میز", "صندوقدار", "مشتری", "تلفن", "پیک", "پلاک",
            "کالا", "تعداد", "قیمت", "مبلغ", "تعداد اقلام", "جمع جزء", "هزینه ارسال", "خدمات", "مالیات", "تخفیف", "جمع کل",
            "پرداخت", "یادداشت", "فاکتور باز — پرداخت نشده", "سالن", "پیشخوان", "ارسال", "تحویل حضوری",
            "نقدی", "کارت", "آنلاین", "انتقال موبایلی", "پرداخت شد", "قابل پرداخت",
            "سپاس — به امید دیدار!", "این رسید را نگه دارید.", "چاپ", "تلفن",
            "برای تأیید فاکتور اسکن کنید", "اسکن کنید"),
        ["ur"] = Table(
            "دوبارہ پرنٹ", "آرڈر", "رسید نمبر", "تاریخ", "قسم", "میز", "کیشیئر", "گاہک", "فون", "کوریئر", "نمبر پلیٹ",
            "آئٹم", "تعداد", "قیمت", "رقم", "اشیاء", "ذیلی کل", "ڈیلیوری", "سروس", "ٹیکس", "رعایت", "کل",
            "ادائیگی", "نوٹ", "کھلا بل — ادا نہیں ہوا", "ڈائن اِن", "کاؤنٹر", "ڈیلیوری", "پک اپ",
            "نقد", "کارڈ", "آن لائن", "موبائل ٹرانسفر", "ادا شدہ", "وصول کریں",
            "شکریہ — پھر ملیں گے!", "یہ رسید سنبھال کر رکھیں۔", "پرنٹ", "فون",
            "بل کی تصدیق کے لیے اسکین کریں", "اسکین کریں"),
        ["hi"] = Table(
            "दोबारा प्रिंट", "ऑर्डर", "रसीद नं.", "तारीख", "प्रकार", "टेबल", "कैशियर", "ग्राहक", "फ़ोन", "कूरियर", "गाड़ी नंबर",
            "आइटम", "मात्रा", "दाम", "राशि", "कुल आइटम", "उप-योग", "डिलीवरी", "सेवा", "टैक्स", "छूट", "कुल",
            "भुगतान", "नोट", "खुला बिल — भुगतान बाकी", "डाइन-इन", "काउंटर", "डिलीवरी", "पिकअप",
            "नकद", "कार्ड", "ऑनलाइन", "मोबाइल ट्रांसफ़र", "भुगतान हुआ", "वसूल करें",
            "धन्यवाद — फिर मिलेंगे!", "यह रसीद संभाल कर रखें।", "प्रिंट", "फ़ोन",
            "बिल जाँचने के लिए स्कैन करें", "स्कैन करें"),
        ["tr"] = Table(
            "TEKRAR BASKI", "Sipariş", "Fiş No", "Tarih", "Tür", "Masa", "Kasiyer", "Müşteri", "Telefon", "Kurye", "Plaka",
            "ÜRÜN", "ADET", "FİYAT", "TUTAR", "Kalem", "Ara toplam", "Teslimat", "Servis", "KDV", "İndirim", "TOPLAM",
            "Ödeme", "Not", "AÇIK HESAP — ÖDENMEDİ", "MASADA", "KASA", "TESLİMAT", "GEL AL",
            "NAKİT", "KART", "ONLINE", "MOBİL TRANSFER", "ÖDENDİ", "TAHSİL ET",
            "Teşekkürler — yine bekleriz!", "Bu fişi saklayın.", "Yazdırıldı", "Tel",
            "Fişi doğrulamak için tarayın", "Tarayın"),
        ["de"] = Table(
            "NACHDRUCK", "Bestellung", "Beleg-Nr.", "Datum", "Art", "Tisch", "Kassierer", "Kunde", "Telefon", "Kurier", "Kennzeichen",
            "ARTIKEL", "MENGE", "PREIS", "BETRAG", "Artikel", "Zwischensumme", "Lieferung", "Service", "MwSt.", "Rabatt", "SUMME",
            "Zahlung", "Hinweis", "OFFENE RECHNUNG — NICHT BEZAHLT", "IM HAUS", "THEKE", "LIEFERUNG", "ABHOLUNG",
            "BAR", "KARTE", "ONLINE", "MOBILE ÜBERWEISUNG", "BEZAHLT", "KASSIEREN",
            "Vielen Dank — bis bald!", "Bitte bewahren Sie diesen Beleg auf.", "Gedruckt", "Tel",
            "Zum Prüfen der Rechnung scannen", "Scannen"),
        ["es"] = Table(
            "REIMPRESIÓN", "Pedido", "Recibo n.º", "Fecha", "Tipo", "Mesa", "Cajero", "Cliente", "Teléfono", "Repartidor", "Matrícula",
            "ARTÍCULO", "CANT.", "PRECIO", "IMPORTE", "Artículos", "Subtotal", "Envío", "Servicio", "IVA", "Descuento", "TOTAL",
            "Pago", "Nota", "CUENTA ABIERTA — NO PAGADA", "EN MESA", "MOSTRADOR", "ENTREGA", "RECOGIDA",
            "EFECTIVO", "TARJETA", "EN LÍNEA", "TRANSFERENCIA MÓVIL", "PAGADO", "COBRAR",
            "¡Gracias — hasta pronto!", "Conserve este recibo.", "Impreso", "Tel",
            "Escanee para verificar esta cuenta", "Escanéame"),
        ["fr"] = Table(
            "RÉIMPRESSION", "Commande", "Reçu n°", "Date", "Type", "Table", "Caissier", "Client", "Téléphone", "Livreur", "Plaque",
            "ARTICLE", "QTÉ", "PRIX", "MONTANT", "Articles", "Sous-total", "Livraison", "Service", "TVA", "Remise", "TOTAL",
            "Paiement", "Note", "ADDITION OUVERTE — NON PAYÉE", "SUR PLACE", "COMPTOIR", "LIVRAISON", "À EMPORTER",
            "ESPÈCES", "CARTE", "EN LIGNE", "VIREMENT MOBILE", "PAYÉ", "À ENCAISSER",
            "Merci — à bientôt !", "Conservez ce reçu.", "Imprimé", "Tél",
            "Scannez pour vérifier ce reçu", "Scannez-moi"),
        ["it"] = Table(
            "RISTAMPA", "Ordine", "Ricevuta n.", "Data", "Tipo", "Tavolo", "Cassiere", "Cliente", "Telefono", "Corriere", "Targa",
            "ARTICOLO", "Q.TÀ", "PREZZO", "IMPORTO", "Articoli", "Subtotale", "Consegna", "Servizio", "IVA", "Sconto", "TOTALE",
            "Pagamento", "Nota", "CONTO APERTO — NON PAGATO", "AL TAVOLO", "BANCO", "CONSEGNA", "ASPORTO",
            "CONTANTI", "CARTA", "ONLINE", "BONIFICO MOBILE", "PAGATO", "DA INCASSARE",
            "Grazie — a presto!", "Conservi questa ricevuta.", "Stampato", "Tel",
            "Scansiona per verificare il conto", "Scansionami"),
        ["ja"] = Table(
            "再印刷", "注文", "レシート番号", "日付", "種別", "テーブル", "担当", "お客様", "電話", "配達員", "ナンバー",
            "品名", "数量", "単価", "金額", "点数", "小計", "配達料", "サービス料", "税", "割引", "合計",
            "お支払い", "メモ", "未会計 — お支払い前", "店内", "カウンター", "配達", "持ち帰り",
            "現金", "カード", "オンライン", "モバイル送金", "支払済", "ご請求",
            "ありがとうございました — またお越しください", "このレシートを保管してください。", "印刷", "電話",
            "スキャンして伝票を確認", "スキャンしてください"),
        ["pt"] = Table(
            "REIMPRESSÃO", "Pedido", "Recibo n.º", "Data", "Tipo", "Mesa", "Caixa", "Cliente", "Telefone", "Entregador", "Matrícula",
            "ARTIGO", "QTD", "PREÇO", "VALOR", "Itens", "Subtotal", "Entrega", "Serviço", "IVA", "Desconto", "TOTAL",
            "Pagamento", "Nota", "CONTA ABERTA — NÃO PAGA", "NA MESA", "BALCÃO", "ENTREGA", "RECOLHA",
            "DINHEIRO", "CARTÃO", "ONLINE", "TRANSFERÊNCIA MÓVEL", "PAGO", "COBRAR",
            "Obrigado — até breve!", "Guarde este recibo.", "Impresso", "Tel",
            "Digitalize para verificar a conta", "Digitalize"),
        ["ru"] = Table(
            "ПОВТОРНАЯ ПЕЧАТЬ", "Заказ", "Чек №", "Дата", "Тип", "Стол", "Кассир", "Клиент", "Телефон", "Курьер", "Номер авто",
            "ТОВАР", "КОЛ-ВО", "ЦЕНА", "СУММА", "Позиций", "Подытог", "Доставка", "Сервис", "НДС", "Скидка", "ИТОГО",
            "Оплата", "Примечание", "ОТКРЫТЫЙ СЧЁТ — НЕ ОПЛАЧЕН", "В ЗАЛЕ", "КАССА", "ДОСТАВКА", "САМОВЫВОЗ",
            "НАЛИЧНЫЕ", "КАРТА", "ОНЛАЙН", "МОБИЛЬНЫЙ ПЕРЕВОД", "ОПЛАЧЕНО", "К ОПЛАТЕ",
            "Спасибо — ждём вас снова!", "Сохраняйте чек.", "Напечатано", "Тел",
            "Сканируйте для проверки чека", "Сканируйте"),
        ["tg"] = Table(
            "ЧОПИ ТАКРОРӢ", "Фармоиш", "Чек №", "Сана", "Навъ", "Миз", "Хазинадор", "Муштарӣ", "Телефон", "Расонанда", "Рақами мошин",
            "НОМГӮЙ", "МИҚДОР", "НАРХ", "МАБЛАҒ", "Шумора", "Ҷамъи мобайнӣ", "Расонидан", "Хизматрасонӣ", "ААИ", "Тахфиф", "ҲАМАГӢ",
            "Пардохт", "Эзоҳ", "ҲИСОБИ КУШОДА — ПАРДОХТ НАШУДААСТ", "ДАР ТОЛОР", "КАССА", "РАСОНИДАН", "ГИРИФТАН",
            "НАҚД", "КОРТ", "ОНЛАЙН", "ИНТИҚОЛИ МОБИЛӢ", "ПАРДОХТ ШУД", "БАРОИ ПАРДОХТ",
            "Ташаккур — боз биёед!", "Чекро нигоҳ доред.", "Чоп шуд", "Тел",
            "Барои тафтиши чек скан кунед", "Скан кунед"),
        ["zh"] = Table(
            "重新打印", "订单", "小票号", "日期", "类型", "桌号", "收银员", "顾客", "电话", "配送员", "车牌",
            "品名", "数量", "单价", "金额", "件数", "小计", "配送费", "服务费", "税", "折扣", "合计",
            "支付方式", "备注", "未结账单 — 未付款", "堂食", "柜台", "外送", "自取",
            "现金", "刷卡", "在线", "手机转账", "已付款", "待收款",
            "谢谢惠顾 — 欢迎再来", "请保留此小票。", "打印时间", "电话",
            "扫码验证账单", "扫一扫"),
    };

    private static Dictionary<string, string> Table(params string[] words)
    {
        if (words.Length != Keys.Length)
            throw new InvalidOperationException($"A receipt language has {words.Length} words, {Keys.Length} expected.");
        var table = new Dictionary<string, string>(Keys.Length);
        for (var i = 0; i < Keys.Length; i++) table[Keys[i]] = words[i];
        return table;
    }
}

/* OrderOrange — the tablet page for old browsers.
   Plain ES5 and jQuery 1.12: no arrow functions, no let/const, no template strings, no
   fetch, no Promise, no Array.find. Everything talks to the same API the partner app uses.
   The token lives in localStorage; a 401 anywhere sends the tablet back to the sign-in.

   Speed (v22, Majed 2026-12-20 "make it very more fast"):
   - the menu is kept in localStorage and drawn at once; the server's copy replaces it
     quietly when it differs. Nothing waits on the network before the first screen.
   - pictures are ordinary small JPEG files (api/media/dish/{id}/small.jpg?v=stamp) that
     the browser keeps, and only the cards on screen ask for theirs. It used to pull every
     group's full photos inside JSON at start: 26 MB for a menu of 140 dishes.
   - cards and order lines are written as one piece of HTML, in batches, instead of one
     jQuery object per card; the order's lines are drawn only while its sheet is open.
   - one request for the store's details instead of two, tables only when asked for. */
(function ($) {
  'use strict';

  var API = (function () {
    var m = /[?&]api=([^&]+)/.exec(window.location.search);
    var base = m ? decodeURIComponent(m[1]) : 'https://api.orderorange.com/';
    return base.charAt(base.length - 1) === '/' ? base : base + '/';
  })();

  // ---------------------------------------------------------------- words
  var T = {
    en: { ingredients: 'Ingredients', popular: 'Popular', lang: 'Language', loginSub: 'Tablet for the floor', user: 'Username or email', pass: 'Password', signIn: 'Sign in',
      pickStore: 'Which business?', switchStore: 'Switch business', logout: 'Sign out', whereIs: 'Where is this order?', walkIn: 'Walk-in / Takeaway',
      tables: 'Tables', seats: 'seats', busy: 'occupied', order: 'Order', tapDish: 'Tap a dish to add it.',
      total: 'Total', sendKitchen: 'Send to kitchen', paidCash: 'Paid · cash', paidCard: 'Paid · card', clear: 'Clear',
      sent: 'Sent', newOrder: 'New order', wait: 'Please wait…', search: 'Search dishes…', orderNote: 'Note for the kitchen (optional)',
      all: 'All', badLogin: 'Wrong username or password.', offline: 'No connection. Try again.', noStore: 'This account has no business.',
      noMenu: 'The menu is empty.', noHits: 'Nothing like that on the menu.', lineNote: 'Note for this dish (e.g. no onion):', table: 'Table', takeaway: 'Takeaway',
      sentTo: 'sent to the kitchen', paid: 'paid', unpaid: 'to be paid', empty: 'Add something first.', viewOrder: 'View order',
      customer: 'Customer', noCustomer: 'Walk-in', noCustomerSub: 'No customer on this order', searchCust: 'Name or phone…',
      addCustomer: 'Add a new customer', name: 'Name', phone: 'Phone', save: 'Save and use', needName: 'Name and phone, please.',
      noMatch: 'Nobody matches. Add them below.', items: 'items', results: 'results', note: 'Note', addNote: 'Add a note', notePh: 'e.g. no onion, extra spicy…', done: 'Done', clearOrder: 'Clear order', clearSure: 'Tap again to clear the order', open: 'Open', openInvoices: 'Open invoices', noOpen: 'No open invoices right now.', editing: 'Editing', stopEdit: 'Stop editing', saveChanges: 'Save changes', saved: 'Invoice updated', itemsN: 'items', unpaid: 'unpaid', addToOrder: 'Add to order', zoomHint: 'Tap the picture to zoom', pickSub: 'Choose where this tablet works today', noteChips: ['No onion', 'No ice', 'Extra spicy', 'Less spicy', 'Well done', 'Extra sauce', 'No sugar', 'Takeaway box'] },
    ar: { ingredients: 'المكونات', popular: 'الأكثر طلباً', lang: 'اللغة', loginSub: 'جهاز الصالة', user: 'اسم المستخدم أو البريد', pass: 'كلمة المرور', signIn: 'دخول',
      pickStore: 'أي نشاط؟', switchStore: 'تبديل النشاط', logout: 'خروج', whereIs: 'أين هذا الطلب؟', walkIn: 'زبون عابر / سفري',
      tables: 'الطاولات', seats: 'مقاعد', busy: 'مشغولة', order: 'الطلب', tapDish: 'اضغط على طبق لإضافته.',
      total: 'الإجمالي', sendKitchen: 'إرسال إلى المطبخ', paidCash: 'مدفوع · نقداً', paidCard: 'مدفوع · بطاقة', clear: 'مسح',
      sent: 'تم الإرسال', newOrder: 'طلب جديد', wait: 'انتظر من فضلك…', search: 'ابحث عن طبق…', orderNote: 'ملاحظة للمطبخ (اختياري)',
      all: 'الكل', badLogin: 'اسم المستخدم أو كلمة المرور غير صحيحة.', offline: 'لا يوجد اتصال. حاول مرة أخرى.', noStore: 'لا يوجد نشاط لهذا الحساب.',
      noMenu: 'القائمة فارغة.', noHits: 'لا شيء مشابه في القائمة.', lineNote: 'ملاحظة لهذا الطبق (مثلاً: بدون بصل):', table: 'طاولة', takeaway: 'سفري',
      sentTo: 'أُرسل إلى المطبخ', paid: 'مدفوع', unpaid: 'للدفع لاحقاً', empty: 'أضف شيئاً أولاً.', viewOrder: 'عرض الطلب',
      customer: 'الزبون', noCustomer: 'زبون عابر', noCustomerSub: 'بدون زبون على هذا الطلب', searchCust: 'الاسم أو الهاتف…',
      addCustomer: 'إضافة زبون جديد', name: 'الاسم', phone: 'الهاتف', save: 'حفظ واستخدام', needName: 'الاسم والهاتف من فضلك.',
      noMatch: 'لا أحد يطابق. أضفه بالأسفل.', items: 'أصناف', results: 'نتائج', note: 'ملاحظة', addNote: 'أضف ملاحظة', notePh: 'مثلاً: بدون بصل، حار زيادة…', done: 'تم', clearOrder: 'مسح الطلب', clearSure: 'اضغط مرة أخرى لمسح الطلب', open: 'المفتوحة', openInvoices: 'الفواتير المفتوحة', noOpen: 'لا فواتير مفتوحة الآن.', editing: 'تعديل', stopEdit: 'إيقاف التعديل', saveChanges: 'حفظ التعديلات', saved: 'تم تحديث الفاتورة', itemsN: 'أصناف', unpaid: 'غير مدفوعة', addToOrder: 'أضف إلى الطلب', zoomHint: 'اضغط على الصورة للتكبير', pickSub: 'اختر أين يعمل هذا الجهاز اليوم', noteChips: ['بدون بصل', 'بدون ثلج', 'حار زيادة', 'حار أقل', 'ناضج جيداً', 'صوص زيادة', 'بدون سكر', 'علبة سفري'] }
  };
  if (window.TABLET_T) for (var lc in window.TABLET_T) T[lc] = window.TABLET_T[lc];
  var LANGS = [['en', 'English'], ['ar', 'العربية'], ['fa', 'فارسی'], ['ur', 'اردو'], ['hi', 'हिन्दी'], ['tr', 'Türkçe'], ['de', 'Deutsch'],
    ['fr', 'Français'], ['es', 'Español'], ['it', 'Italiano'], ['pt', 'Português'], ['ru', 'Русский'], ['ja', '日本語'], ['zh', '中文']];
  var RTL = { ar: 1, fa: 1, ur: 1 };
  var lang = localStorage.getItem('oo.tablet.lang') || 'en';
  if (!T[lang]) lang = 'en';
  function langName(code) { for (var i = 0; i < LANGS.length; i++) if (LANGS[i][0] === code) return LANGS[i][1]; return code; }
  function t(k) { return (T[lang] && T[lang][k]) || T.en[k] || k; }
  function applyLang() {
    $('html').attr('lang', lang).attr('dir', RTL[lang] ? 'rtl' : 'ltr');
    $('.lang-cur').text(langName(lang)); $('.lang-code').text(lang.toUpperCase());
    $('#lang-list .lang-row').removeClass('on').filter('[data-lang="' + lang + '"]').addClass('on');
    $('[data-t]').each(function () { $(this).text(t($(this).attr('data-t'))); });
    $('[data-tp]').each(function () { $(this).attr('placeholder', t($(this).attr('data-tp'))); });
    localStorage.setItem('oo.tablet.lang', lang);
  }
  function nameOf(x) { return (x && x.names && x.names[lang]) || (x && x.name) || ''; }
  function descOf(x) { return (x && x.descriptions && x.descriptions[lang]) || (x && x.description) || ''; }

  // ---- icons (v25, Majed 2026-12-20 "some icons in old tablet not coming"). An old tablet
  // has no glyph for many emoji and symbols: the chair, the receipt, the power sign and the
  // magnifier came out blank. Every icon of the page is now a small drawing, and a dish or
  // shop emoji that this tablet cannot draw is replaced by one too.
  var SVG_OK = false;
  try { SVG_OK = !!(document.createElementNS && document.createElementNS('http://www.w3.org/2000/svg', 'svg').createSVGRect); } catch (e) { }
  var ICONS = {
    globe: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c3.2 3.2 3.2 14.8 0 18M12 3c-3.2 3.2-3.2 14.8 0 18"/>',
    shop: '<path d="M4 10v10h16V10M3 10l2-6h14l2 6H3zM10 20v-6h4v6"/>',
    power: '<path d="M12 3v9M6.3 6.8a8 8 0 1 0 11.4 0"/>',
    bag: '<path d="M5 8h14l-1 13H6L5 8zM9 8V6a3 3 0 0 1 6 0v2"/>',
    user: '<circle cx="12" cy="8" r="4"/><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7"/>',
    table: '<path d="M7 4v9h10V4M7 8h10M5 13h14M7 13v8M17 13v8"/>',
    receipt: '<path d="M6 3h12v18l-3-2-3 2-3-2-3 2V3zM9 8h6M9 12h6"/>',
    search: '<circle cx="11" cy="11" r="6.5"/><path d="M16 16l5 5"/>',
    cash: '<rect x="2.5" y="6" width="19" height="12" rx="2"/><circle cx="12" cy="12" r="2.5"/><path d="M6 10v4M18 10v4"/>',
    card: '<rect x="2.5" y="5" width="19" height="14" rx="2.5"/><path d="M2.5 10h19M6 15h4"/>',
    check: '<path d="M5 12.5l4.5 4.5L19 7.5"/>',
    zoom: '<path d="M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7"/>',
    dish: '<path d="M3 18h18M5 18a7 7 0 0 1 14 0M12 8v3"/><circle cx="12" cy="7" r="1"/>',
    star: '<path fill="currentColor" stroke="none" d="M12 3l2.7 5.6 6.1.8-4.5 4.3 1.1 6.1-5.4-2.9-5.4 2.9 1.1-6.1-4.5-4.3 6.1-.8z"/>',
    edit: '<path d="M4 20l1-4L16 5l3 3L8 19l-4 1zM14 7l3 3"/>',
    orange: '<circle cx="12" cy="13.5" r="8" fill="#FF7A1A" stroke="none"/><path d="M12 6.2c0-2.1 1.6-3.6 4.2-3.6 0 2.3-1.7 3.7-4.2 3.6z" fill="#3E9B4F" stroke="none"/><path d="M12 6.6V4.6" stroke="#6B4A2B"/>'
  };
  var IC_TEXT = { power: 'OFF', check: 'OK', zoom: '+', star: '*' };   // a tablet with no SVG at all
  function ic(name) {
    if (!SVG_OK) return IC_TEXT[name] || '';
    return '<svg class="ic ic-' + name + '" viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' + (ICONS[name] || '') + '</svg>';
  }
  $('i.ic[data-ic]').each(function () {
    var h = ic(this.getAttribute('data-ic'));
    if (h) $(this).replaceWith(h); else $(this).remove();
  });

  // Can this tablet draw the emoji? It is painted on a tiny canvas and compared with what
  // the tablet paints for a character that does not exist (the empty box, or nothing).
  var glyphSeen = {}, glyphCtx = null, glyphNone = [];
  function glyphData(s) { glyphCtx.clearRect(0, 0, 28, 28); glyphCtx.fillText(s, 2, 2); return glyphCtx.canvas.toDataURL(); }
  function canDraw(s) {
    if (!s) return false;
    var c0 = s.charCodeAt(0), first = (c0 >= 0xD800 && c0 <= 0xDBFF && s.length > 1) ? s.substr(0, 2) : s.charAt(0);
    if (glyphSeen.hasOwnProperty(first)) return glyphSeen[first];
    var ok = true;
    try {
      if (!glyphCtx) {
        var cv = document.createElement('canvas'); cv.width = 28; cv.height = 28;
        glyphCtx = cv.getContext('2d'); glyphCtx.textBaseline = 'top'; glyphCtx.font = '18px sans-serif';
        glyphNone = [glyphData(''), glyphData('\uFFFF'), glyphData('\uD83F\uDFFF'), glyphData('\uDB3F\uDFFE')];
      }
      var d = glyphData(first);
      for (var i = 0; i < glyphNone.length; i++) if (d === glyphNone[i]) ok = false;
    } catch (e) { ok = true; }
    return (glyphSeen[first] = ok);
  }
  // an emoji from the menu or the store, or a drawing when there is none or it cannot be drawn
  function emojiOr(s, name) { return s && canDraw(s) ? esc(s) : ic(name); }

  // ---------------------------------------------------------------- state
  var S = {
    token: localStorage.getItem('oo.tablet.token') || '',
    storeName: localStorage.getItem('oo.tablet.store') || '',
    currency: localStorage.getItem('oo.tablet.cur') || 'OMR',
    sid: localStorage.getItem('oo.tablet.sid') || '',   // the store this tablet works for (names the saved menu)
    menu: [], byId: {}, keyed: false, catId: 0, tableId: 0, tableName: '',
    tables: null, stores: null, seen: {},   // tables as last loaded; the account's businesses; picture addresses already drawn
    linesStale: true,                        // the order's lines need drawing when its sheet opens
    customers: null, customerId: 0, customerName: '',
    editId: 0, editNumber: '', editLines: null,   // the invoice being edited, and its lines as loaded
    photos: {}, photoCats: {},   // itemId -> data URI; catId -> 'loading' | 'done'
    fullPhotos: {},              // itemId -> [data URIs] at full size, once asked for
    cart: {},  // itemId -> { item, qty, note }
    order: []  // itemIds in the order they were added
  };
  function money(n) { return (Math.round(n * 1000) / 1000).toFixed(3) + ' ' + S.currency; }
  function priceOf(it) { return it.finalPrice != null ? it.finalPrice : it.price; }
  // Text on its way into an HTML string (cards and lines are written as strings, for speed).
  function esc(s) {
    return String(s == null ? '' : s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }
  function store(key, value) { try { if (value === null) localStorage.removeItem(key); else localStorage.setItem(key, value); } catch (e) { /* full or private mode: the page still works */ } }

  // ---------------------------------------------------------------- api
  // raw = hand back the answer's text as it came (the menu is compared and kept as text).
  function call(method, path, body, ok, fail, raw) {
    $.ajax({
      url: API + path, type: method, dataType: raw ? 'text' : 'json', cache: false, timeout: 60000,
      contentType: 'application/json', data: body === undefined ? undefined : JSON.stringify(body),
      headers: S.token ? { Authorization: 'Bearer ' + S.token } : {},
      success: function (data) { ok(data); },
      error: function (xhr) {
        if (xhr.status === 401 && path.indexOf('auth/login') < 0) { signOut(); return; }
        var msg = '';
        try { msg = JSON.parse(xhr.responseText).message || ''; } catch (e) { msg = ''; }
        if (!msg) msg = xhr.status === 0 ? t('offline') : ('Error ' + xhr.status);
        if (fail) fail(msg, xhr.status); else alert(msg);
      }
    });
  }
  function busy(on) { $('#busy').toggleClass('on', !!on); }
  function show(id) { $('.scr').removeClass('on'); $('#' + id).addClass('on'); window.scrollTo(0, 0); }

  // ---------------------------------------------------------------- sign in
  // Leaves nothing of the account on the tablet: the key, the store, its saved menu, the
  // order in progress. (A 401 from any call lands here too.)
  function signOut() {
    S.token = ''; S.sid = ''; S.storeName = '';
    store('oo.tablet.token', null); store('oo.tablet.sid', null); store('oo.tablet.store', null);
    store('oo.tablet.menu', null); store('oo.tablet.menu.sid', null);
    S.menu = []; S.byId = {}; S.cart = {}; S.order = []; S.customers = null; S.tables = null; S.stores = null;
    S.editId = 0; S.editNumber = ''; S.editLines = null; S.linesStale = true;
    $('.dlg').removeClass('on'); $('#lightbox').removeClass('on'); $('#cart-bar').hide(); busy(false);
    $('#login-pass').val('');
    show('scr-login');
  }
  $('#login-form').on('submit', function (e) {
    e.preventDefault();
    var u = $.trim($('#login-user').val()), p = $('#login-pass').val();
    if (!u || !p) return;
    $('#login-err').text(''); $('#login-btn').prop('disabled', true); busy(true);
    S.token = '';
    call('POST', 'api/auth/login', { email: u, password: p }, function (r) {
      busy(false); $('#login-btn').prop('disabled', false);
      S.token = r.token; localStorage.setItem('oo.tablet.token', r.token);
      $('#login-pass').val('');
      afterLogin(r);
    }, function (msg, status) {
      busy(false); $('#login-btn').prop('disabled', false);
      $('#login-err').text(status === 401 || status === 400 ? t('badLogin') : msg);
    });
  });

  // An owner with several businesses picks one; everyone else lands on the menu.
  function afterLogin(r) {
    call('GET', 'api/restaurants/my-stores', undefined, function (stores) {
      S.stores = stores || [];
      if (!stores || !stores.length) {
        if (r && r.restaurantId) { enterStore(r.restaurantName || '', r.restaurantId); return; }
        signOut(); $('#login-err').text(t('noStore')); return;
      }
      if (stores.length === 1) { switchStore(stores[0]); return; }
      var $l = $('#store-list').empty();
      for (var i = 0; i < stores.length; i++) {
        (function (st) {
          var logo = st.logoData && (st.logoData.indexOf('data:') === 0 || st.logoData.indexOf('http') === 0) ? st.logoData : null;
          var $p = $('<a href="#" class="pick"><span class="pick-logo">' + (logo ? '' : emojiOr(st.logoEmoji, 'shop')) + '</span><span class="pick-nm"></span><span class="pick-area"></span><span class="pick-go">›</span></a>');
          if (logo) $p.find('.pick-logo').addClass('has').css('background-image', 'url(' + logo + ')');
          $p.find('.pick-nm').text(st.name); $p.find('.pick-area').text(st.area || '');
          $p.on('click', function (e) { e.preventDefault(); switchStore(st); });
          $l.append($p);
        })(stores[i]);
      }
      show('scr-stores');
    }, function (msg) {
      if (r && r.restaurantId) enterStore(r.restaurantName || '', r.restaurantId);
      else if (!r && S.sid) alert(msg);      // "another business" from the account sheet: stay where we are
      else signOut();
    });
  }
  function switchStore(st) {
    busy(true);
    call('POST', 'api/auth/switch-store/' + st.id, {}, function (r) {
      busy(false);
      S.token = r.token; store('oo.tablet.token', r.token);
      enterStore(r.restaurantName || st.name, st.id);
    }, function (msg) { busy(false); alert(msg); });
  }
  // sid = the store's id when it is known (sign-in, the picker); a restart uses the saved one.
  function enterStore(name, sid) {
    if (sid && String(sid) !== String(S.sid)) { S.sid = String(sid); store('oo.tablet.sid', S.sid); }
    S.storeName = name; store('oo.tablet.store', name);
    S.photos = {}; S.photoCats = {}; S.customers = null; S.tables = null;
    $('#pos-store').text(name);
    $('#pos-avatar, #acct-av').text((name || '?').charAt(0).toUpperCase());
    loadMenu();          // the saved copy is on screen before the server has answered
    openPos(0, '');
    // The rest can wait until the dishes are there: the shop's own name and currency symbol
    // (a 260 KB answer on some stores — it used to be asked for twice, once blocking the
    // screen), then the count of open invoices. Tables load when their sheet is opened.
    setTimeout(function () {
      if (!S.token) return;
      call('GET', 'api/restaurants/mine', undefined, function (me) {
        var c = me && (me.currency || me.currencySymbol);
        if (c && c !== S.currency) { S.currency = c; store('oo.tablet.cur', c); renderItems(); renderCart(); }
        if (me && me.id && String(me.id) !== String(S.sid)) {
          // a tablet signed in before this version has no store id yet: learn it, and put it on
          // the menu that was just saved so the next start finds it
          var had = S.sid; S.sid = String(me.id); store('oo.tablet.sid', S.sid);
          try { if (!had && localStorage.getItem('oo.tablet.menu')) store('oo.tablet.menu.sid', S.sid); } catch (e) { }
        }
        if (me && me.name && me.name !== S.storeName) { S.storeName = me.name; store('oo.tablet.store', me.name); $('#pos-store').text(me.name); $('#pos-avatar, #acct-av').text(me.name.charAt(0).toUpperCase()); }
      }, function () {});
    }, 900);
    setTimeout(function () { if (S.token) loadOpenInvoices(false); }, 2200);
  }

  // ---------------------------------------------------------------- table (optional)
  function openTableDlg() { loadTables(); $('#table-dlg').addClass('on'); }
  function closeTableDlg() { $('#table-dlg').removeClass('on'); }
  function setTable(id, name) {
    S.tableId = id; S.tableName = name;
    $('#pos-where').text(id ? (t('table') + ' ' + name) : t('walkIn'));
    $('#pos-table').toggleClass('has', !!id);
    closeTableDlg(); updateSummary();
  }
  $('#pos-table').on('click', function (e) { e.preventDefault(); openTableDlg(); });
  $('#table-close').on('click', function (e) { e.preventDefault(); closeTableDlg(); });
  $('#table-dlg').on('click', function (e) { if (e.target === this) closeTableDlg(); });
  $('.tile-walkin').on('click', function (e) { e.preventDefault(); setTable(0, ''); });

  // Asked for when the sheet opens, not at start. The list from last time shows at once and
  // is replaced when the server answers (who sits where changes all evening).
  function drawTables(tables) {
    var html = '';
    for (var i = 0; i < tables.length; i++) {
      var tb = tables[i], seated = !!tb.storeCustomerId || !!tb.occupiedAt, who = tb.customerName || tb.guestName || '';
      html += '<a href="#" class="tile tile-tb' + (seated ? ' busy-t' : '') + (tb.id === S.tableId ? ' on' : '') + '" data-i="' + i + '"><span class="tile-ic">' + ic('table') + '</span><span class="tile-nm">' + esc(tb.name) +
        '</span><span class="tile-sub">' + esc(seated ? (who || t('busy')) : (tb.seats + ' ' + t('seats'))) + '</span></a>';
    }
    $('#table-list').html(html);
  }
  function loadTables() {
    if (S.tables) drawTables(S.tables); else $('#table-list').html('<div class="tile-sub">' + esc(t('wait')) + '</div>');
    call('GET', 'api/storetables', undefined, function (tables) { S.tables = tables || []; drawTables(S.tables); },
      function (msg) { if (!S.tables) $('#table-list').html('<div class="err">' + esc(msg) + '</div>'); });
  }
  $('#table-list').on('click', '.tile-tb', function (e) {
    e.preventDefault();
    var tb = S.tables && S.tables[parseInt($(this).attr('data-i'), 10)];
    if (tb) setTable(tb.id, tb.name);
  });

  // ---------------------------------------------------------------- customer (optional)
  function openCustDlg() {
    $('#cust-search').val(''); $('#cust-err').text('');
    if (S.customers === null) {
      $('#cust-list').html('<div class="tile-sub">' + t('wait') + '</div>');
      call('GET', 'api/storecustomers', undefined, function (list) { S.customers = list || []; renderCustomers(); }, function (msg) { $('#cust-list').html('<div class="err">' + msg + '</div>'); });
    } else renderCustomers();
    $('#cust-dlg').addClass('on');
    setTimeout(function () { $('#cust-search').focus(); }, 50);
  }
  function closeCustDlg() { $('#cust-dlg').removeClass('on'); }
  function renderCustomers() {
    var q = fold($('#cust-search').val()), $l = $('#cust-list').empty(), shown = 0;
    var list = S.customers || [];
    for (var i = 0; i < list.length && shown < 60; i++) {
      var c = list[i];
      if (c.phone === '0000' || c.isActive === false) continue;   // the nameless walk-in row
      var hay = fold(String(c.name || '') + ' ' + String(c.phone || ''));
      if (q && hay.indexOf(q) < 0 && !fuzzyHit(q, hay)) continue;
      shown++;
      (function (cu) {
        var $r = $('<a href="#" class="cust-row' + (cu.id === S.customerId ? ' on' : '') + '"><span class="cr-av"></span><span class="cr-nm"></span><span class="cr-sub"></span></a>');
        $r.find('.cr-av').text(initials(cu.name));
        $r.find('.cr-nm').text(cu.name || '');
        $r.find('.cr-sub').text(cu.phone || '');
        $r.on('click', function (e) { e.preventDefault(); setCustomer(cu.id, cu.name); });
        $l.append($r);
      })(c);
    }
    if (!shown) $l.html('<div class="tile-sub" style="padding:8px 4px">' + t('noMatch') + '</div>');
  }
  function initials(name) {
    var parts = String(name || '').split(' '), s = '';
    for (var i = 0; i < parts.length && s.length < 2; i++) if (parts[i]) s += parts[i].charAt(0).toUpperCase();
    return s || '?';
  }
  function setCustomer(id, name) {
    S.customerId = id || 0; S.customerName = name || '';
    $('#pos-who').text(id ? name : t('noCustomer'));
    $('#pos-customer').toggleClass('has', !!id);
    closeCustDlg(); updateSummary();
  }
  $('#pos-customer').on('click', function (e) { e.preventDefault(); openCustDlg(); });
  $('#cust-close').on('click', function (e) { e.preventDefault(); closeCustDlg(); });
  $('#cust-dlg').on('click', function (e) { if (e.target === this) closeCustDlg(); });
  $('#cust-none').on('click', function (e) { e.preventDefault(); setCustomer(0, ''); });
  $('#cust-search').on('input keyup', function () { renderCustomers(); });
  $('#cust-save').on('click', function () {
    var name = $.trim($('#cust-new-name').val()), phone = $.trim($('#cust-new-phone').val());
    if (!name || !phone) { $('#cust-err').text(t('needName')); return; }
    busy(true);
    call('POST', 'api/storecustomers', { name: name, phone: phone, address: '' }, function (c) {
      busy(false);
      if (S.customers) S.customers.unshift(c);
      $('#cust-new-name').val(''); $('#cust-new-phone').val('');
      setCustomer(c.id, c.name);
    }, function (msg) { busy(false); $('#cust-err').text(msg); });
  });

  // ---------------------------------------------------------------- open invoices (edit)
  function openInvDlg() {
    $('#inv-list').html('<div class="tile-sub">' + t('wait') + '</div>');
    $('#inv-dlg').addClass('on');
    loadOpenInvoices(true);
  }
  function closeInvDlg() { $('#inv-dlg').removeClass('on'); }
  function ago(iso) {
    var ms = new Date() - new Date(iso); if (isNaN(ms) || ms < 0) return '';
    var m = Math.round(ms / 60000); if (m < 60) return m + ' min'; var hh = Math.floor(m / 60); return hh + ' h ' + (m % 60) + ' min';
  }
  function loadOpenInvoices(render) {
    call('GET', 'api/invoices?days=2&take=100', undefined, function (rows) {
      var open = [];
      for (var i = 0; i < (rows || []).length; i++) {
        var r = rows[i];
        if (r.isPaid || r.status === 'Cancelled' || r.status === 'Rejected' || r.replacedByNumber) continue;
        open.push(r);
      }
      $('#open-count').text(open.length ? open.length : '').toggle(open.length > 0);
      if (!render) return;
      var $l = $('#inv-list').empty();
      if (!open.length) { $l.html('<div class="tile-sub" style="padding:8px 4px">' + t('noOpen') + '</div>'); return; }
      for (var k = 0; k < open.length; k++) {
        (function (r) {
          var $r = $('<a href="#" class="inv-row"><span class="ir-no"></span><span class="ir-who"></span><span class="ir-sub"></span><span class="ir-amt"></span></a>');
          $r.find('.ir-no').text(r.number);
          $r.find('.ir-who').text((r.tableName ? t('table') + ' ' + r.tableName : t('takeaway')) + (r.customerName && r.customerName !== 'Walk-in' ? ' · ' + r.customerName : ''));
          $r.find('.ir-sub').text(r.itemCount + ' ' + t('itemsN') + ' · ' + ago(r.placedAt) + ' · ' + t('unpaid'));
          $r.find('.ir-amt').text(money(r.total));
          $r.on('click', function (e) { e.preventDefault(); startEdit(r.id); });
          $l.append($r);
        })(open[k]);
      }
    }, function (msg) { if (render) $('#inv-list').html('<div class="err">' + msg + '</div>'); });
  }
  function itemById(id) {
    for (var i = 0; i < S.menu.length; i++) for (var j = 0; j < S.menu[i].items.length; j++) if (S.menu[i].items[j].id === id) return S.menu[i].items[j];
    return null;
  }
  function startEdit(id) {
    busy(true);
    call('GET', 'api/invoices/' + id, undefined, function (inv) {
      busy(false);
      S.cart = {}; S.order = [];
      S.editId = inv.id; S.editNumber = inv.number; S.editLines = inv.lines || [];
      for (var i = 0; i < S.editLines.length; i++) {
        var ln = S.editLines[i], it = itemById(ln.menuItemId) || { id: ln.menuItemId, name: ln.name, price: ln.unitPrice, _cat: null };
        var key = it.id;
        if (!S.cart[key]) { S.cart[key] = { item: it, qty: 0, note: ln.notes || '', unitPrice: ln.unitPrice }; S.order.push(key); }
        S.cart[key].qty += ln.quantity;
      }
      S.tableId = 0; S.tableName = inv.tableName || '';
      $('#pos-where').text(inv.tableName ? (t('table') + ' ' + inv.tableName) : t('walkIn'));
      closeInvDlg(); renderItems(); renderCart(); openCart();
    }, function (msg) { busy(false); alert(msg); });
  }
  function stopEdit() {
    S.editId = 0; S.editNumber = ''; S.editLines = null;
    S.cart = {}; S.order = []; $('#order-note').val('');
    renderItems(); renderCart(); closeCart();
  }
  $('#pos-open').on('click', function (e) { e.preventDefault(); openInvDlg(); });
  $('#inv-close').on('click', function (e) { e.preventDefault(); closeInvDlg(); });
  $('#inv-dlg').on('click', function (e) { if (e.target === this) closeInvDlg(); });
  $('#edit-stop').on('click', function (e) { e.preventDefault(); stopEdit(); });

  // ---------------------------------------------------------------- menu
  function skeleton(n) {
    var s = '';
    for (var i = 0; i < n; i++) s += '<div class="item skel"><span class="item-ph"></span><span class="item-body"><span class="sk-line w1"></span><span class="sk-line w2"></span><span class="sk-line w3"></span></span></div>';
    return s;
  }
  // The server's light menu → what the page works with. Search keys are made on the first
  // search, not here: folding 140 names in 14 languages is felt on an old tablet.
  function useMenu(cats) {
    S.menu = []; S.byId = {}; S.keyed = false; S.keysMade = false;
    for (var i = 0; i < (cats || []).length; i++) {
      var items = [];
      for (var j = 0; j < (cats[i].items || []).length; j++) {
        var it = cats[i].items[j];
        if (it.status === 2 || it.isRejected) continue;  // never sell what the platform refused
        it._cat = cats[i];
        if (it.photoKey !== undefined) S.keyed = true;   // this server names each picture's version
        items.push(it); S.byId[it.id] = it;
      }
      if (items.length) S.menu.push({ id: cats[i].id, name: cats[i].name, names: cats[i].names, items: items });
    }
    if (S.catId) { var still = false; for (var k = 0; k < S.menu.length; k++) if (S.menu[k].id === S.catId) still = true; if (!still) S.catId = 0; }
    // an order in progress keeps pointing at the dishes as they are now
    for (var id in S.cart) if (S.cart.hasOwnProperty(id) && S.byId[id]) S.cart[id].item = S.byId[id];
  }
  function ensureKeys() {
    if (S.keysMade) return;
    for (var i = 0; i < S.menu.length; i++) for (var j = 0; j < S.menu[i].items.length; j++) {
      var it = S.menu[i].items[j];
      it._key = fold(allNames(it) + ' ' + allNames(it._cat));
    }
    S.keysMade = true;
  }
  // The menu as it was last time is drawn at once; the server's answer replaces it only when
  // it differs (it is compared as text, so an unchanged menu costs no redraw at all).
  function loadMenu() {
    var saved = '';
    try { if (localStorage.getItem('oo.tablet.menu.sid') === String(S.sid) && S.sid) saved = localStorage.getItem('oo.tablet.menu') || ''; } catch (e) { saved = ''; }
    S.menu = []; S.byId = {};
    if (saved) { try { useMenu(JSON.parse(saved)); } catch (e2) { saved = ''; S.menu = []; S.byId = {}; } }
    S.menuLoading = !saved;
    if (!saved) $('#item-grid').html(skeleton(12));
    call('GET', 'api/menu?light=true', undefined, function (text) {
      S.menuLoading = false;
      if (text === saved) return;
      var cats;
      try { cats = JSON.parse(text); } catch (e3) { if (!saved) $('#item-grid').html('<div class="err">' + esc(t('offline')) + '</div>'); return; }
      store('oo.tablet.menu', text); store('oo.tablet.menu.sid', String(S.sid));
      useMenu(cats); renderCats(); renderItems(); renderCart();
    }, function (msg) { S.menuLoading = false; if (!saved) $('#item-grid').html('<div class="err">' + esc(msg) + '</div>'); }, true);
  }
  function allNames(x) {
    var s = String(x.name || '');
    if (x.names) for (var k in x.names) if (x.names.hasOwnProperty(k) && x.names[k]) s += ' ' + x.names[k];
    return s;
  }

  // ---------------------------------------------------------------- pictures
  // A dish's small picture is an ordinary file the browser keeps. A card asks for its
  // picture only when it comes near the screen, so "All" on a long menu costs one screenful.
  function photoUrl(it) {
    if (it && it.photoKey) return API + 'api/media/dish/' + it.id + '/small.jpg?v=' + it.photoKey;
    return (it && S.photos[it.id]) || '';
  }
  function showPhoto(el, url) {
    el.removeAttribute('data-ph');
    var img = new Image();
    img.onload = function () {
      S.seen[url] = 1;
      if (el.getAttribute('data-url') !== url) return;      // the card was redrawn meanwhile
      el.className = 'item-ph has fresh';
      el.style.backgroundImage = 'url(' + url + ')';
      el.innerHTML = '<span class="item-zoom">' + ic('zoom') + '</span>';
      setTimeout(function () { el.className = 'item-ph has'; }, 400);
    };
    img.src = url;
  }
  function paintVisible() {
    var g = document.getElementById('item-grid'); if (!g) return;
    var top = g.scrollTop - 150, bottom = g.scrollTop + g.clientHeight * 2;   // one screen ahead: ~10 KB a picture
    var list = $(g).find('.item-ph[data-ph]');
    for (var i = 0; i < list.length; i++) {
      var el = list[i], card = el.parentNode, y = card.offsetTop;
      if (y + card.offsetHeight < top) continue;
      if (y > bottom) break;                                 // cards run top to bottom: the rest is further down
      showPhoto(el, el.getAttribute('data-ph'));
    }
  }
  var paintTimer = null;
  function paintSoon() { if (paintTimer) return; paintTimer = setTimeout(function () { paintTimer = null; paintVisible(); }, 110); }
  // touchmove/touchend too: an old iPad reports "scroll" only once the list has stopped moving
  $('#item-grid').on('scroll touchmove touchend', paintSoon);
  $(window).on('resize', paintSoon);

  // An older server sends no picture stamps: fall back to the photos of the one group that
  // is open (never all of them at once — that was the slow start).
  function loadPhotos(catId) {
    if (S.keyed || !catId || S.photoCats[catId]) return;
    S.photoCats[catId] = 'loading';
    call('GET', 'api/menu/categories/' + catId + '/items', undefined, function (items) {
      S.photoCats[catId] = 'done';
      for (var j = 0; j < (items || []).length; j++) {
        var p = items[j].photo || items[j].photoUrl;
        if (p) S.photos[items[j].id] = p;
      }
      if (S.catId === catId) renderItems();
    }, function () { S.photoCats[catId] = 'done'; });
  }

  function renderCats() {
    var $s = $('#cat-strip').empty();
    $('<a href="#" class="cat' + (S.catId === 0 ? ' on' : '') + '" data-cat="0"></a>').text(t('all')).appendTo($s);
    for (var i = 0; i < S.menu.length; i++) {
      $('<a href="#" class="cat' + (S.catId === S.menu[i].id ? ' on' : '') + '" data-cat="' + S.menu[i].id + '"><span class="cn"></span><span class="cc">' + S.menu[i].items.length + '</span></a>')
        .find('.cn').text(nameOf(S.menu[i])).end().appendTo($s);
    }
  }
  $('#cat-strip').on('click', '.cat', function (e) {
    e.preventDefault(); S.catId = parseInt($(this).attr('data-cat'), 10) || 0;
    $('#cat-strip .cat').removeClass('on'); $(this).addClass('on');
    $('#pos-search').val(''); $('#search-clear').hide();
    renderItems(); loadPhotos(S.catId);
  });

  // ---------------------------------------------------------------- smart search
  // Typos, any language, any word order: every dish is scored against the query and
  // the best come first. "chkn alfredo" finds Chicken Alfredo, «برجر» finds burgers.
  function fold(s) {
    s = String(s || '').toLowerCase();
    s = s.replace(/[ً-ْٰ]/g, '')          // Arabic diacritics
         .replace(/[آأإ]/g, 'ا')      // آ أ إ -> ا
         .replace(/[ىی]/g, 'ي')            // ى ی -> ي
         .replace(/ک/g, 'ك').replace(/ة/g, 'ه')   // ک -> ك, ة -> ه
         .replace(/[‌-‏]/g, ' ')
         .replace(/[^\w؀-ۿऀ-ॿ぀-ヿ一-鿿\s]/g, ' ')
         .replace(/\s+/g, ' ');
    return $.trim(s);
  }
  function bigrams(s) { var out = {}, w = ' ' + s + ' '; for (var i = 0; i < w.length - 1; i++) out[w.substr(i, 2)] = (out[w.substr(i, 2)] || 0) + 1; return out; }
  function dice(a, b) {
    if (a === b) return 1;
    if (a.length < 2 || b.length < 2) return 0;
    var A = bigrams(a), B = bigrams(b), inter = 0, na = 0, nb = 0, k;
    for (k in A) { na += A[k]; if (B[k]) inter += Math.min(A[k], B[k]); }
    for (k in B) nb += B[k];
    return (2 * inter) / (na + nb);
  }
  // How well one query word fits a name: exact word 3, word prefix 2.2, substring 1.6, fuzzy 0-1.4.
  function wordScore(qw, words, hay) {
    if (hay.indexOf(' ' + qw + ' ') >= 0) return 3;
    var best = 0;
    for (var i = 0; i < words.length; i++) {
      var w = words[i];
      if (w.indexOf(qw) === 0) { best = Math.max(best, 2.2); continue; }
      if (w.indexOf(qw) > 0) { best = Math.max(best, 1.6); continue; }
      if (qw.length >= 3) { var d = dice(qw, w); if (d >= 0.5) best = Math.max(best, d * 1.4); }
    }
    return best;
  }
  function scoreItem(it, qwords) {
    var hay = ' ' + it._key + ' ', words = it._key.split(' '), total = 0;
    for (var i = 0; i < qwords.length; i++) {
      var s = wordScore(qwords[i], words, hay);
      if (s === 0) return 0;         // every query word must land somewhere
      total += s;
    }
    if (it.isPopular) total += 0.2;
    return total;
  }
  function fuzzyHit(q, hay) {
    var qw = q.split(' '), words = hay.split(' ');
    for (var i = 0; i < qw.length; i++) if (qw[i] && wordScore(qw[i], words, ' ' + hay + ' ') === 0) return false;
    return true;
  }
  var searchTimer = null;
  $('#pos-search').on('input keyup', function (e) {
    if (e.type === 'keyup' && e.keyCode === 13) {
      var $hits = $('#item-grid .item'), only = $hits.length === 1 ? S.byId[$hits.attr('data-id')] : null;
      if (only && only.isAvailable !== false) { add(only, 1); $(this).val('').trigger('input'); return; }
    }
    $('#search-clear').toggle(!!$(this).val());
    if (searchTimer) clearTimeout(searchTimer);
    searchTimer = setTimeout(renderItems, 120);
  });
  $('#search-clear').on('click', function (e) { e.preventDefault(); $('#pos-search').val('').focus(); $(this).hide(); renderItems(); });

  // One card, as text. A picture already drawn in this visit goes straight in; a new one is
  // left to paintVisible (data-ph), so only cards near the screen fetch theirs.
  function cardHtml(it, q) {
    var line = S.cart[it.id], url = photoUrl(it), ready = url && (S.seen[url] || url.indexOf('data:') === 0);
    return '<a href="#" class="item' + (line ? ' in' : '') + (it.isAvailable === false ? ' off' : '') + '" data-id="' + it.id + '">' +
      (ready
        ? '<span class="item-ph has" data-url="' + esc(url) + '" style="background-image:url(' + esc(url) + ')"><span class="item-zoom">' + ic('zoom') + '</span></span>'
        : '<span class="item-ph"' + (url ? ' data-url="' + esc(url) + '" data-ph="' + esc(url) + '"' : '') + '><span class="item-ic">' + emojiOr(it.imageEmoji, 'dish') + '</span></span>') +
      '<span class="item-body"><span class="item-nm">' + esc(nameOf(it)) + '</span>' + (q ? '<span class="item-cat">' + esc(nameOf(it._cat)) + '</span>' : '') +
      '<span class="item-pr">' + esc(money(priceOf(it))) + '</span></span>' +
      '<span class="item-add">+</span>' + (line ? '<span class="item-q">' + line.qty + '</span>' : '') + '</a>';
  }
  var FIRST_BATCH = 30, NEXT_BATCH = 60, renderSeq = 0;
  function renderItems() {
    var q = fold($('#pos-search').val()), qwords = q ? q.split(' ') : [];
    var g = document.getElementById('item-grid'), $g = $(g).toggleClass('search', !!q), rows = [], i, j, head = '', seq = ++renderSeq;
    if (q) {
      ensureKeys();
      for (i = 0; i < S.menu.length; i++) for (j = 0; j < S.menu[i].items.length; j++) {
        var sc = scoreItem(S.menu[i].items[j], qwords);
        if (sc > 0) rows.push({ it: S.menu[i].items[j], sc: sc });
      }
      rows.sort(function (a, b) { return b.sc - a.sc; });
      if (rows.length > 40) rows = rows.slice(0, 40);
      head = '<div class="grid-note">' + rows.length + ' ' + esc(t('results')) + '</div>';
    } else {
      for (i = 0; i < S.menu.length; i++) {
        if (S.catId && S.menu[i].id !== S.catId) continue;
        for (j = 0; j < S.menu[i].items.length; j++) rows.push({ it: S.menu[i].items[j], sc: 0 });
      }
    }
    if (!rows.length) { $g.html(S.menuLoading && !q ? skeleton(12) : head + '<div class="grid-note">' + esc(q ? t('noHits') : t('noMenu')) + '</div>'); return; }
    // The first screenful at once, as one piece of HTML; the rest follows in batches a moment
    // later, so a long "All" never holds up the first tap.
    var html = head, n = Math.min(rows.length, FIRST_BATCH);
    for (i = 0; i < n; i++) html += cardHtml(rows[i].it, q);
    $g.html(html);
    g.scrollTop = 0;
    paintVisible();
    (function more(from) {
      if (from >= rows.length) return;
      setTimeout(function () {
        if (seq !== renderSeq) return;                       // another list was drawn meanwhile
        var h = '', to = Math.min(rows.length, from + NEXT_BATCH);
        for (var k = from; k < to; k++) h += cardHtml(rows[k].it, q);
        if (g.insertAdjacentHTML) g.insertAdjacentHTML('beforeend', h); else $g.append(h);
        paintSoon();
        more(to);
      }, 40);
    })(n);
  }
  $('#item-grid').on('click', '.item', function (e) {
    e.preventDefault();
    var it = S.byId[$(this).attr('data-id')];
    if (!it) return;
    if ($(e.target).closest('.item-zoom').length) { openLightbox(it); return; }
    if (it.isAvailable === false) return;
    add(it, 1);
  });

  // ---------------------------------------------------------------- the photo, full screen
  var LB = { item: null, zoom: false, drag: null, list: [], at: 0 };
  function openLightbox(it) {
    var p = photoUrl(it); if (!p) return;
    LB.item = it; LB.zoom = false; LB.list = [p]; LB.at = 0;
    showLb();
    $('#lb-nm').text(nameOf(it)); $('#lb-pr').text(money(priceOf(it)));
    $('#lb-was').text(priceOf(it) < it.price ? money(it.price) : '').toggle(priceOf(it) < it.price);
    // what the card had no room for
    var d = descOf(it), ing = it.ingredients || '', $m = $('#lb-meta').empty();
    if (it._cat) $m.append($('<span class="lb-chip"></span>').text(nameOf(it._cat)));
    if (it.isPopular) $m.append($('<span class="lb-chip hot"></span>').html(ic('star') + ' ' + esc(t('popular'))));
    if (it.discountPercent > 0) $m.append($('<span class="lb-chip off"></span>').text('-' + it.discountPercent + '%'));
    if (it.unit) $m.append($('<span class="lb-chip"></span>').text(it.unit));
    $m.toggle($m.children().length > 0);
    $('#lb-desc').text(d).toggle(!!d);
    $('#lb-ing-tx').text(ing); $('#lb-ing').toggle(!!ing);
    $('#lightbox').toggleClass('det', !!(d || ing));
    $('#lb-add').toggle(it.isAvailable !== false);
    $('#lightbox').addClass('on');
    // the card carried a thumbnail; the real pictures follow
    if (S.fullPhotos[it.id]) { LB.list = S.fullPhotos[it.id]; showLb(); return; }
    call('GET', 'api/menu/items/' + it.id + '/photos', undefined, function (list) {
      var out = [], main = -1;
      for (var i = 0; i < (list || []).length; i++) { if (list[i].data) { if (list[i].isMain && main < 0) main = out.length; out.push(list[i].data); } }
      if (main > 0) { var m = out.splice(main, 1)[0]; out.unshift(m); }
      if (!out.length) out = [p];
      S.fullPhotos[it.id] = out;
      if (LB.item && LB.item.id === it.id) { LB.list = out; LB.at = 0; showLb(); }
    }, function () {});
  }
  function showLb() {
    $('#lb-img').attr('src', LB.list[LB.at]).removeClass('zoomed').css({ left: 0, top: 0 }); LB.zoom = false;
    var many = LB.list.length > 1;
    $('#lb-prev, #lb-next').toggle(many);
    var $d = $('#lb-dots').empty().toggle(many);
    for (var i = 0; i < LB.list.length; i++) $d.append('<i' + (i === LB.at ? ' class="on"' : '') + '></i>');
  }
  function lbStep(d) { if (LB.list.length < 2) return; LB.at = (LB.at + d + LB.list.length) % LB.list.length; showLb(); }
  $('#lb-prev').on('click', function (e) { e.preventDefault(); lbStep(-1); });
  $('#lb-next').on('click', function (e) { e.preventDefault(); lbStep(1); });
  function closeLightbox() { $('#lightbox').removeClass('on'); LB.item = null; }
  $('#lb-close').on('click', function (e) { e.preventDefault(); closeLightbox(); });
  $('#lightbox').on('click', function (e) { if (e.target === this || $(e.target).hasClass('lb-stage')) closeLightbox(); });
  $('#lb-add').on('click', function (e) { e.preventDefault(); if (LB.item) add(LB.item, 1); closeLightbox(); });
  // tap toggles 2x; while zoomed the picture follows a finger or the mouse
  $('#lb-img').on('click', function (e) {
    e.preventDefault();
    if (LB.drag && LB.drag.moved) { LB.drag = null; return; }
    LB.zoom = !LB.zoom;
    $(this).toggleClass('zoomed', LB.zoom).css({ left: 0, top: 0 });
  });
  function dragStart(x, y) { LB.drag = { x: x, y: y, l: parseInt($('#lb-img').css('left'), 10) || 0, t: parseInt($('#lb-img').css('top'), 10) || 0, moved: false }; }
  function dragMove(x, y) {
    if (!LB.drag) return;
    if (!LB.zoom) {
      var sx = x - LB.drag.x;
      if (Math.abs(sx) > 60 && !LB.drag.moved) { LB.drag.moved = true; lbStep(sx < 0 ? 1 : -1); }
      return;
    }
    var dx = x - LB.drag.x, dy = y - LB.drag.y;
    if (Math.abs(dx) + Math.abs(dy) > 6) LB.drag.moved = true;
    $('#lb-img').css({ left: LB.drag.l + dx, top: LB.drag.t + dy });
  }
  $('#lb-img').on('touchstart', function (e) { var t = e.originalEvent.touches[0]; dragStart(t.pageX, t.pageY); })
    .on('touchmove', function (e) { if (LB.zoom) e.preventDefault(); var t = e.originalEvent.touches[0]; dragMove(t.pageX, t.pageY); })
    .on('mousedown', function (e) { dragStart(e.pageX, e.pageY); e.preventDefault(); })
    .on('mousemove', function (e) { if (LB.drag) dragMove(e.pageX, e.pageY); })
    .on('mouseup mouseleave', function () { if (LB.drag && !LB.drag.moved) LB.drag = null; });

  // ---------------------------------------------------------------- cart
  function add(it, delta) {
    var line = S.cart[it.id];
    if (!line) { line = S.cart[it.id] = { item: it, qty: 0, note: '' }; S.order.push(it.id); }
    line.qty += delta;
    if (line.qty <= 0) { delete S.cart[it.id]; S.order.splice(S.order.indexOf(it.id), 1); }
    renderCart();
    var $tile = $('#item-grid .item[data-id="' + it.id + '"]');
    $tile.find('.item-q').remove();
    if (S.cart[it.id]) { $tile.addClass('in bump').append('<span class="item-q">' + S.cart[it.id].qty + '</span>'); setTimeout(function () { $tile.removeClass('bump'); }, 250); } else { $tile.removeClass('in'); }
    if (delta > 0) { var $b = $('#cart-bar').removeClass('bump'); setTimeout(function () { $b.addClass('bump'); }, 10); setTimeout(function () { $b.removeClass('bump'); }, 350); }
  }
  // The lines of the order, as one piece of HTML. Drawn only while the order's sheet is open:
  // tapping dishes on the menu used to rebuild every line (with eight note chips each) behind
  // a closed sheet, on every tap.
  function noteChipsHtml() {
    var chips = t('noteChips'), h = '';
    for (var k = 0; k < chips.length; k++) h += '<a href="#" class="chip">' + esc(chips[k]) + '</a>';
    return h;
  }
  function renderLines() {
    var html = '';
    for (var i = 0; i < S.order.length; i++) {
      var line = S.cart[S.order[i]]; if (!line) continue;
      var it = line.item, price = line.unitPrice != null ? line.unitPrice : priceOf(it), p = photoUrl(it);
      html += '<div class="line' + (line.note ? ' noted' : '') + (line.editing ? ' editing' : '') + '" data-id="' + it.id + '">' +
        '<div class="line-row"><span class="line-ph' + (p ? ' has" style="background-image:url(' + esc(p) + ')">' : '">' + emojiOr(it.imageEmoji, 'dish')) + '</span>' +
        '<div class="line-nm"><span class="nm">' + esc(nameOf(it)) + '</span><a href="#" class="line-note-btn"><span class="ln-ic">' + ic('edit') + '</span><span class="ln-tx">' + esc(line.note ? line.note : t('addNote')) + '</span></a></div>' +
        '<div class="line-qty"><a href="#" class="qbtn q-minus">−</a><span class="qn">' + line.qty + '</span><a href="#" class="qbtn q-plus">+</a></div>' +
        '<div class="line-amt">' + esc(money(price * line.qty)) + '</div></div>' +
        '<div class="line-edit"><div class="chips">' + (line.editing ? noteChipsHtml() : '') + '</div><input type="text" class="note-in" maxlength="120" value="' + esc(line.note || '') + '" placeholder="' + esc(t('notePh')) + '"><a href="#" class="note-ok">' + esc(t('done')) + '</a></div></div>';
    }
    $('#cart-lines').html(html);
    S.linesStale = false;
  }
  function renderCart() {
    var total = 0, count = 0;
    for (var i = 0; i < S.order.length; i++) {
      var line = S.cart[S.order[i]]; if (!line) continue;
      total += (line.unitPrice != null ? line.unitPrice : priceOf(line.item)) * line.qty; count += line.qty;
    }
    if ($('#cart-dlg').hasClass('on')) renderLines(); else S.linesStale = true;
    $('#cart-total').text(money(total));
    $('#cart-count').text(count);
    $('#cb-count').text(count); $('#cb-total').text(money(total));
    $('#cart-bar').toggle(count > 0);
    if (count === 0) closeCart();
    $('#cart-empty').toggle(count === 0);
    $('#btn-send, #btn-cash, #btn-card').prop('disabled', count === 0);
    var editing = !!S.editId;
    $('#edit-strip').toggle(editing); $('#cart-dlg .dlg-box').toggleClass('editing-on', editing);
    $('#edit-tx').text(editing ? t('editing') + ' ' + S.editNumber : '');
    $('#cart-title').text(editing ? S.editNumber : t('order'));
    $('#btn-send').text(editing ? t('saveChanges') : t('sendKitchen'));
    $('#cb-label').text(editing ? t('editing') + ' ' + S.editNumber : t('viewOrder'));
    if (editing && count === 0) { $('#cart-bar').show(); }
    updateSummary();
  }
  function updateSummary() {
    $('#cart-sum').text((S.tableId ? t('table') + ' ' + S.tableName : t('walkIn')) + (S.customerName ? ' · ' + S.customerName : ''));
  }
  function openCart() { if (S.linesStale) renderLines(); $('#cart-dlg').addClass('on'); }
  function closeCart() { $('#cart-dlg').removeClass('on'); }
  $('#cart-bar').on('click', function (e) { e.preventDefault(); openCart(); });
  $('#cart-close').on('click', function (e) { e.preventDefault(); closeCart(); });
  $('#cart-dlg').on('click', function (e) { if (e.target === this) closeCart(); });
  $('#cart-lines').on('click', '.q-plus', function (e) { e.preventDefault(); var l = S.cart[$(this).closest('.line').attr('data-id')]; if (l) add(l.item, 1); });
  $('#cart-lines').on('click', '.q-minus', function (e) { e.preventDefault(); var l = S.cart[$(this).closest('.line').attr('data-id')]; if (l) add(l.item, -1); });
  // ---- notes on a line: the ✎ opens an editor under the line; chips add words, Done keeps it
  function lineOf(el) { return S.cart[$(el).closest('.line').attr('data-id')]; }
  // one handler on the name cell only: the ✎ sits inside it, and binding both would
  // run twice per tap — open, then close, so the editor never appeared
  $('#cart-lines').on('click', '.line-nm', function (e) {
    e.preventDefault();
    var l = lineOf(this); if (!l) return;
    var $line = $(this).closest('.line'), open = $line.hasClass('editing');
    $('#cart-lines .line').removeClass('editing');
    for (var id in S.cart) if (S.cart.hasOwnProperty(id)) S.cart[id].editing = false;
    if (!open) {
      l.editing = true;
      var $chips = $line.find('.chips'); if (!$chips.children().length) $chips.html(noteChipsHtml());   // made when first needed
      $line.addClass('editing'); setTimeout(function () { $line.find('.note-in').focus(); }, 30);
    }
  });
  $('#cart-lines').on('click', '.line-edit', function (e) { e.stopPropagation(); });
  $('#cart-lines').on('click', '.chip', function (e) {
    e.preventDefault();
    var $in = $(this).closest('.line-edit').find('.note-in'), cur = $.trim($in.val()), w = $(this).text();
    if (cur.indexOf(w) >= 0) return;
    $in.val(cur ? cur + ', ' + w : w);
  });
  function keepNote(el) {
    var l = lineOf(el); if (!l) return;
    l.note = $.trim($(el).closest('.line-edit').find('.note-in').val()); l.editing = false;
    renderCart();
  }
  $('#cart-lines').on('click', '.note-ok', function (e) { e.preventDefault(); keepNote(this); });
  $('#cart-lines').on('keydown', '.note-in', function (e) { if (e.keyCode === 13) { e.preventDefault(); keepNote(this); } });
  $('#cart-lines').on('change', '.note-in', function () { var l = lineOf(this); if (l) l.note = $.trim($(this).val()); });

  // ---------------------------------------------------------------- the order
  function openPos(tableId, tableName) {
    S.editId = 0; S.editNumber = ''; S.editLines = null;
    S.tableId = tableId; S.tableName = tableName;
    S.customerId = 0; S.customerName = ''; $('#pos-who').text(t('noCustomer')); $('#pos-customer').removeClass('has');
    $('#pos-table').toggleClass('has', !!tableId);
    S.cart = {}; S.order = []; S.catId = 0; $('#order-note').val(''); $('#pos-search').val(''); $('#search-clear').hide();
    $('#pos-where').text(tableId ? (t('table') + ' ' + tableName) : t('walkIn'));
    renderCats(); renderItems(); renderCart();
    show('scr-pos');
  }

  function sameAsLoaded() {
    if (!S.editLines) return false;
    var want = {}, i, l;
    for (i = 0; i < S.editLines.length; i++) { l = S.editLines[i]; want[l.menuItemId] = (want[l.menuItemId] || 0) + l.quantity; }
    var got = {};
    for (i = 0; i < S.order.length; i++) { l = S.cart[S.order[i]]; if (l) got[l.item.id] = (got[l.item.id] || 0) + l.qty; }
    for (var k in want) if (want.hasOwnProperty(k) && want[k] !== got[k]) return false;
    for (var g in got) if (got.hasOwnProperty(g) && got[g] !== want[g]) return false;
    for (i = 0; i < S.order.length; i++) { l = S.cart[S.order[i]]; if (l && l.note) { var orig = null; for (var q = 0; q < S.editLines.length; q++) if (S.editLines[q].menuItemId === l.item.id) orig = S.editLines[q].notes || ''; if (orig !== l.note) return false; } }
    return true;
  }
  function sendEdit(markPaid) {
    if (!S.order.length) { $('#send-err').text(t('empty')); return; }
    var id = S.editId, number = S.editNumber;
    $('#send-err').text(''); busy(true);
    var finish = function (o) {
      busy(false);
      $('#done-no').text((o && o.number) || number);
      $('#done-sub').text(t('saved') + ' · ' + money((o && o.total != null) ? o.total : 0) + ' · ' + (markPaid ? t('paid') : t('unpaid')));
      S.editId = 0; S.editNumber = ''; S.editLines = null; S.cart = {}; S.order = [];
      closeCart(); loadOpenInvoices(false); show('scr-done');
    };
    if (markPaid && sameAsLoaded()) {
      // nothing changed: just settle the bill, no replacement needed
      call('POST', 'api/orders/' + id + '/paid', {}, function () { finish(null); }, function (msg) { busy(false); $('#send-err').text(msg); });
      return;
    }
    var lines = [];
    for (var i = 0; i < S.order.length; i++) {
      var l = S.cart[S.order[i]]; if (!l) continue;
      lines.push({ menuItemId: l.item.id, name: l.item.name || nameOf(l.item), unitPrice: l.unitPrice != null ? l.unitPrice : priceOf(l.item), quantity: l.qty, notes: l.note || null });
    }
    call('POST', 'api/invoices/' + id + '/replace', { lines: lines, reason: $.trim($('#order-note').val()) || 'Edited on the tablet', markPaid: !!markPaid },
      finish, function (msg) { busy(false); $('#send-err').text(msg); });
  }

  function send(markPaid, method) {
    if (S.editId) { sendEdit(markPaid); return; }
    if (!S.order.length) { $('#send-err').text(t('empty')); return; }
    var items = [];
    for (var i = 0; i < S.order.length; i++) {
      var l = S.cart[S.order[i]]; if (!l) continue;
      items.push({ menuItemId: l.item.id, quantity: l.qty, notes: l.note || null });
    }
    var body = {
      storeCustomerId: S.customerId || 0, paymentMethod: method, items: items,
      notes: $.trim($('#order-note').val()) || null,
      markPaid: !!markPaid, tableId: S.tableId || null, counterSale: true
    };
    $('#send-err').text(''); busy(true);
    call('POST', 'api/orders/counter', body, function (o) {
      busy(false);
      $('#done-no').text(o.number || '');
      $('#done-sub').text((S.tableId ? t('table') + ' ' + S.tableName : t('takeaway')) + (S.customerName ? ' · ' + S.customerName : '') + ' · ' + money(o.total || 0) + ' · ' + (markPaid ? t('paid') : t('unpaid')));
      S.cart = {}; S.order = [];
      closeCart(); loadOpenInvoices(false);
      show('scr-done');
    }, function (msg) { busy(false); $('#send-err').text(msg); });
  }
  $('#btn-send').on('click', function () { send(false, 0); });
  $('#btn-cash').on('click', function () { send(true, 0); });
  $('#btn-card').on('click', function () { send(true, 1); });
  $('#btn-again').on('click', function () { openPos(0, ''); });

  // ---------------------------------------------------------------- language, sign out, start
  (function () {
    var $l = $('#lang-list');
    for (var i = 0; i < LANGS.length; i++) $l.append($('<a href="#" class="lang-row"><span class="lr-code"></span><span class="lr-nm"></span><span class="lr-ok">' + ic('check') + '</span></a>').attr('data-lang', LANGS[i][0]).find('.lr-code').text(LANGS[i][0].toUpperCase()).end().find('.lr-nm').text(LANGS[i][1]).end());
  })();
  $(document).on('click', '.lang-open', function (e) { e.preventDefault(); $('#lang-dlg').addClass('on'); });
  $('#lang-close').on('click', function (e) { e.preventDefault(); $('#lang-dlg').removeClass('on'); });
  $('#lang-dlg').on('click', function (e) { if (e.target === this) $(this).removeClass('on'); });
  $('#lang-list').on('click', '.lang-row', function (e) { e.preventDefault(); $('#lang-dlg').removeClass('on'); $(this).trigger('pick'); });
  $('#lang-list').on('pick', '.lang-row', function () { lang = $(this).attr('data-lang'); applyLang(); renderCats(); renderItems(); renderCart(); $('#pos-where').text(S.tableId ? (t('table') + ' ' + S.tableName) : t('walkIn')); $('#pos-who').text(S.customerId ? S.customerName : t('noCustomer')); });

  // ---- the account sheet: language, another business, sign out. On a phone the bar has no
  // room for a Sign out button of its own (it used to fall below the bar, out of sight), so
  // the store's avatar and the ⏻ both open this sheet, and Sign out is a button nobody can miss.
  function openAcct() {
    $('#acct-name').text(S.storeName || ''); $('#acct-av').text((S.storeName || '?').charAt(0).toUpperCase());
    $('#acct-switch').toggle(!!(S.stores && S.stores.length > 1));
    $('#acct-dlg').addClass('on');
    if (S.stores === null) call('GET', 'api/restaurants/my-stores', undefined, function (stores) {
      S.stores = stores || []; $('#acct-switch').toggle(S.stores.length > 1);
    }, function () {});
  }
  function closeAcct() { $('#acct-dlg').removeClass('on'); }
  $(document).on('click', '.acct-open', function (e) { e.preventDefault(); openAcct(); });
  $('#acct-close').on('click', function (e) { e.preventDefault(); closeAcct(); });
  $('#acct-dlg').on('click', function (e) { if (e.target === this) closeAcct(); });
  $('#acct-lang').on('click', function () { closeAcct(); });           // .lang-open opens the language sheet
  $('#acct-switch').on('click', function (e) { e.preventDefault(); closeAcct(); afterLogin(null); });
  $('#acct-out, #pick-logout').on('click', function (e) { e.preventDefault(); signOut(); });

  applyLang();
  if (S.token) {
    // Straight to the dishes with what the tablet already knows; the server confirms in the
    // background (an expired key answers 401 and lands on the sign-in). It used to wait
    // behind a "Please wait" for the store's details before drawing anything.
    enterStore(S.storeName, S.sid);
  } else {
    show('scr-login');
  }
})(jQuery);

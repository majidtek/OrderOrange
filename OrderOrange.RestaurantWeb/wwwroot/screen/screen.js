/* OrderOrange — the customer order screen for a TV in the shop.
   Plain ES5 with XMLHttpRequest: TV browsers are often old. The TV knows nothing but the
   store's screen code, so it can show order numbers and nothing else.
   Updates: one long poll waits until the store's orders change, then the board is read
   again; if the long poll is not there (an old API), a plain poll every 8 s takes over. */
(function () {
  'use strict';

  var Q = window.location.search;
  function param(name) {
    var m = new RegExp('[?&]' + name + '=([^&]+)').exec(Q);
    return m ? decodeURIComponent(m[1]) : '';
  }
  var API = (function () {
    var base = param('api') || 'https://api.orderorange.com/';
    return base.charAt(base.length - 1) === '/' ? base : base + '/';
  })();

  // ---------------------------------------------------------------- words
  var T = {
    en: { codeTitle: 'Order screen', codeSub: 'Type the screen code from Partner → Order screen.', start: 'Start', badCode: 'This code is not right. Check it in the partner app.', preparing: 'Preparing', ready: 'Ready', offline: 'Reconnecting…' },
    ar: { codeTitle: 'شاشة الطلبات', codeSub: 'اكتب رمز الشاشة من تطبيق الشريك ← شاشة الطلبات.', start: 'ابدأ', badCode: 'الرمز غير صحيح. تحقق منه في تطبيق الشريك.', preparing: 'قيد التحضير', ready: 'جاهز', offline: 'جارٍ إعادة الاتصال…' },
    fa: { codeTitle: 'صفحهٔ سفارش‌ها', codeSub: 'کد صفحه را از برنامهٔ شریک ← صفحهٔ سفارش‌ها وارد کنید.', start: 'شروع', badCode: 'این کد درست نیست. آن را در برنامهٔ شریک بررسی کنید.', preparing: 'در حال آماده‌سازی', ready: 'آماده', offline: 'در حال اتصال دوباره…' },
    ur: { codeTitle: 'آرڈر اسکرین', codeSub: 'پارٹنر ایپ ← آرڈر اسکرین سے اسکرین کوڈ لکھیں۔', start: 'شروع کریں', badCode: 'یہ کوڈ درست نہیں۔ پارٹنر ایپ میں چیک کریں۔', preparing: 'تیار ہو رہا ہے', ready: 'تیار', offline: 'دوبارہ جڑ رہا ہے…' },
    hi: { codeTitle: 'ऑर्डर स्क्रीन', codeSub: 'पार्टनर ऐप → ऑर्डर स्क्रीन से स्क्रीन कोड लिखें।', start: 'शुरू करें', badCode: 'यह कोड सही नहीं है। पार्टनर ऐप में जाँचें।', preparing: 'बन रहा है', ready: 'तैयार', offline: 'फिर से जुड़ रहा है…' },
    tr: { codeTitle: 'Sipariş ekranı', codeSub: 'Ekran kodunu Partner → Sipariş ekranı bölümünden yazın.', start: 'Başlat', badCode: 'Bu kod doğru değil. Partner uygulamasından kontrol edin.', preparing: 'Hazırlanıyor', ready: 'Hazır', offline: 'Yeniden bağlanıyor…' },
    de: { codeTitle: 'Bestellbildschirm', codeSub: 'Bildschirm-Code aus Partner → Bestellbildschirm eingeben.', start: 'Starten', badCode: 'Dieser Code stimmt nicht. Bitte in der Partner-App prüfen.', preparing: 'In Zubereitung', ready: 'Fertig', offline: 'Verbinde neu…' },
    fr: { codeTitle: 'Écran des commandes', codeSub: 'Saisissez le code de l\'écran depuis Partenaire → Écran des commandes.', start: 'Démarrer', badCode: 'Ce code n\'est pas correct. Vérifiez-le dans l\'application partenaire.', preparing: 'En préparation', ready: 'Prête', offline: 'Reconnexion…' },
    es: { codeTitle: 'Pantalla de pedidos', codeSub: 'Escribe el código de pantalla de Socio → Pantalla de pedidos.', start: 'Empezar', badCode: 'Este código no es correcto. Revísalo en la app de socio.', preparing: 'Preparando', ready: 'Listo', offline: 'Reconectando…' },
    it: { codeTitle: 'Schermo ordini', codeSub: 'Digita il codice schermo da Partner → Schermo ordini.', start: 'Avvia', badCode: 'Questo codice non è corretto. Controllalo nell\'app partner.', preparing: 'In preparazione', ready: 'Pronto', offline: 'Riconnessione…' },
    pt: { codeTitle: 'Tela de pedidos', codeSub: 'Digite o código da tela em Parceiro → Tela de pedidos.', start: 'Iniciar', badCode: 'Este código não está correto. Confira no app de parceiro.', preparing: 'Em preparo', ready: 'Pronto', offline: 'Reconectando…' },
    ru: { codeTitle: 'Табло заказов', codeSub: 'Введите код табло из приложения партнёра → Табло заказов.', start: 'Начать', badCode: 'Неверный код. Проверьте его в приложении партнёра.', preparing: 'Готовится', ready: 'Готов', offline: 'Подключение…' },
    ja: { codeTitle: '注文表示画面', codeSub: 'パートナー → 注文表示画面 の画面コードを入力してください。', start: '開始', badCode: 'コードが正しくありません。パートナーアプリで確認してください。', preparing: '調理中', ready: 'お渡し可', offline: '再接続中…' },
    zh: { codeTitle: '取餐叫号屏', codeSub: '输入合作伙伴应用 → 取餐叫号屏中的屏幕代码。', start: '开始', badCode: '代码不正确，请在合作伙伴应用中核对。', preparing: '制作中', ready: '请取餐', offline: '正在重新连接…' }
  };
  var RTL = { ar: 1, fa: 1, ur: 1 };
  function pickLang() {
    var l = (param('lang') || store('oo.screen.lang') || navigator.language || 'en').toLowerCase().substring(0, 2);
    return T[l] ? l : 'en';
  }
  var LANG;
  function t(key) { return (T[LANG] && T[LANG][key]) || T.en[key]; }
  function applyWords() {
    document.documentElement.lang = LANG;
    document.documentElement.dir = RTL[LANG] ? 'rtl' : 'ltr';
    var els = document.querySelectorAll('[data-t]');
    for (var i = 0; i < els.length; i++) els[i].innerHTML = esc(t(els[i].getAttribute('data-t')));
  }

  // ---------------------------------------------------------------- helpers
  function store(key, value) {
    try {
      if (value === undefined) return window.localStorage.getItem(key) || '';
      if (value === null) window.localStorage.removeItem(key); else window.localStorage.setItem(key, value);
    } catch (e) { /* private mode or blocked storage: the screen still works for this visit */ }
    return '';
  }
  function esc(s) {
    return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  }
  function $(id) { return document.getElementById(id); }
  function show(id) {
    var s = document.querySelectorAll('.scr');
    for (var i = 0; i < s.length; i++) s[i].className = 'scr';
    $(id).className = 'scr on';
  }
  function get(path, ok, fail, timeout) {
    var x = new XMLHttpRequest();
    x.open('GET', API + path + (path.indexOf('?') < 0 ? '?' : '&') + '_=' + new Date().getTime(), true);
    x.timeout = timeout || 20000;
    x.onreadystatechange = function () {
      if (x.readyState !== 4) return;
      if (x.status === 200) {
        var data = null;
        try { data = JSON.parse(x.responseText); } catch (e) { fail(0); return; }
        ok(data);
      } else fail(x.status);
    };
    x.ontimeout = function () { fail(0); };
    x.send();
  }

  // ---------------------------------------------------------------- state
  var CODE = '';
  var version = 0;
  var shownReady = {};      // numbers already on the ready side, so only new ones pop
  var firstBoard = true;
  var gen = 0;              // bumps when the code changes, so an old loop stops quietly

  // ---------------------------------------------------------------- board
  function render(b) {
    $('store-name').innerHTML = esc(b.storeName || '');
    $('logo').innerHTML = b.logo ? '<img src="' + esc(b.logo) + '" alt="">' : esc(b.logoEmoji || '');
    document.title = (b.storeName || 'OrderOrange') + ' — ' + t('codeTitle');

    var prep = '', i;
    for (i = 0; i < b.preparing.length; i++) prep += '<span class="num">' + esc(short(b.preparing[i])) + '</span>';
    $('list-prep').innerHTML = prep;

    var ready = '', now = {};
    for (i = 0; i < b.ready.length; i++) {
      var n = b.ready[i];
      now[n] = 1;
      var fresh = !firstBoard && !shownReady[n];
      ready += '<span class="num' + (fresh ? ' new' : '') + '">' + esc(short(n)) + '</span>';
    }
    $('list-ready').innerHTML = ready;
    shownReady = now;
    firstBoard = false;
  }

  // "MF-1027" reads as "1027" from across the room; the receipt carries the same digits.
  function short(number) {
    var m = /(\d+)$/.exec(number || '');
    return m ? m[1] : number;
  }

  function load(myGen, then) {
    get('api/screen/' + encodeURIComponent(CODE), function (b) {
      if (myGen !== gen) return;
      $('offline').className = '';
      version = b.version || 0;
      render(b);
      then();
    }, function (status) {
      if (myGen !== gen) return;
      if (status === 404) { forget(t('badCode')); return; }
      $('offline').className = 'on';
      setTimeout(function () { load(myGen, then); }, 5000);
    });
  }

  function loop(myGen) {
    load(myGen, function () { waitForChange(myGen); });
  }

  function waitForChange(myGen) {
    get('api/screen/' + encodeURIComponent(CODE) + '/wait?since=' + version, function (r) {
      if (myGen !== gen) return;
      if (r && r.version !== version) loop(myGen); else waitForChange(myGen);
    }, function (status) {
      if (myGen !== gen) return;
      // No long poll on this server (or a hiccup): look again in a few seconds.
      setTimeout(function () { loop(myGen); }, status === 404 ? 8000 : 4000);
    }, 40000);
  }

  // ---------------------------------------------------------------- code
  function begin(code) {
    CODE = code;
    store('oo.screen.code', code);
    gen++;
    firstBoard = true;
    show('scr-board');
    loop(gen);
  }
  function forget(message) {
    gen++;
    store('oo.screen.code', null);
    show('scr-code');
    $('code-err').innerHTML = esc(message || '');
    $('code-input').focus();
  }
  $('code-form').onsubmit = function (e) {
    if (e && e.preventDefault) e.preventDefault();
    var code = ($('code-input').value || '').replace(/\s+/g, '').toLowerCase();
    if (!code) return false;
    $('code-err').innerHTML = '';
    begin(code);
    return false;
  };

  // ---------------------------------------------------------------- clock
  function tick() {
    var d = new Date(), h = d.getHours(), m = d.getMinutes();
    $('clock').innerHTML = (h < 10 ? '0' : '') + h + ':' + (m < 10 ? '0' : '') + m;
  }

  // ---------------------------------------------------------------- start
  LANG = pickLang();
  if (param('lang')) store('oo.screen.lang', LANG);
  applyWords();
  tick();
  setInterval(tick, 15000);
  // A TV left on all day: reload once in the small hours so a long-running page stays fresh.
  setInterval(function () { var d = new Date(); if (d.getHours() === 4 && d.getMinutes() < 2) window.location.reload(); }, 60000);

  var start = (param('s') || store('oo.screen.code') || '').replace(/\s+/g, '').toLowerCase();
  if (start) begin(start); else { show('scr-code'); $('code-input').focus(); }
})();

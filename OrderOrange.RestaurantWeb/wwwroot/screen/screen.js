/* OrderOrange — the customer order screen for a TV in the shop.
   Plain ES5 with XMLHttpRequest: TV browsers are often old. The TV knows nothing but the
   store's screen code, so it can show order numbers and nothing else.
   Updates: one long poll waits until the store's orders change, then the board is read
   again; if the long poll is not there (an old API), a plain poll every 8 s takes over.
   The lists are patched, not redrawn: a number that stays keeps its element, so only what
   is new slides in, what is gone shrinks away, and the rest glide to their new places. */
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
  function has(el, cls) { return (' ' + el.className + ' ').indexOf(' ' + cls + ' ') >= 0; }
  function drop(el, cls) { el.className = (' ' + el.className + ' ').replace(' ' + cls + ' ', ' ').replace(/^\s+|\s+$/g, ''); }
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
  var shownReady = {};      // numbers already on the ready side, so only new ones are called out
  var firstBoard = true;
  var gen = 0;              // bumps when the code changes, so an old loop stops quietly
  var logoKey = null;

  // ---------------------------------------------------------------- lists
  // "MF-1027" reads as "1027" from across the room; the receipt carries the same digits.
  function short(number) {
    var m = /(\d+)$/.exec(number || '');
    return m ? m[1] : number;
  }

  function chip(number, cls, delay) {
    var d = document.createElement('div');
    d.className = 'num ' + cls;
    d.setAttribute('data-n', number);
    d.innerHTML = '<span class="chip"' + (delay ? ' style="animation-delay:' + delay + 'ms"' : '') + '>' + esc(short(number)) + '</span>';
    // The entry classes go once they have played: an element that is moved in the list
    // later would otherwise play them again.
    setTimeout(function () { drop(d, 'in'); }, 900 + (delay || 0));
    setTimeout(function () { drop(d, 'fresh'); }, 10500);
    return d;
  }

  function live(node) {
    while (node && has(node, 'out')) node = node.nextSibling;
    return node;
  }

  /** Where every number is right now, to glide it from there after the list changes. */
  function places(box) {
    var at = {}, kids = box.children;
    for (var i = 0; i < kids.length; i++)
      if (!has(kids[i], 'out')) at[kids[i].getAttribute('data-n')] = kids[i].getBoundingClientRect();
    return at;
  }

  function glide(box, before) {
    var kids = box.children, moved = [], i, k, was, now, dx, dy;
    for (i = 0; i < kids.length; i++) {
      k = kids[i];
      was = before[k.getAttribute('data-n')];
      if (!was || has(k, 'out')) continue;
      now = k.getBoundingClientRect();
      dx = was.left - now.left; dy = was.top - now.top;
      if (!dx && !dy) continue;
      k.style.transition = 'none';
      k.style.transform = 'translate(' + dx + 'px,' + dy + 'px)';
      moved.push(k);
    }
    if (!moved.length) return;
    box.offsetWidth;   // the starting places must be painted before the glide begins
    for (i = 0; i < moved.length; i++) {
      moved[i].style.transition = 'transform .55s cubic-bezier(.2,.8,.2,1)';
      moved[i].style.transform = '';
    }
  }

  function leave(box, node) {
    node.className += ' out';
    setTimeout(function () {
      if (node.parentNode !== box) return;
      var before = places(box);
      box.removeChild(node);
      glide(box, before);
    }, 380);
  }

  /** Makes the box show exactly `list`, in order, touching only what changed. */
  function sync(box, list, fresh, d1, d2) {
    var before = places(box), want = {}, have = {}, gone = [], kids = box.children, i, k, n;
    for (i = 0; i < list.length; i++) want[list[i]] = 1;
    for (i = 0; i < kids.length; i++) {
      k = kids[i];
      if (has(k, 'out')) continue;
      n = k.getAttribute('data-n');
      if (want[n]) have[n] = k; else gone.push(k);
    }
    for (i = 0; i < gone.length; i++) leave(box, gone[i]);

    box.className = 'nums' + (list.length > d2 ? ' d2' : list.length > d1 ? ' d1' : '');
    var ref = live(box.firstChild), made = 0;
    for (i = 0; i < list.length; i++) {
      k = have[list[i]];
      if (!k) box.insertBefore(chip(list[i], fresh[list[i]] ? 'in fresh' : 'in', firstBoard ? 70 * made++ : 0), ref);
      else if (k === ref) ref = live(k.nextSibling);
      else box.insertBefore(k, ref);
    }
    glide(box, before);
  }

  // ---------------------------------------------------------------- the call-out
  var spotQueue = [], spotBusy = false;
  function callOut(number) {
    spotQueue.push(number);
    if (spotQueue.length > 4) spotQueue.shift();   // a rush: the list itself shows the rest
    nextSpot();
  }
  function nextSpot() {
    if (spotBusy || !spotQueue.length) return;
    spotBusy = true;
    $('spot-num').innerHTML = esc(short(spotQueue.shift()));
    var s = $('spot');
    s.className = 'on';
    setTimeout(function () {
      s.className = 'on off';
      setTimeout(function () { s.className = ''; spotBusy = false; nextSpot(); }, 420);
    }, spotQueue.length ? 2300 : 3600);
  }

  // ---------------------------------------------------------------- board
  function render(b) {
    var preparing = b.preparing || [], ready = b.ready || [], i;
    $('store-name').innerHTML = esc(b.storeName || '');
    var key = b.logo || b.logoEmoji || '';
    if (key !== logoKey) {
      logoKey = key;
      $('logo').innerHTML = b.logo ? '<img src="' + esc(b.logo) + '" alt="">' : esc(b.logoEmoji || '');
    }
    document.title = (b.storeName || 'OrderOrange') + ' — ' + t('codeTitle');

    var fresh = {}, now = {};
    for (i = 0; i < ready.length; i++) {
      now[ready[i]] = 1;
      if (!firstBoard && !shownReady[ready[i]]) fresh[ready[i]] = 1;
    }
    sync($('list-prep'), preparing, {}, 12, 24);
    sync($('list-ready'), ready, fresh, 8, 18);
    $('count-prep').innerHTML = preparing.length;
    $('count-ready').innerHTML = ready.length;

    // Oldest first, so the numbers are called in the order the kitchen finished them.
    for (i = ready.length - 1; i >= 0; i--) if (fresh[ready[i]]) callOut(ready[i]);
    shownReady = now;
    firstBoard = false;
  }

  function online(yes) {
    $('offline').className = yes ? '' : 'on';
    $('live').className = yes ? '' : 'off';
  }

  function load(myGen, then) {
    get('api/screen/' + encodeURIComponent(CODE), function (b) {
      if (myGen !== gen) return;
      online(true);
      version = b.version || 0;
      render(b);
      then();
    }, function (status) {
      if (myGen !== gen) return;
      if (status === 404) { forget(t('badCode')); return; }
      online(false);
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
  function clearBoard() {
    $('list-prep').innerHTML = '';
    $('list-ready').innerHTML = '';
    shownReady = {};
    spotQueue = [];
    firstBoard = true;
    logoKey = null;
  }
  function begin(code) {
    CODE = code;
    store('oo.screen.code', code);
    gen++;
    clearBoard();
    show('scr-board');
    loop(gen);
  }
  function forget(message) {
    gen++;
    store('oo.screen.code', null);
    clearBoard();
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
    $('clock').innerHTML = (h < 10 ? '0' : '') + h + '<i>:</i>' + (m < 10 ? '0' : '') + m;
  }

  // ---------------------------------------------------------------- start
  LANG = pickLang();
  if (param('lang')) store('oo.screen.lang', LANG);
  // Light by default; "?theme=dark" suits a dim room, and the TV remembers the choice.
  if (param('theme')) store('oo.screen.theme', param('theme') === 'dark' ? 'dark' : null);
  if ((param('theme') || store('oo.screen.theme')) === 'dark') document.documentElement.className = 'dark';
  applyWords();
  tick();
  setInterval(tick, 15000);
  // A TV left on all day: reload once in the small hours so a long-running page stays fresh.
  setInterval(function () { var d = new Date(); if (d.getHours() === 4 && d.getMinutes() < 2) window.location.reload(); }, 60000);

  var start = (param('s') || store('oo.screen.code') || '').replace(/\s+/g, '').toLowerCase();
  if (start) begin(start); else { show('scr-code'); $('code-input').focus(); }
})();

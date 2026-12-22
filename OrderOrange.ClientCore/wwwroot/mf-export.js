// Saving a report and printing a report. Both start on the server or in Blazor and
// finish here, because only the browser can put a file on disk or open a print dialog.
window.mfExport = {
    // The workbook arrives as base64 over the SignalR circuit. A Blob keeps it out of
    // the URL — a 2 MB data: URI is refused outright by Safari and truncated by others.
    saveBase64(base64, filename, mime) {
        if (!base64) return false;
        try {
            const bin = atob(base64);
            const bytes = new Uint8Array(bin.length);
            for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
            const blob = new Blob([bytes], { type: mime || 'application/octet-stream' });
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = filename || 'report.xlsx';
            // Must be in the document for Firefox to honour the click.
            document.body.appendChild(a);
            a.click();
            a.remove();
            // Revoked on the next tick: too early and the download never starts.
            setTimeout(() => URL.revokeObjectURL(url), 4000);
            return true;
        } catch (e) {
            console.error('mfExport.saveBase64', e);
            return false;
        }
    },

    // A file the SERVER builds on demand (the guest's invoice PDF): fetched here so the
    // page can show progress while it is made, then handed to the browser as a download.
    // A plain <a target=_blank> to the same URL left a blank tab for 20+ seconds with no
    // sign of life (Majed 2026-09-07: "download invoice pdf not working, no progress").
    // `progress` (optional) is a .NET object with PdfProgress(int): -1 while the server
    // is still making the file, then 0–100 as the bytes arrive.
    async fetchAndSave(url, filename, mime, progress) {
        const report = async pct => { if (!progress) return; try { await progress.invokeMethodAsync('PdfProgress', pct); } catch (e) { } };
        try {
            await report(-1);
            const res = await fetch(url, { credentials: 'omit', cache: 'no-store' });
            if (!res.ok) return false;
            const type = mime || res.headers.get('Content-Type') || 'application/octet-stream';
            const total = parseInt(res.headers.get('Content-Length') || '0', 10);
            let blob;
            if (res.body && res.body.getReader) {
                const reader = res.body.getReader(); const chunks = []; let got = 0, lastPct = -1;
                while (true) {
                    const { done, value } = await reader.read();
                    if (done) break;
                    chunks.push(value); got += value.length;
                    const pct = total > 0 ? Math.min(99, Math.round(got * 100 / total)) : -1;
                    if (pct !== lastPct) { lastPct = pct; await report(pct); }
                }
                blob = new Blob(chunks, { type });
            } else {
                blob = await res.blob();
            }
            await report(100);
            const link = URL.createObjectURL(blob.type === type ? blob : new Blob([blob], { type }));
            const a = document.createElement('a');
            a.href = link;
            a.download = filename || 'file';
            document.body.appendChild(a);
            a.click();
            a.remove();
            setTimeout(() => URL.revokeObjectURL(link), 60000);
            return true;
        } catch (e) {
            console.error('mfExport.fetchAndSave', e);
            return false;
        }
    },

    // Blazor has just rendered the print-only sheet into the DOM. Give the browser one
    // frame to lay it out before print() freezes it, or the first page comes out blank.
    //
    // paper: 'a4' (the stylesheet's own page), or '80' / '58' — a receipt roll. A roll has no
    // page size a stylesheet could name (the printer's driver knows its paper), so for those
    // the A4 page rule is switched off for this one print: the page is whatever the chosen
    // printer feeds, with no margins, and the sheet lays itself out 72 mm / 48 mm wide.
    //
    // Inside the Partner app the sheet goes to the shop's own cashier printer when the app
    // can do that (window.ooPrintReport, in the app's index.html): Android's WebView has no
    // print dialog at all, so this button did nothing there (Majed 2026-12-22: "Daily report
    // printing not working"). When the app declines, the dialog below is used as before.
    async print(paper) {
        if (window.ooPrintReport) {
            await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
            try { if (await window.ooPrintReport(paper)) return true; }
            catch (e) { console.error('mfExport.print (app)', e); alert(String(e && e.message || e)); return true; }
        }
        return window.mfExport.printDialog(paper);
    },

    // The paper a report is laid out for. A browser prints what was picked; the Partner app
    // on Android cannot print A4, so there it answers with its cashier printer's roll.
    async paperFor(paper) {
        try { if (window.ooReportPaper) return (await window.ooReportPaper(paper)) || paper; } catch (e) { }
        return paper;
    },

    printDialog(paper) {
        const old = document.getElementById('rx-page');
        if (old) old.remove();
        if (paper === '80' || paper === '58') {
            const style = document.createElement('style');
            style.id = 'rx-page';
            style.textContent = '@media print { @page { size: auto; margin: 0; } }';
            document.head.appendChild(style);
            // Gone again once the print window closes, or the next A4 report would be cut to it.
            window.addEventListener('afterprint', () => style.remove(), { once: true });
        }
        return new Promise(resolve => {
            requestAnimationFrame(() => {
                requestAnimationFrame(() => {
                    try { window.print(); } catch (e) { console.error('mfExport.print', e); }
                    resolve(true);
                });
            });
        });
    },
};

// ---------- Printing ----------
// The browser does not print receipts any more. Paper is the job of the OrderOrange
// Partner app (Android + Windows), which drives the shop's own printers from .NET —
// so the RawBT bridge, the ESC/POS rasteriser and the hidden self-printing frame that
// used to live here are gone. mfExport.print above stays: that is the A4 REPORT sheet,
// which is a document, not a receipt.

// ---------- Browser notifications (partner portal) ----------
// New orders, guest chats, stock alarms — the bell's items, surfaced as SYSTEM
// notifications so a backgrounded tab (or a tablet on the counter) still rings.
// Android Chrome only allows notifications through a service worker; desktop
// takes them either way.
window.mfNotify = {
    async init() {
        try {
            if (!('Notification' in window)) return 'unsupported';
            if ('serviceWorker' in navigator) {
                try { await navigator.serviceWorker.register('/notify-sw.js'); } catch { }
            }
            if (Notification.permission === 'default') return await Notification.requestPermission();
            return Notification.permission;
        } catch { return 'error'; }
    },
    async show(title, body, url) {
        try {
            if (!('Notification' in window) || Notification.permission !== 'granted') return;
            const opts = {
                body: body || '',
                icon: '/_content/OrderOrange.ClientCore/logo.svg',
                badge: '/_content/OrderOrange.ClientCore/logo.svg',
                tag: 'oo-' + (title || '') + (body || ''),
                data: { url: url || '/' },
            };
            if ('serviceWorker' in navigator) {
                const reg = await navigator.serviceWorker.getRegistration();
                if (reg) { await reg.showNotification(title, opts); return; }
            }
            const n = new Notification(title, opts);
            n.onclick = () => { try { window.focus(); if (url) location.href = url; n.close(); } catch { } };
        } catch { }
    },
};

// ---------- Web Push subscription (partner) ----------
// Called with the store's VAPID public key once permission is granted: subscribes this
// browser and returns the subscription for the API to keep. From then on the SERVER
// rings the device — no open tab required.
window.mfNotify.subscribePush = async function (vapidPublicKey) {
    try {
        if (!('serviceWorker' in navigator) || !('PushManager' in window)) return null;
        if (Notification.permission !== 'granted') return null;
        const reg = await navigator.serviceWorker.ready;
        const toKey = (s) => {
            const pad = '='.repeat((4 - s.length % 4) % 4);
            const raw = atob((s + pad).replace(/-/g, '+').replace(/_/g, '/'));
            return Uint8Array.from(raw, c => c.charCodeAt(0));
        };
        let sub = await reg.pushManager.getSubscription();
        sub ??= await reg.pushManager.subscribe({
            userVisibleOnly: true,
            applicationServerKey: toKey(vapidPublicKey),
        });
        const j = sub.toJSON();
        return { endpoint: sub.endpoint, p256dh: j.keys.p256dh, auth: j.keys.auth };
    } catch (e) { return null; }
};

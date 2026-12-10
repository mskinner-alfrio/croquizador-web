// Copia local de la aplicación para usarla sin Internet. Preparar.ps1 pone la lista de archivos y una marca por versión.
const VERSION = 'croquizador-5a9578c4e758', FILES = ['./', 'app.css', 'cad/solid-engine.js', 'cad/vendor/occt.js', 'cad/vendor/occt.wasm', 'cad/vendor/replicad.js', 'cad/viewer.js', 'cad/worker.js', 'icons/icon-180.png', 'icons/icon-192.png', 'icons/icon-512.png', 'index.html', 'js/app.js', 'js/assembly.js', 'js/cad.js', 'js/code.js', 'js/config.js', 'js/draw.js', 'js/drive.js', 'js/machining.js', 'js/model.js', 'js/pack.js', 'js/pdf.js', 'js/plan.js', 'js/qr.js', 'js/setdraw.js', 'js/setplan.js', 'js/sets.js', 'js/sheet.js', 'js/store.js', 'js/sync.js', 'js/ui.js', 'js/visor-web.js', 'licencias/AVISO.txt', 'licencias/FreeType-FTL.txt', 'licencias/OCCT-Exception.txt', 'licencias/OpenCascadeJS-LGPL-2.1.txt', 'licencias/RapidJSON-MIT.txt', 'licencias/Replicad-MIT.txt', 'manifest.webmanifest', 'visor.html'];
self.addEventListener('install', e => e.waitUntil(caches.open(VERSION).then(c => c.addAll(FILES.map(f => new Request(f, { cache: 'no-cache' })))).then(() => self.skipWaiting())));
self.addEventListener('activate', e => e.waitUntil(caches.keys().then(k => Promise.all(k.filter(n => n.startsWith('croquizador-') && n !== VERSION).map(n => caches.delete(n)))).then(() => self.clients.claim())));
self.addEventListener('fetch', e => {
  if (e.request.method !== 'GET' || new URL(e.request.url).origin !== location.origin) return;
  e.respondWith(caches.open(VERSION).then(async c => (await c.match(e.request, { ignoreSearch: true })) || fetch(e.request)));
});

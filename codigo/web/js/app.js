import * as M from './model.js';
import * as D from './draw.js';
import * as X from './machining.js';
import * as plan from './plan.js';
import * as cad from './cad.js';
import * as store from './store.js';
import * as drive from './drive.js';
import * as sheet from './sheet.js';
import * as sets from './sets.js';
import * as pack from './pack.js';
import { encode, decode } from './code.js';
import { $, esc, matcher, ask, say, asking, dismiss, screen, open, shut, wait, broke, paper, safe, verb, deliver, choose } from './ui.js';

const KEY = 'croquizador.pieza';
const stored = () => { try { const p = JSON.parse(localStorage.getItem(KEY)); return p?.SchemaVersion === 7 && p.Elements?.length && (!M.editable(p) || !M.validate(p)) ? p : null; } catch { return null; } };
let part = stored() || M.create(), shown = structuredClone(part), selected = (part.Elements.find(M.isCrown) || part.Elements[0]).Id;
let face = 'left', exact = null, mesh = null, timer = 0, saveFailed = false, pending = null, baseline = '', docs = [], shelf = 'parts';
/** Pieza de una versión posterior: se enseña, pero no se toca. */
const locked = () => !M.editable(part);
const dirty = () => JSON.stringify(part) !== baseline;
const shape = ({ Code, Name, Machine, Position, Notes, Material, Treatment, Hardness, Finish, Tolerance, PhotoPath, UpdatedUtc, CreatedUtc, DocumentId, ...p }) => JSON.stringify([p.Elements.map(({ Label, ...e }) => e), p]);
const same = r => !!r && r.key === shape(shown);

// ---- Inicio ----
const atHome = () => document.body.classList.contains('home'), cover = on => { document.body.classList.toggle('home', on); $('#home').inert = !on; for (const s of ['header', 'nav', 'main', 'footer']) $(s).inert = on; };
function home() { $('#resumecode').textContent = `${part.Code}${part.Name ? ' · ' + part.Name : ''}`; $('.resume').hidden = !(dirty() && !locked() && touched()); $('#partsnote').textContent = docs.length ? `${docs.length === 1 ? '1 pieza guardada' : docs.length + ' piezas guardadas'}. Busca por código, nombre o máquina.` : 'Aquí quedan las piezas que guardes. Busca por código, nombre o máquina.'; cloud(); cover(true); }
const GO = { resume: () => cover(false), sprocket: () => fresh('sprocket'), shaft: () => fresh('shaft'), parts: () => { shelf = 'parts'; catalog(); }, sets: () => { shelf = 'sets'; catalog(); } };
$('#home').onclick = ev => { const b = ev.target.closest('[data-go]'); if (b) GO[b.dataset.go](); };
/** Con un conjunto esperando detrás de la pieza, primero se cierra ese conjunto. */
$('#gohome').onclick = async () => { if (await sheet.close() && ($('#back').hidden || await sets.leave())) home(); };
$('#by').textContent = `Creado por Kolopenco · Web ${M.VERSION}`; cover(true);

// ---- Vistas ----
function paint() {
  const views = same(exact) ? exact.views : M.editable(shown) ? D.quick(shown) : null;
  if (!views) { for (const b of ['#front', '#side']) $(b).innerHTML = '<p class="wait">Calculando la pieza…</p>'; return; }
  for (const [box, view] of [[$('#front'), face], [$('#side'), 'side']]) {
    const w = box.clientWidth, h = box.clientHeight; if (w < 40 || h < 40) continue;
    const pen = new D.SvgPen(), side = view === 'side', cell = { x: 0, y: 0, w, h }; let up = side ? 40 : 38, down = side ? 34 : 36, f;
    for (let i = 0; i < (side ? 3 : 1); i++) { f = D.frame(shown, view, null, { x: 34, y: up, w: w - 68, h: Math.max(20, h - up - down) }); if (side) { const r = D.dimensions(D.dry, shown, view, f, cell, 1.45, false); up = Math.min(h * .55, 22 + r.up); down = 12 + r.down; } }
    let hits = '';
    if (side) for (const { e, from, to } of M.starts(shown)) {
      const x = f.tx + from * f.scale, wide = (to - from) * f.scale;
      if (e.Id === selected) D.rect(pen, x, f.ty - M.outer(e) / 2 * f.scale, wide, M.outer(e) * f.scale, { stroke: null, fill: '#d1e6f5' });
      hits += `<rect data-id="${esc(e.Id)}" x="${x}" y="0" width="${wide}" height="${h}" fill="transparent"/>`;
    }
    D.dimensions(pen, shown, view, f, cell, 1.45, false); D.drawView(pen, shown, view, views[view], f, D.TEXT, 1.3);
    pen.out.push(hits); box.innerHTML = pen.svg(w, h, 'role="img"');
  }
}
const cog = e => { const z = Math.min(16, e.Teeth || 16), pts = []; for (let i = 0; i < z * 4; i++) { const a = Math.PI * 2 * i / (z * 4), q = [13, 13, 16, 16][i % 4]; pts.push(`${(18 + Math.sin(a) * q).toFixed(1)},${(18 - Math.cos(a) * q).toFixed(1)}`); } return `<polygon points="${pts.join(' ')}"/><circle cx="18" cy="18" r="4"/>`; };
const picture = p => `<i><svg viewBox="0 0 36 36" fill="#d9e8f3" stroke="#194e77">${M.isShaft(p) ? '<path d="M3 14H11V10H25V14H33V22H25V26H11V22H3Z"/>' : cog(p.Elements.find(M.isCrown) || {})}</svg>${p.PhotoPath ? `<img alt="" data-photo="${esc(p.PhotoPath)}" hidden>` : ''}</i>`;
/** Las fotos se leen de la base de datos del navegador, así que llegan un instante después. */
const pictures = box => box.querySelectorAll('img[data-photo]').forEach(i => store.photoUrl(i.dataset.photo).then(u => { if (u) { i.src = u; i.hidden = false; } }).catch(() => {}));
function strip() {
  const shaft = M.isShaft(part); $('#addcrown').hidden = shaft; $('#addbody').textContent = shaft ? '＋ Tramo' : '＋ Cuerpo';
  $('#strip').innerHTML = part.Elements.map(e => `<button data-id="${esc(e.Id)}" class="${e.Id === selected ? 'on' : ''}"><small>${M.isCrown(e) ? 'CORONA' : shaft ? 'TRAMO' : 'CUERPO'}</small><b>${esc(M.title(e).replace(/NaN|null/g, '—'))}</b><svg viewBox="0 0 36 36" fill="#d9e8f3" stroke="#194e77">${M.isCrown(e) ? cog(e) : '<path d="M8 8V28A10 4 0 0 0 28 28V8"/><ellipse cx="18" cy="8" rx="10" ry="4"/>'}</svg></button>`).join('');
  document.body.classList.toggle('locked', locked()); title();
}
const title = () => { $('#code').textContent = part.Code; $('#save').disabled = !dirty() || locked(); $('#sub').textContent = locked() ? 'Solo para ver: es de una versión posterior' : part.Name || (baseline ? 'Guardado en el catálogo' : `${M.isShaft(part) ? 'Eje' : 'Piñón'} nuevo, sin guardar`); };

// ---- Cambios ----
/** Motivo por el que la pieza no se puede hacer; un campo sin número no llega nunca a guardarse. */
const fault = () => M.validate(part) || (JSON.stringify(part, (k, v) => typeof v === 'number' && !Number.isFinite(v) ? '\u0000' : v).includes('\\u0000') ? 'Corrige los campos marcados.' : null);
const status = s => { $('#status').textContent = saveFailed ? 'Sin guardar: el navegador no lo permite' : s; };
const problem = s => { $('#problem').hidden = !s; $('#problem').textContent = s || ''; };
function refresh(now) {
  const error = locked() ? null : fault(); problem(error); clearTimeout(timer);
  if (!error) { shown = structuredClone(part); try { localStorage.setItem(KEY, JSON.stringify(part)); saveFailed = false; } catch { saveFailed = true; } }
  strip(); paint();
  $('#open3d').disabled = !!error; $('#openplan').disabled = !!error;
  if (error) { status('Última pieza válida'); return; }
  if (same(exact)) { status('Vista exacta'); return; }
  if (pending && pending.key !== shape(shown)) cad.cancel();
  status('Vista rápida'); timer = setTimeout(() => work(false), now ? 0 : 700);
}
cad.onProgress(s => { if (!same(exact)) status(s || 'Vista rápida'); const w = $('#waiting'); if (w && s) w.textContent = s; });

/** Pide las vistas exactas y, si se abre el visor, también la malla 3D. */
function work(want3D) {
  const p = shown, key = shape(p), needViews = !same(exact), mode = want3D ? (needViews ? 'all' : 'mesh') : 'views';
  if (!needViews && (!want3D || same(mesh))) return Promise.resolve();
  if (pending?.key === key) { if (pending.mode === mode || pending.mode === 'all') return pending.job; if (want3D) return pending.job.then(() => work(true)); }
  clearTimeout(timer);
  const mine = pending = { key, mode };
  mine.job = cad.generate(p, mode).then(r => {
    if (r.views) exact = { key, views: r.views }; if (r.mesh) mesh = { key, data: r };
    if (key === shape(shown)) { status('Vista exacta'); paint(); }
  }).catch(e => { if (e.name !== 'AbortError' && key === shape(shown)) { status('Vista rápida'); problem(e.message); } throw e; })
    .finally(() => { if (pending === mine) pending = null; });
  mine.job.catch(() => {}); return mine.job;
}
const select = id => { selected = id; strip(); paint(); };
const pick = id => { sheet.reset(); select(id); if (!locked()) sheet.show(); };
sheet.setup({
  part: () => part, valid: () => shown, selected: () => selected, pick: select, refresh, error: fault,
  revert() { const { Code, Name } = part; part = { ...structuredClone(shown), Code, Name }; if (!part.Elements.some(e => e.Id === selected)) selected = part.Elements[0].Id; refresh(); },
});

// Mantener pulsada una tarjeta y arrastrarla cambia su sitio en la pieza; un toque la edita y deslizar recorre la lista.
{
  const box = $('#strip'); let hold = 0, drag = null, at = null, moved = false, glide = 0;
  const cards = () => [...box.children];
  const layout = () => { // cada tarjeta se aparta con suavidad; nada salta al soltar
    const x = at.x - drag.x + box.scrollLeft - drag.scroll; drag.card.style.transform = `translateX(${x}px) scale(1.04)`;
    const mid = drag.left + x + drag.wide / 2; drag.to = drag.rest.filter(c => c.left + c.wide / 2 < mid).length;
    drag.rest.forEach((c, i) => { const shift = (i >= drag.to ? 1 : 0) - (i >= drag.from ? 1 : 0); c.card.style.transform = shift ? `translateX(${shift * (drag.wide + 9)}px)` : ''; });
  };
  const edge = () => { if (!drag) return; const r = box.getBoundingClientRect(), v = at.x < r.left + 44 ? -7 : at.x > r.right - 44 ? 7 : 0; if (v) { const old = box.scrollLeft; box.scrollLeft += v; if (box.scrollLeft !== old) layout(); } glide = requestAnimationFrame(edge); };
  const lift = card => {
    const all = cards().map(c => ({ card: c, left: c.offsetLeft, wide: c.offsetWidth })), from = cards().indexOf(card);
    drag = { card, from, to: from, x: at.x, scroll: box.scrollLeft, left: all[from].left, wide: all[from].wide, rest: all.filter((_, i) => i !== from) };
    box.classList.add('sorting'); card.classList.add('lift'); navigator.vibrate?.(12); edge();
  };
  const drop = keep => {
    clearTimeout(hold); if (!drag) return; const { card, from, to, rest } = drag; cancelAnimationFrame(glide);
    const end = keep ? rest.slice(Math.min(from, to), Math.max(from, to)).reduce((a, c) => a + c.wide + 9, 0) * Math.sign(to - from) : 0;
    if (!keep) rest.forEach(c => { c.card.style.transform = ''; });
    card.classList.add('land'); card.style.transform = `translateX(${end}px)`; drag = null; moved = true;
    setTimeout(() => { box.classList.remove('sorting'); if (keep && to !== from) { const [e] = part.Elements.splice(from, 1); part.Elements.splice(to, 0, e); selected = e.Id; const s = box.scrollLeft; refresh(); box.scrollLeft = s; } else strip(); moved = false; }, 230);
  };
  box.addEventListener('pointerdown', ev => { const card = ev.target.closest('button'); if (!card || locked() || drag || moved || !ev.isPrimary) return; at = { x: ev.clientX, y: ev.clientY, x0: ev.clientX, y0: ev.clientY, id: ev.pointerId }; hold = setTimeout(() => lift(card), ev.pointerType === 'mouse' ? 160 : 320); });
  addEventListener('pointermove', ev => { if (!at || ev.pointerId !== at.id) return; at.x = ev.clientX; at.y = ev.clientY; if (drag) layout(); else if (Math.hypot(at.x - at.x0, at.y - at.y0) > 9) clearTimeout(hold); });
  addEventListener('pointerup', ev => { if (at?.id === ev.pointerId) drop(true); }); addEventListener('pointercancel', ev => { if (at?.id === ev.pointerId) drop(false); });
  // Con una tarjeta en la mano, el dedo ya no desliza la lista.
  box.addEventListener('touchmove', ev => { if (drag) ev.preventDefault(); }, { passive: false });
  box.addEventListener('contextmenu', ev => ev.preventDefault());
  box.addEventListener('click', ev => { const b = ev.target.closest('button'); if (b && !moved && !drag) pick(b.dataset.id); });
}

$('#side').onclick = ev => { const hit = ev.target.closest('[data-id]'); if (hit) pick(hit.dataset.id); };
$('#face').onclick = ev => { const b = ev.target.closest('button'); if (!b) return; face = b.dataset.v; for (const x of $('#face').children) x.classList.toggle('on', x === b); paint(); };
const add = e => { if (part.Elements.length >= 128) { say('Pieza completa', 'Una pieza admite 128 elementos como máximo.'); return; } part.Elements.push(e); selected = e.Id; refresh(); sheet.reset(); sheet.show(); $('#strip').lastElementChild.scrollIntoView({ behavior: 'smooth', inline: 'end', block: 'nearest' }); };
$('#addbody').onclick = () => add(M.body()); $('#addcrown').onclick = () => add(M.crown());

// ---- 3D, plano y ficha ----
$('#open3d').onclick = async () => {
  open('3d', `${part.Code} · 3D`, wait('Preparando el sólido…'));
  try {
    await work(true); if (screen.name !== '3d') return;
    const f = document.createElement('iframe'); f.src = 'visor.html'; f.title = 'Pieza en 3D'; f.onload = () => f.contentWindow.showCAD?.(mesh.data); $('#fullbody').replaceChildren(f);
  } catch (e) { broke(e); }
};
$('#openplan').onclick = async () => {
  open('plan', `Plano ${part.Code}`, wait('Preparando el plano…'));
  try {
    const [code] = await Promise.all([plan.prepare(shown), work(false)]); if (screen.name !== 'plan') return;
    paper(plan.preview(shown, exact.views, code), new File([plan.pdf(shown, exact.views, code)], `${safe(shown.Code + (shown.Name ? ' ' + shown.Name : ''))}.pdf`, { type: 'application/pdf' }));
  } catch (e) { broke(e); }
};
function info() {
  const off = locked() ? 'disabled' : '', used = sets.usedIn(part.DocumentId), row = ([k, t, n]) => `<label class="wide">${t}${n ? `<textarea data-f="${k}" rows="3" maxlength="1000" ${off}>${esc(part[k])}</textarea>` : `<input data-f="${k}" ${off} maxlength="120" autocomplete="off" value="${esc(part[k])}">`}</label>`;
  open('info', `Ficha ${part.Code}`, `<div class="text"><div class="grid">${[['Name', 'Nombre'], ['Machine', 'Máquina'], ['Position', 'Posición'], ['Material', 'Material · opcional'], ['Treatment', 'Tratamiento · opcional'], ['Notes', 'Observaciones', true]].map(row).join('')}</div>
    <h3>Foto de la pieza</h3><div id="photo"></div>${used.length ? `<h3>Usada en</h3><div class="row">${used.map(a => `<button class="btn" data-set="${esc(a.DocumentId)}">${esc(a.Code)}${a.Name ? ' · ' + esc(a.Name) : ''}</button>`).join('')}</div>` : ''}<p class="note">${locked() ? 'Esta pieza es de una versión posterior: aquí solo se puede ver.' : 'Pulsa «Guardar» para que quede en el catálogo.'}</p></div>`); photo();
}
async function photo() {
  const box = $('#photo'); if (!box) return; const url = part.PhotoPath ? await store.photoUrl(part.PhotoPath).catch(() => '') : '';
  box.innerHTML = (url ? `<img class="photo" src="${url}" alt="Foto de la pieza">` : part.PhotoPath ? '<p class="note">La foto todavía no ha llegado a este dispositivo.</p>' : '') + (locked() ? '' : `<div class="row"><button class="btn" data-photoadd>${part.PhotoPath ? 'Cambiar foto' : 'Añadir foto'}</button>${part.PhotoPath ? '<button class="btn danger" data-photodel>Quitar foto</button>' : ''}</div>`);
}
$('#openinfo').onclick = info;

// ---- Menú ----
const menu = $('#menu'), TYPES = { sprocket: 'Piñón', shaft: 'Eje' };
function openMenu(ev) {
  ev.stopPropagation(); if (!menu.hidden) { menu.hidden = true; return; } const set = sets.shown(), away = [['import', 'Importar un catálogo'], ['export', 'Exportar el catálogo'], ['data', 'Datos de la aplicación'], ['legal', 'Licencias']], rows = set ? [['setcopy', 'Duplicar el conjunto'], sets.saved() && ['setdel', 'Eliminar el conjunto', 'danger']]
    : atHome() ? [['uncode', 'Importar con código'], ...away] : [['parts', 'Catálogo'], ['sprocket', 'Piñón nuevo'], ['shaft', 'Eje nuevo'], ['set', 'Conjunto nuevo'], baseline && ['copy', 'Duplicar la pieza'], !locked() && ['mirror', 'Invertir la pieza'], ['code', 'Copiar el código'], ['uncode', 'Importar con código'], baseline && ['del', 'Eliminar del catálogo', 'danger']];
  menu.innerHTML = rows.filter(Boolean).map(([m, t, look]) => `<button data-m="${m}" class="${look || ''}">${t}</button>`).join(''); menu.hidden = false; menu.scrollTop = 0;
}
$('#more').onclick = $('#homemore').onclick = $('#setmore').onclick = openMenu;
document.addEventListener('click', ev => { if (!menu.contains(ev.target)) menu.hidden = true; });
const DO = {
  parts: GO.parts,
  sprocket: () => fresh('sprocket'), shaft: () => fresh('shaft'), set: newSet, setcopy: () => sets.duplicate(), setdel: () => sets.erase(), copy: async () => { if (await leave()) try { show(await store.duplicate(JSON.parse(baseline))); await docsChanged(); drive.changed(); } catch (e) { say('No se ha duplicado', e.message); } }, del: erase,
  async mirror() { if (fault()) { say('Revisa la pieza', fault()); return; } part = X.mirror(part); refresh(); },
  async code() {
    if (fault()) { say('Revisa la pieza', fault()); return; } let text; try { text = await encode(part); } catch (e) { say('No hay código', e.message); return; }
    if (await ask('Código de la pieza', 'Con este texto se recupera la geometría en Windows, Android o aquí. No lleva la ficha ni las fotos.', [['Cerrar'], ['Copiar', 'main']], `<textarea id="cep" rows="5" readonly>${text}</textarea>`) !== 1) return;
    try { await navigator.clipboard.writeText(text); say('Copiado', 'Pégalo donde lo necesites.'); } catch { say('No se ha podido copiar', 'Mantén pulsado el código y elige «Copiar».'); }
  },
  async uncode(text = '') {
    if (!await leave()) return; const go = ask('Importar con código', 'Pega el código que empieza por CEP. Entra como pieza nueva.', [['Cancelar'], ['Importar', 'main']], `<textarea id="cep" rows="5" autocapitalize="characters" autocomplete="off" spellcheck="false">${esc(text)}</textarea>`); if (await go !== 1) return; text = $('#cep').value;
    try { const p = await decode(text, 'PM-0000'), bad = M.validate(p); if (bad) throw Error(`La pieza del código no se puede hacer: ${bad}`); const q = await store.importOne(p); await docsChanged(); show(q); cover(false); drive.changed(); say('Pieza importada', `${q.Code} ya está en el catálogo.`); } catch (e) { await say('No se ha importado', e.message); DO.uncode(text); }
  },
  async import() {
    const f = await choose(); if (!f) return;
    try {
      const b = await pack.read(new Uint8Array(await f.arrayBuffer())), what = `${b.docs.length} pieza(s)${b.sets.length ? ` y ${b.sets.length} conjunto(s)` : ''}`;
      if (await ask('Importar un catálogo', `El archivo trae ${what}. Se añaden a lo que ya tienes: nada se sustituye, y lo que coincida de número entra con otro nuevo.`, [['Cancelar'], ['Importar', 'main']]) !== 1) return;
      const r = await store.importPack(b); await docsChanged(); await sets.reload(); list(); if (atHome()) home(); drive.changed(); say('Catálogo importado', `Piezas añadidas: ${r.docs}. Conjuntos añadidos: ${r.sets}.${r.renamed ? ` Con número nuevo: ${r.renamed}.` : ''}`);
    } catch (e) { say('No se ha importado', e.message); }
  },
  async export() {
    try {
      const cat = await store.load(), all = await store.loadSets(); if (!cat.docs.length && !all.length) { say('Nada que exportar', 'Todavía no hay piezas guardadas en el catálogo.'); return; }
      const f = new File([await pack.write(cat, all, store.photo)], `Croquizador ${new Date().toISOString().slice(0, 10)}.cecatalogo`, { type: 'application/octet-stream' });
      if (await ask('Catálogo listo', `${cat.docs.length} pieza(s) y ${all.length} conjunto(s) con sus fotos, ${Math.max(.1, f.size / 1e6).toFixed(1).replace('.', ',')} MB. Se abre con Windows, Android o esta web.`, [['Cerrar'], [verb(f), 'main']]) === 1) deliver(f);
    } catch (e) { say('No se ha exportado', e.message); }
  },
  data() {
    const s = n => n ? (n / 1000).toFixed(1).replace('.', ',') + ' s' : 'todavía no', app = matchMedia('(display-mode:standalone)').matches || navigator.standalone;
    const rows = [['Versión', `Web ${M.VERSION}`], ['Motor 3D listo en', s(cad.stats.load)], ['Último cálculo', s(cad.stats.last)], ['Sin Internet', 'Comprobando…'], ['Abierta como aplicación', app ? 'Sí' : 'No, en el navegador'], ['Último error', cad.stats.error || 'Ninguno'], ['Dispositivo', `${navigator.userAgent} · ${innerWidth}×${innerHeight}`]];
    open('data', 'Datos de la aplicación', `<dl class="text">${rows.map(([k, v]) => `<dt>${k}</dt><dd>${esc(v)}</dd>`).join('')}</dl>`);
    offline().then(t => { const o = document.querySelectorAll('#fullbody dd')[3]; if (o) o.textContent = t; });
  },
  legal() { open('legal', 'Licencias', wait('Cargando…')); fetch('licencias/AVISO.txt').then(r => r.text()).then(t => { if (screen.name === 'legal') $('#fullbody').innerHTML = `<div class="text" style="white-space:pre-wrap">${esc(t)}</div>`; }).catch(broke); },
};
menu.onclick = async ev => { const m = ev.target.dataset.m; if (!m) return; menu.hidden = true; if (await sheet.close()) DO[m](); };
async function offline() { if (!('serviceWorker' in navigator)) return 'Este navegador no lo permite'; const r = await navigator.serviceWorker.getRegistration(); return r?.active ? 'Lista para usarse sin conexión' : r ? 'Guardándose…' : 'Todavía no'; }

// El teclado del iPhone tapa la parte de abajo: el panel sube lo justo para que se vea lo que se escribe.
const vv = window.visualViewport;
if (vv) { const fit = () => document.documentElement.style.setProperty('--kb', Math.max(0, Math.round(innerHeight - vv.height - vv.offsetTop)) + 'px'); vv.addEventListener('resize', fit); vv.addEventListener('scroll', fit); }
new ResizeObserver(() => paint()).observe($('main'));
addEventListener('keydown', ev => { if (ev.key === 'Escape') { if (asking()) dismiss(); else if (screen.name) shut(); else sheet.close(); } });

// ---- Guardar ----
async function docsChanged() { docs = (await store.load()).docs; sets.reindex(); list(); }
function show(doc) { part = structuredClone(doc); shown = structuredClone(part); baseline = JSON.stringify(part); selected = (part.Elements.find(M.isCrown) || part.Elements[0]).Id; problem(''); refresh(true); }
async function keep() {
  const bad = fault(); if (bad) { say('Revisa la pieza', bad); return false; }
  try { const old = part.Code; show(await store.save(part)); await docsChanged(); drive.changed(); navigator.storage?.persist?.().catch(() => {}); if (part.Code !== old) await say('Guardada con otro número', `${old} ya estaba en el catálogo: esta pieza pasa a ser ${part.Code}.`); return true; }
  catch (e) { say('No se ha guardado', e.message); return false; }
}
$('#save').onclick = async () => { if (await sheet.close()) keep(); };
/** Antes de cambiar de pieza: lo que no está guardado no se pierde sin preguntar. */
async function leave() {
  if (!await sheet.close()) return false; if (!dirty() || locked() || !touched()) return true;
  const n = await ask('Cambios sin guardar', `${part.Code} tiene cambios sin guardar.`, [['Cancelar'], ['Descartar', 'danger'], ['Guardar', 'main']]); return n === 1 || n === 2 && await keep();
}
/** Una pieza recién creada y sin tocar no merece la pregunta. */
const touched = () => { if (baseline) return true; const bare = p => JSON.stringify({ ...p, DocumentId: 0, Code: 0, Elements: p.Elements.map(e => ({ ...e, Id: 0 })) }); return bare(part) !== bare(M.create(part.DocumentType)); };
async function fresh(type) {
  if (!await leave()) return; const p = M.create(type); try { p.Code = await store.reserve(type); } catch { /* sin catálogo se queda el número inicial; al guardar se comprueba */ }
  show(p); baseline = ''; title(); cover(false); if (screen.name) shut();
}
async function erase() {
  const code = part.Code, used = sets.usedIn(part.DocumentId), linked = drive.email() ? ' También se borrará de Google Drive y de tus otros dispositivos.' : '', inside = used.length ? `\n\nEstá montada en ${used.map(a => a.Code).join(', ')}: allí quedará su hueco.` : '';
  if (await ask(`Eliminar ${code}`, `Se quitará del catálogo. Su número no se vuelve a usar.${linked}${inside}`, [['Cancelar'], ['Eliminar', 'danger']]) !== 1) return;
  try { await store.remove(part.DocumentId); await docsChanged(); drive.changed(); baseline = JSON.stringify(part); await fresh(part.DocumentType); home(); GO.parts(); } catch (e) { say('No se ha eliminado', e.message); }
}

// ---- Catálogo y conjuntos ----
const brief = p => p.Elements.filter(M.isCrown).map(e => M.title(e)).slice(0, 2).join(' + ') || `${TYPES[p.DocumentType]} · ${p.Elements.length} ${M.isShaft(p) ? 'tramos' : 'cuerpos'} · ${M.fmt(M.total(p))} mm`;
function list() {
  const box = $('#items'); if (!box) return; const ok = matcher($('#find').value), item = (key, pic, code, name, small, more = '') => `<button class="item" data-${key}>${pic}<span><b>${esc(code)}${name ? ' · ' + esc(name) : ''}</b><small>${esc(small)}</small></span>${more}</button>`;
  const rows = shelf === 'sets' ? sets.list.filter(a => sets.matches(a, ok)).map(a => item(`set="${esc(a.DocumentId)}"`, `<i class="thumb">${sets.thumb(a)}</i>`, a.Code, a.Name, [a.Machine, sets.brief(a)].filter(Boolean).join(' · ')))
    : docs.filter(p => ok([p.Code, p.Name, p.Machine, p.Position, brief(p), ...sets.usedIn(p.DocumentId).map(a => a.Code)])).sort((a, b) => String(b.UpdatedUtc || '').localeCompare(String(a.UpdatedUtc || ''))).map(p => item(`open="${esc(p.DocumentId)}"`, picture(p), p.Code, p.Name, [p.Machine, brief(p)].filter(Boolean).join(' · '), M.editable(p) ? '' : '<em>Solo ver</em>'));
  const none = (shelf === 'sets' ? sets.list : docs).length ? 'Nada coincide con la búsqueda.' : shelf === 'sets' ? 'Todavía no hay conjuntos. Crea uno para dibujar cómo van montados los piñones de una máquina.' : 'Todavía no hay piezas. Crea una con «Nuevo» y pulsa «Guardar».';
  box.innerHTML = rows.join('') || `<p class="wait">${none}</p>`; pictures(box);
}
function cloud() {
  const who = drive.email(), s = drive.state;
  const text = !who ? 'Comparte el catálogo con Windows y Android.' : s.syncing ? 'Sincronizando…' : s.text ? s.text[0].toUpperCase() + s.text.slice(1) : s.pending ? 'Hay cambios sin enviar.' : 'Toca para ver si hay cambios.';
  for (const box of document.querySelectorAll('.cloud')) if (!drive.available) box.hidden = true; else box.innerHTML = `<div><b>Google Drive</b><small>${who ? esc(who) + '<br>' : ''}${esc(text)}${s.unreadable.length ? `<br>Sin poder leer: ${esc(s.unreadable.join(', '))}. Siguen intactas en Drive.` : ''}</small></div><button class="btn ${who ? '' : 'main'}" data-sync ${s.syncing ? 'disabled' : ''}>${who ? 'Sincronizar' : 'Conectar'}</button>${who ? '<button class="btn" data-off>Desconectar</button>' : ''}`;
}
const tabs = () => `<div class="seg" id="shelf"><button data-shelf="parts" class="${shelf === 'parts' ? 'on' : ''}">Piezas</button><button data-shelf="sets" class="${shelf === 'sets' ? 'on' : ''}">Conjuntos</button></div>`;
async function catalog() {
  open('catalog', 'Catálogo', `<div class="list">${tabs()}<div class="tools"><input id="find" type="search" autocomplete="off" placeholder="Buscar" aria-label="Buscar"><button class="btn main" data-new>＋ Nuevo</button></div><div class="cloud"></div><div id="items"></div></div>`);
  cloud(); try { docs = (await store.load()).docs; await sets.reload(); sets.reindex(); list(); } catch (e) { const b = $('#items'); if (b) b.innerHTML = `<p class="wait">No se puede leer el catálogo: ${esc(e.message)}</p>`; }
}
async function newSet() { if (!await sets.leave()) return; await sets.create(); if (screen.name) shut(); }
async function openSet(key) { const now = sets.current(); if (now?.DocumentId === key) sets.enter(); else { const a = sets.list.find(x => x.DocumentId === key); if (!a || !await sets.leave()) return; sets.openSet(a); } $('#back').hidden = true; shut(); }
sets.setup({
  docs: () => docs, picture, pictures, changed: () => { list(); drive.changed(); }, linked: () => !!drive.email(), closed: () => { $('#back').hidden = true; },
  async openPart(d) { if (d.DocumentId !== part.DocumentId) { if (!await leave()) return; show(d); } cover(false); sets.hide(); $('#back').textContent = `‹ Volver a ${sets.current().Code}`; $('#back').hidden = false; },
});
$('#back').onclick = async () => { if (await sheet.close()) { $('#back').hidden = true; sets.enter(); } };
$('#setclose').onclick = async () => { if (await sets.leave()) { home(); GO.sets(); } };
$('#fullbody').addEventListener('input', ev => {
  const t = ev.target, k = t.dataset.f; if (t.id === 'find') list(); if (!k) return; part[k] = t.value.trim(); refresh();
});
for (const s of ['#fullbody', '#home']) $(s).addEventListener('click', async ev => {
  const b = ev.target.closest('button'); if (!b) return; const d = b.dataset;
  if (d.shelf) { shelf = d.shelf; for (const x of $('#shelf').children) x.classList.toggle('on', x === b); list(); }
  else if ('new' in d) { if (shelf === 'sets') newSet(); else { const n = await ask('Pieza nueva', '', [['Cancelar']], '<button class="btn" data-pick="sprocket">Piñón</button><button class="btn" data-pick="shaft">Eje</button>'); if (n) fresh(n); } }
  else if (d.open) { const p = docs.find(x => x.DocumentId === d.open); if (p && (p.DocumentId === part.DocumentId || await leave())) { if (p.DocumentId !== part.DocumentId) show(docs.find(x => x.DocumentId === d.open) || p); if (sets.shown()) sets.hide(); cover(false); shut(); } }
  else if (d.set) openSet(d.set);
  else if ('photoadd' in d) { const f = await choose('image/*'); if (f) try { part.PhotoPath = (await store.keepPhoto(f)).ref; refresh(); photo(); } catch (e) { say('No se ha añadido la foto', e.message); } }
  else if ('photodel' in d) { part.PhotoPath = ''; refresh(); photo(); }
  else if ('sync' in d) drive.email() ? drive.sync() : drive.connect();
  else if ('off' in d && await ask('Desconectar Google Drive', 'Tu catálogo se queda en este dispositivo y lo que ya está en Drive no se toca. Solo se deja de sincronizar.', [['Cancelar'], ['Desconectar', 'danger']]) === 1) drive.disconnect();
});
/** Ha llegado algo de Drive: se refresca la lista y, si lo que está abierto no tiene cambios, se pone lo nuevo. */
drive.onChange(async report => {
  cloud(); if (!report) return;
  if (report.downloaded || report.deletedHere || report.notices.length) {
    docs = (await store.load()).docs; sets.reindex(); await sets.synced(); list(); if (atHome()) home(); const mine = docs.find(p => store.identity(p.DocumentId) === store.identity(part.DocumentId));
    if (baseline && !dirty()) { if (mine && JSON.stringify(mine) !== baseline) { if (await sheet.close()) show(mine); } else if (!mine) { baseline = ''; title(); } }
  }
  if (report.notices.length) say('Google Drive', report.notices.join('\n\n'));
}, () => { const open = new Set(), set = sets.current(); if (dirty() && baseline) open.add(store.identity(part.DocumentId)); if (set && sets.dirty()) open.add(store.identity(set.DocumentId)); return open; });

refresh(true);
store.load().then(async cat => {
  docs = cat.docs; const mine = docs.find(p => store.identity(p.DocumentId) === store.identity(part.DocumentId)); if (mine) { baseline = JSON.stringify(mine); title(); }
  if (atHome()) home(); await sets.reload(); sets.reindex(); await store.tidyPhotos([part.PhotoPath, ...sets.photos()]).catch(() => {});
  const left = sets.draft(); if (left && (left.Nodes.length || left.Photo)) { if (await ask('Conjunto sin guardar', `${left.Code} se quedó con cambios sin guardar. ¿Quieres recuperarlo?`, [['Recuperar', 'main'], ['Descartar', 'danger']]) === 0) sets.openSet(left, true); else sets.dropDraft(); }
  const trouble = await drive.start(); if (trouble) say('Google Drive', trouble);
}).catch(() => { saveFailed = true; });
// La copia para usarla sin Internet espera a que el motor esté listo, para no descargarlo dos veces a la vez.
if ('serviceWorker' in navigator) cad.ready.catch(() => {}).then(() => navigator.serviceWorker.register('sw.js').catch(() => {}));

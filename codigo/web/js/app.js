import * as M from './model.js';
import * as D from './draw.js';
import * as plan from './plan.js';
import * as cad from './cad.js';
import * as store from './store.js';
import * as drive from './drive.js';

const $ = s => document.querySelector(s), KEY = 'croquizador.pieza', esc = s => String(s).replace(/[&<>"]/g, c => `&#${c.charCodeAt(0)};`);
const stored = () => { try { const p = JSON.parse(localStorage.getItem(KEY)); return p?.SchemaVersion === 7 && p.Elements?.length && (!M.editable(p) || !M.validate(p)) ? p : null; } catch { return null; } };
let part = stored() || M.create(), shown = structuredClone(part), selected = (part.Elements.find(M.isCrown) || part.Elements[0]).Id;
let face = 'left', tab = 'element', exact = null, mesh = null, timer = 0, full = '', saveFailed = false, pending = null, baseline = '', docs = [];
/** Pieza con algo que la web no edita: se enseña, pero no se toca. */
const locked = () => !M.editable(part);
const dirty = () => JSON.stringify(part) !== baseline;
const shape = ({ Code, Name, Machine, Position, Notes, Material, Treatment, Hardness, Finish, Tolerance, PhotoPath, UpdatedUtc, CreatedUtc, DocumentId, ...p }) => JSON.stringify([p.Elements.map(({ Label, ...e }) => e), p]);
const same = r => !!r && r.key === shape(shown);
const current = () => part.Elements.find(e => e.Id === selected) || part.Elements[0];

// ---- Vistas ----
function paint() {
  const only = !M.editable(shown), views = same(exact) ? exact.views : only ? null : D.quick(shown);
  if (!views) { for (const b of ['#front', '#side']) $(b).innerHTML = '<p class="wait">Calculando la pieza…</p>'; return; }
  const shown_ = shown.DocumentType === 'shaft' ? { ...shown, Keyway: false } : shown;
  for (const [box, view] of [[$('#front'), face], [$('#side'), 'side']]) {
    const w = box.clientWidth, h = box.clientHeight; if (w < 40 || h < 40) continue;
    const pen = new D.SvgPen(), side = view === 'side', up = side ? 22 + Math.min(3, shown.Elements.length) * 18 : 38;
    const f = D.frame(shown, view, null, { x: 34, y: up, w: w - 68, h: Math.max(20, h - up - (side ? 34 : 36)) });
    let hits = '';
    if (side) for (const { e, from, to } of M.starts(shown)) {
      const x = f.tx + from * f.scale, wide = (to - from) * f.scale;
      if (e.Id === selected) D.rect(pen, x, f.ty - M.outer(e) / 2 * f.scale, wide, M.outer(e) * f.scale, { stroke: null, fill: '#d1e6f5' });
      hits += `<rect data-id="${esc(e.Id)}" x="${x}" y="0" width="${wide}" height="${h}" fill="transparent"/>`;
    }
    D.dimensions(pen, shown_, view, f, { x: 0, y: 0, w, h }, 1.45, false); D.drawView(pen, shown_, view, views[view], f, D.TEXT, 1.3);
    pen.out.push(hits); box.innerHTML = pen.svg(w, h, 'role="img"');
  }
}
const cog = e => { const z = Math.min(16, e.Teeth || 16), pts = []; for (let i = 0; i < z * 4; i++) { const a = Math.PI * 2 * i / (z * 4), q = [13, 13, 16, 16][i % 4]; pts.push(`${(18 + Math.sin(a) * q).toFixed(1)},${(18 - Math.cos(a) * q).toFixed(1)}`); } return `<polygon points="${pts.join(' ')}"/><circle cx="18" cy="18" r="4"/>`; };
function strip() {
  $('#strip').innerHTML = part.Elements.map(e => `<button data-id="${esc(e.Id)}" class="${e.Id === selected ? 'on' : ''}"><small>${M.isCrown(e) ? 'CORONA' : 'CUERPO'}</small><b>${esc(M.title(e).replace('NaN', '—'))}</b><svg viewBox="0 0 36 36" fill="#d9e8f3" stroke="#194e77">${M.isCrown(e) ? cog(e) : '<path d="M8 8V28A10 4 0 0 0 28 28V8"/><ellipse cx="18" cy="8" rx="10" ry="4"/>'}</svg></button>`).join('');
  document.body.classList.toggle('locked', locked()); title();
}

const title = () => { $('#code').textContent = part.Code; const d = dirty(); $('#save').disabled = !d || locked(); $('#sub').textContent = locked() ? 'Solo para ver en la web' : part.Name || (baseline ? 'Guardado en el catálogo' : 'Piñón nuevo, sin guardar'); };

// ---- Cambios ----
const status = s => { $('#status').textContent = saveFailed ? 'Sin guardar: el navegador no lo permite' : s; };
const problem = s => { $('#problem').hidden = !s; $('#problem').textContent = s || ''; };
function refresh(now) {
  const error = locked() ? null : M.validate(part); problem(error); clearTimeout(timer);
  if (!error) { shown = structuredClone(part); try { localStorage.setItem(KEY, JSON.stringify(part)); saveFailed = false; } catch { saveFailed = true; } }
  strip(); paint();
  $('#open3d').disabled = !!error; $('#openplan').disabled = !!error || locked();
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
const pick = id => { selected = id; tab = 'element'; strip(); paint(); if (!locked()) sheet(); };

// ---- Panel de medidas ----
const number = s => { const t = String(s).trim().replace(',', '.'); return /^(\d+\.?\d*|\.\d+)$/.test(t) ? Number(t) : NaN; };
const field = (key, label, value, whole) => `<label>${label}<input data-k="${key}" inputmode="${whole ? 'numeric' : 'decimal'}" autocomplete="off" enterkeyhint="done" value="${Number.isFinite(value) ? M.fmt(value) : ''}"></label>`;
const seg = (name, values, now) => `<div class="seg">${values.map(([k, t]) => `<button data-${name}="${k}" class="${k === now ? 'on' : ''}">${t}</button>`).join('')}</div>`;
function sheet() {
  const e = current(), i = part.Elements.indexOf(e), crown = M.isCrown(e), last = i === part.Elements.length - 1, off = v => v ? 'disabled' : '', box = $('#sheet');
  let html = `<div class="who2"><button class="disc" data-go="-1" aria-label="Elemento anterior" ${off(!i)}>‹</button><div><h2></h2><p>Elemento ${i + 1} de ${part.Elements.length}</p></div><button class="disc" data-go="1" aria-label="Elemento siguiente" ${off(last)}>›</button></div>`
    + seg('tab', [['element', crown ? 'Corona' : 'Cuerpo'], ['bore', 'Agujero y chavetero']], tab);
  if (tab === 'bore') html += `<div class="grid"><div class="wide">${field('Bore', 'Diámetro del agujero, igual en toda la pieza (mm)', part.Bore)}</div><label class="tick wide"><input type="checkbox" data-c="Keyway" ${part.Keyway ? 'checked' : ''}>Chavetero interior</label>${part.Keyway ? field('KeyWidth', 'Ancho (mm)', part.KeyWidth) + field('KeyDepth', 'Profundidad (mm)', part.KeyDepth) : ''}</div>`;
  else if (crown) html += seg('family', [['chain', 'Cadena'], ['gear', 'Módulo']], e.Family) + `<div class="grid">${e.Family === 'gear' ? field('Module', 'Módulo', e.Module) : `<label>Cadena<select data-chain>${M.chains.map(c => `<option ${c.code === e.ChainCode ? 'selected' : ''}>${c.code}</option>`).join('')}</select></label>`}${field('Teeth', 'Dientes · 6 a 120', e.Teeth, true)}${field('Width', 'Ancho de la corona (mm)', e.Width)}${field('OuterDiameter', 'Ø exterior medido (mm)', e.OuterDiameter)}</div><p class="note" id="calc"></p>`;
  else html += seg('section', [['round', 'Circular'], ['square', 'Cuadrada']], e.Section) + `<div class="grid">${field('Diameter', e.Section === 'square' ? 'Lado (mm)' : 'Diámetro (mm)', e.Diameter)}${field('Length', 'Longitud (mm)', e.Length)}</div>`;
  html += `<p class="note err" id="sheeterr" role="alert"></p><div class="row"><button class="btn" data-move="-1" ${off(!i)}>‹ Mover</button><button class="btn" data-move="1" ${off(last)}>Mover ›</button><button class="btn danger" data-del ${off(part.Elements.length < 2)}>Quitar</button><button class="btn main" data-close>Listo</button></div>`;
  box.innerHTML = html; box.inert = false; document.body.classList.add('sheet'); hint();
}
function hint() {
  const e = current(), c = $('#calc'), out = M.outer(e); $('#sheet .who2 h2').textContent = M.title(e).replace('NaN', '—');
  if (c) c.textContent = `Ø exterior ${Number.isFinite(out) ? M.fmt(out) : '—'} mm. Con un 0 se calcula solo.`;
  $('#sheeterr').textContent = M.validate(part) || '';
}
function closeSheet() {
  if (!document.body.classList.contains('sheet')) return;
  if (M.validate(part)) { const { Code, Name } = part; part = { ...structuredClone(shown), Code, Name }; if (!part.Elements.some(e => e.Id === selected)) selected = part.Elements[0].Id; refresh(); }
  document.activeElement?.blur(); document.body.classList.remove('sheet'); $('#sheet').inert = true;
}
const change = f => { f(); refresh(); sheet(); };
$('#sheet').addEventListener('input', ev => {
  const t = ev.target, k = t.dataset.k; if (!k) return;
  const v = number(t.value); t.classList.toggle('bad', Number.isNaN(v)); (['Bore', 'KeyWidth', 'KeyDepth'].includes(k) ? part : current())[k] = v; refresh(); hint();
});
$('#sheet').addEventListener('change', ev => {
  const t = ev.target; if (t.dataset.c) change(() => { part[t.dataset.c] = t.checked; }); else if ('chain' in t.dataset) change(() => M.applyChain(current(), M.chains.find(c => c.code === t.value)));
});
$('#sheet').addEventListener('keydown', ev => { if (ev.key === 'Enter' && ev.target.tagName === 'INPUT') ev.target.blur(); });
$('#sheet').addEventListener('click', ev => {
  const b = ev.target.closest('button'); if (!b) return; const d = b.dataset, e = current(), i = part.Elements.indexOf(e);
  if ('close' in d) closeSheet();
  else if (d.tab) { tab = d.tab; sheet(); }
  else if (d.go) { selected = part.Elements[i + Number(d.go)].Id; strip(); paint(); sheet(); }
  else if (d.family) change(() => { e.Family = d.family; e.OuterDiameter = 0; if (d.family === 'chain') M.applyChain(e, M.chains.find(c => c.code === e.ChainCode) || M.chains[6]); });
  else if (d.section) change(() => { e.Section = d.section; });
  else if (d.move) change(() => { part.Elements.splice(i, 1); part.Elements.splice(i + Number(d.move), 0, e); });
  else if ('del' in d) change(() => { part.Elements.splice(i, 1); selected = part.Elements[Math.max(0, i - 1)].Id; });
});
$('#shade').onclick = closeSheet;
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
const add = e => { if (part.Elements.length >= 24) return; part.Elements.push(e); selected = e.Id; tab = 'element'; refresh(); sheet(); $('#strip').lastElementChild.scrollIntoView({ behavior: 'smooth', inline: 'end', block: 'nearest' }); };
$('#addbody').onclick = () => add(M.body()); $('#addcrown').onclick = () => add(M.crown());

// ---- Pantallas completas: 3D, plano, ficha y datos de la prueba ----
function open(name, title, html) { full = name; $('#fulltitle').textContent = title; $('#fullbody').innerHTML = html; $('#share').hidden = true; $('#full').inert = false; document.body.classList.add('full'); }
function shut() { document.activeElement?.blur(); full = ''; document.body.classList.remove('full'); $('#full').inert = true; setTimeout(() => { if (!full) $('#fullbody').innerHTML = ''; }, 360); }
$('#closefull').onclick = shut;
const wait = s => `<p class="wait" id="waiting">${s}</p>`;
const broke = e => { const w = $('#waiting'); if (w) w.textContent = e.message || 'No se ha podido preparar. Vuelve a intentarlo.'; };
$('#open3d').onclick = async () => {
  open('3d', `${part.Code} · 3D`, wait('Preparando el sólido…'));
  try {
    await work(true); if (full !== '3d') return;
    const f = document.createElement('iframe'); f.src = 'visor.html'; f.title = 'Pieza en 3D'; f.onload = () => f.contentWindow.showCAD?.(mesh.data); $('#fullbody').replaceChildren(f);
  } catch (e) { broke(e); }
};
let file = null;
$('#openplan').onclick = async () => {
  open('plan', `Plano ${part.Code}`, wait('Preparando el plano…'));
  try {
    await work(false); if (full !== 'plan') return;
    const name = (shown.Code + (shown.Name ? ' ' + shown.Name : '')).replace(/[\\/:*?"<>|]/g, '-');
    file = new File([plan.pdf(shown, exact.views)], `${name}.pdf`, { type: 'application/pdf' });
    $('#fullbody').innerHTML = `<div class="paper">${plan.preview(shown, exact.views)}</div>`; $('.paper').onclick = ev => ev.currentTarget.classList.toggle('big');
    $('#share').textContent = navigator.canShare?.({ files: [file] }) && matchMedia('(pointer:coarse)').matches ? 'Compartir' : 'Descargar'; $('#share').hidden = false;
  } catch (e) { broke(e); }
};
$('#share').onclick = async () => {
  if ($('#share').textContent === 'Compartir') { try { await navigator.share({ files: [file] }); return; } catch (e) { if (e.name === 'AbortError') return; } }
  const a = document.createElement('a'), url = URL.createObjectURL(file); a.href = url; a.download = file.name; a.click(); setTimeout(() => URL.revokeObjectURL(url), 60000);
};
$('#openinfo').onclick = () => open('info', 'Ficha', `<div class="text"><div class="grid">${[['Code', 'Código'], ['Name', 'Nombre'], ['Machine', 'Máquina'], ['Position', 'Posición'], ['Material', 'Material'], ['Notes', 'Observaciones']].map(([k, t]) => `<label class="wide">${t}<input data-f="${k}" ${locked() ? 'disabled' : ''} maxlength="${k === 'Notes' ? 300 : 60}" autocomplete="off" value="${esc(part[k])}"></label>`).join('')}</div><p class="note">${locked() ? 'Esta pieza solo se puede ver en la web.' : 'Pulsa «Guardar» para que quede en el catálogo.'}</p></div>`);
$('#fullbody').addEventListener('input', ev => { const k = ev.target.dataset.f; if (!k) return; part[k] = ev.target.value.trim() || (k === 'Code' ? shown.Code : ''); refresh(); });

const menu = $('#menu');
menu.innerHTML = '<button data-m="fresh">Piñón nuevo</button><button data-m="copy">Duplicar la pieza</button><button data-m="del">Eliminar del catálogo</button><button data-m="data">Datos de la prueba</button><button data-m="legal">Licencias</button>';
$('#more').onclick = ev => { ev.stopPropagation(); menu.hidden = !menu.hidden; for (const k of ['copy', 'del']) menu.querySelector(`[data-m=${k}]`).hidden = !baseline; };
document.addEventListener('click', ev => { if (!menu.contains(ev.target)) menu.hidden = true; });
menu.onclick = ev => {
  const m = ev.target.dataset.m; if (!m) return; menu.hidden = true;
  if (m === 'fresh') fresh();
  if (m === 'copy') leave().then(async ok => { if (ok) try { await show(await store.duplicate(part)); drive.changed(); } catch (e) { say('No se ha duplicado', e.message); } });
  if (m === 'del') erase();
  if (m === 'data') {
    const s = n => n ? (n / 1000).toFixed(1).replace('.', ',') + ' s' : 'todavía no', app = matchMedia('(display-mode:standalone)').matches || navigator.standalone;
    const rows = [['Versión', `Web ${M.VERSION}`], ['Motor 3D listo en', s(cad.stats.load)], ['Último cálculo', s(cad.stats.last)], ['Sin Internet', 'Comprobando…'], ['Abierta como aplicación', app ? 'Sí' : 'No, en el navegador'], ['Último error', cad.stats.error || 'Ninguno'], ['Dispositivo', `${navigator.userAgent} · ${innerWidth}×${innerHeight}`]];
    open('data', 'Datos de la prueba', `<dl class="text">${rows.map(([k, v]) => `<dt>${k}</dt><dd>${esc(v)}</dd>`).join('')}</dl>`);
    offline().then(t => { const o = document.querySelectorAll('#fullbody dd')[3]; if (o) o.textContent = t; });
  }
  if (m === 'legal') { open('legal', 'Licencias', wait('Cargando…')); fetch('licencias/AVISO.txt').then(r => r.text()).then(t => { if (full === 'legal') $('#fullbody').innerHTML = `<div class="text" style="white-space:pre-wrap">${esc(t)}</div>`; }).catch(broke); }
};
async function offline() { if (!('serviceWorker' in navigator)) return 'Este navegador no lo permite'; const r = await navigator.serviceWorker.getRegistration(); return r?.active ? 'Lista para usarse sin conexión' : r ? 'Guardándose…' : 'Todavía no'; }

// El teclado del iPhone tapa la parte de abajo: el panel sube lo justo para que se vea lo que se escribe.
const vv = window.visualViewport;
if (vv) { const fit = () => document.documentElement.style.setProperty('--kb', Math.max(0, Math.round(innerHeight - vv.height - vv.offsetTop)) + 'px'); vv.addEventListener('resize', fit); vv.addEventListener('scroll', fit); }
new ResizeObserver(() => paint()).observe($('main'));
addEventListener('keydown', ev => { if (ev.key === 'Escape') { if (answer) answer(0); else if (full) shut(); else closeSheet(); } });
// ---- Catálogo, guardar y Google Drive ----
/** Pregunta o aviso. Devuelve el botón pulsado; fuera o Escape cuentan como el primero. */
let answer = null;
function ask(title, text, buttons) {
  answer?.(0); $('#ask h2').textContent = title; $('#ask p').textContent = text; $('#ask .row').innerHTML = buttons.map(([t, look], i) => `<button class="btn ${look || ''}" data-i="${i}">${esc(t)}</button>`).join('');
  $('#askbox').inert = false; document.body.classList.add('ask');
  return new Promise(ok => { answer = n => { answer = null; document.body.classList.remove('ask'); $('#askbox').inert = true; ok(n); }; });
}
$('#askbox').onclick = ev => { const b = ev.target.closest('button'); if (b) answer?.(Number(b.dataset.i)); else if (ev.target === $('#askbox')) answer?.(0); };
const say = (title, text) => ask(title, text, [['Entendido', 'main']]);

function show(doc) { part = structuredClone(doc); shown = structuredClone(part); baseline = JSON.stringify(part); selected = (part.Elements.find(M.isCrown) || part.Elements[0]).Id; problem(''); refresh(true); }
async function keep() {
  const bad = M.validate(part); if (bad) { say('Revisa la pieza', bad); return false; }
  try { const old = part.Code; show(await store.save(part)); docs = (await store.load()).docs; drive.changed(); navigator.storage?.persist?.().catch(() => {}); if (part.Code !== old) say('Guardada con otro número', `${old} ya estaba en el catálogo: esta pieza pasa a ser ${part.Code}.`); return true; }
  catch (e) { say('No se ha guardado', e.message); return false; }
}
$('#save').onclick = () => { closeSheet(); keep(); };
/** Antes de cambiar de pieza: lo que no está guardado no se pierde sin preguntar. */
async function leave() {
  if (!dirty() || locked() || !touched()) return true;
  const n = await ask('Cambios sin guardar', `${part.Code} tiene cambios sin guardar.`, [['Cancelar'], ['Descartar', 'danger'], ['Guardar', 'main']]); return n === 1 || n === 2 && await keep();
}
/** Una pieza recién creada y sin tocar no merece la pregunta. */
const touched = () => { if (baseline) return true; const plain = p => JSON.stringify({ ...p, DocumentId: 0, Code: 0, Elements: p.Elements.map(e => ({ ...e, Id: 0 })) }); return plain(part) !== plain(M.create()); };
async function fresh() {
  if (!await leave()) return; const p = M.create(); try { p.Code = await store.reserve('sprocket'); } catch { /* sin catálogo se queda el número inicial; al guardar se comprueba */ }
  show(p); baseline = ''; title(); if (answer) answer(0); else if (full) shut();
}
async function erase() {
  const code = part.Code, linked = drive.email() ? ' También se borrará de Google Drive y de tus otros dispositivos.' : '';
  if (await ask(`Eliminar ${code}`, `Se quitará del catálogo. Su número no se vuelve a usar.${linked}`, [['Cancelar'], ['Eliminar', 'danger']]) !== 1) return;
  try { await store.remove(part.DocumentId); drive.changed(); baseline = JSON.stringify(part); await fresh(); } catch (e) { say('No se ha eliminado', e.message); }
}

const plain = s => String(s || '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
const brief = p => p.Elements.filter(M.isCrown).map(e => M.title(e)).slice(0, 2).join(' + ') || `Eje · ${p.Elements.length} tramos · ${M.fmt(M.total(p))} mm`;
function list() {
  const find = plain($('#find')?.value).split(' ').filter(Boolean), box = $('#items'); if (!box) return;
  const rows = docs.filter(p => { const t = plain([p.Code, p.Name, p.Machine, p.Position, brief(p)].join(' ')); return find.every(w => t.includes(w)); }).sort((a, b) => String(b.UpdatedUtc || '').localeCompare(String(a.UpdatedUtc || '')));
  box.innerHTML = rows.map(p => `<button class="item" data-open="${esc(p.DocumentId)}"><i><svg viewBox="0 0 36 36" fill="#d9e8f3" stroke="#194e77">${p.DocumentType === 'shaft' ? '<path d="M3 14H11V10H25V14H33V22H25V26H11V22H3Z"/>' : cog(p.Elements.find(M.isCrown) || {})}</svg></i><span><b>${esc(p.Code)}${p.Name ? ' · ' + esc(p.Name) : ''}</b><small>${esc([p.Machine, brief(p)].filter(Boolean).join(' · '))}</small></span>${M.editable(p) ? '' : '<em>Solo ver</em>'}</button>`).join('')
    || `<p class="wait">${docs.length ? 'Nada coincide con la búsqueda.' : 'Todavía no hay piezas. Pulsa «Guardar» en la que estás dibujando.'}</p>`;
}
function cloud() {
  const box = $('#cloud'); if (!box) return; const who = drive.email(), s = drive.state; if (!drive.available) { box.hidden = true; return; }
  const text = !who ? 'Comparte el catálogo con Windows y Android.' : s.syncing ? 'Sincronizando…' : s.text ? s.text[0].toUpperCase() + s.text.slice(1) : s.pending ? 'Hay cambios sin enviar.' : 'Toca para ver si hay cambios.';
  box.innerHTML = `<div><b>Google Drive</b><small>${who ? esc(who) + '<br>' : ''}${esc(text)}${s.unreadable.length ? `<br>Sin poder leer: ${esc(s.unreadable.join(', '))}. Siguen intactas en Drive.` : ''}</small></div><button class="btn ${who ? '' : 'main'}" data-sync ${s.syncing ? 'disabled' : ''}>${who ? 'Sincronizar' : 'Conectar'}</button>${who ? '<button class="btn" data-off>Desconectar</button>' : ''}`;
}
$('#catalog').onclick = async () => {
  closeSheet(); open('catalog', 'Catálogo', '<div class="list"><div class="tools"><input id="find" type="search" placeholder="Código, nombre o máquina" autocomplete="off" aria-label="Buscar"><button class="btn main" data-new>＋ Piñón</button></div><div id="cloud"></div><div id="items"></div></div>');
  cloud(); try { docs = (await store.load()).docs; list(); } catch (e) { $('#items').innerHTML = `<p class="wait">No se puede leer el catálogo: ${esc(e.message)}</p>`; }
};
$('#fullbody').addEventListener('input', ev => { if (ev.target.id === 'find') list(); });
$('#fullbody').addEventListener('click', async ev => {
  const b = ev.target.closest('button'); if (!b) return; const d = b.dataset;
  if ('new' in d) fresh();
  else if (d.open) { const p = docs.find(x => x.DocumentId === d.open); if (p && (p.DocumentId === part.DocumentId || await leave())) { if (p.DocumentId !== part.DocumentId) show(docs.find(x => x.DocumentId === d.open) || p); shut(); } }
  else if ('sync' in d) drive.email() ? drive.sync() : drive.connect();
  else if ('off' in d && await ask('Desconectar Google Drive', 'Tu catálogo se queda en este dispositivo y lo que ya está en Drive no se toca. Solo se deja de sincronizar.', [['Cancelar'], ['Desconectar', 'danger']]) === 1) drive.disconnect();
});
/** Ha llegado algo de Drive: se refresca la lista y, si la pieza abierta no tiene cambios, se pone la nueva. */
drive.onChange(async report => {
  cloud(); if (!report) return;
  if (report.downloaded || report.deletedHere || report.notices.length) {
    docs = (await store.load()).docs; list(); const mine = docs.find(p => store.identity(p.DocumentId) === store.identity(part.DocumentId));
    if (baseline && !dirty()) { if (mine && JSON.stringify(mine) !== baseline) { closeSheet(); show(mine); } else if (!mine) { baseline = ''; title(); } }
  }
  if (report.notices.length) say('Google Drive', report.notices.join('\n\n'));
}, () => new Set(dirty() && baseline ? [store.identity(part.DocumentId)] : []));

refresh(true);
store.load().then(async cat => {
  docs = cat.docs; const mine = docs.find(p => store.identity(p.DocumentId) === store.identity(part.DocumentId)); if (mine) { baseline = JSON.stringify(mine); title(); }
  const trouble = await drive.start(); if (trouble) say('Google Drive', trouble);
}).catch(() => { saveFailed = true; });
// La copia para usarla sin Internet espera a que el motor esté listo, para no descargarlo dos veces a la vez.
if ('serviceWorker' in navigator) cad.ready.catch(() => {}).then(() => navigator.serviceWorker.register('sw.js').catch(() => {}));

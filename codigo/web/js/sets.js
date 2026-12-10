// Editor de conjuntos: mismas herramientas que Windows y Android (SetState.kt, SetScreen.kt y SetCanvas.kt).
import * as M from './model.js';
import * as A from './assembly.js';
import * as S from './setdraw.js';
import * as sheet from './setplan.js';
import * as store from './store.js';
import { SvgPen } from './draw.js';
import { $, esc, number, matcher, ask, say, button, turnIcon, open, wait, broke, paper, safe, choose, screen } from './ui.js';

const KEY = 'croquizador.conjunto', clamp = (v, a, b) => Math.min(Math.max(v, a), b), r2 = v => Math.round(v * 100) / 100, plural = (n, w) => `${n} ${w}${n === 1 ? '' : 's'}`;
let H = null, doc = null, baseline = null, selected = null, chain = null, mode = '', points = [], view = null, past = [], undoKey = null, photo = null, motion = null, lays = [], index = new Map(), frameId = 0, glide = 0;
export let list = []; // H: { docs(), picture(doc), openPart(doc), changed(), linked() }

// ---- Lista ----
export const reload = async () => { list = (await store.loadSets()).sort((a, b) => a.Code.localeCompare(b.Code)); return list; };
export const reindex = () => { index = new Map(H.docs().map(d => [store.identity(d.DocumentId), d])); if (doc) { calc(); if (shown()) render(); } };
export const resolve = n => index.get(store.identity(n.PartId)) || (n.PartId ? undefined : H.docs().find(d => d.Code.toLowerCase() === n.PartCode.toLowerCase()));
export const usedIn = key => list.filter(a => a.Nodes.some(n => A.isPart(n) && store.identity(n.PartId) === store.identity(key)));
export const matches = (a, ok) => ok([a.Code, a.Name, a.Machine, ...a.Nodes.map(n => n.PartCode)]);
export const brief = a => `${plural(a.Nodes.length, 'elemento')} · ${plural(a.Chains.length, 'cadena')}`;
export function thumb(a, w = 92, h = 62) { const pen = new SvgPen(); if (a.Nodes.length) S.drawSet(pen, a, resolve, S.fit(a, resolve, null, w, h, 5, false), { small: true }); return pen.svg(w, h); }

// ---- Documento abierto, deshacer y borrador ----
export const current = () => doc, shown = () => document.body.classList.contains('set'), dirty = () => !!doc && JSON.stringify(doc) !== JSON.stringify(baseline), saved = () => !!baseline;
const keepDraft = () => { try { if (dirty()) localStorage.setItem(KEY, JSON.stringify(doc)); else localStorage.removeItem(KEY); } catch { /* navegación privada */ } };
export const draft = () => { try { const d = JSON.parse(localStorage.getItem(KEY)); return d && A.clean(d); } catch { return null; } };
export const dropDraft = () => { try { localStorage.removeItem(KEY); } catch { /* nada */ } };
export const photos = () => [doc?.Photo?.Path, baseline?.Photo?.Path, draft()?.Photo?.Path, ...past.map(a => a.Photo?.Path)];
const node = () => doc?.Nodes.find(n => n.Id === selected);
function calc() { motion = A.solve(doc, resolve); lays = doc.Chains.map(c => ({ c, l: A.layout(c, doc, resolve) })).filter(q => q.l); }
/** Varios cambios seguidos con la misma clave (escribir, arrastrar) se deshacen de una vez. */
function edit(f, key = null) {
  const n = f(doc); if (!n || JSON.stringify(n) === JSON.stringify(doc)) return;
  if (key === null || key !== undoKey) { past.push(doc); if (past.length > 60) past.shift(); }
  undoKey = key; doc = n; keepDraft(); calc(); draw(); bar();
}
const settleDown = () => { undoKey = null; };
const tweak = (key, f, tag) => edit(a => { const n = A.node(a, key); if (!n) return null; const q = f(n, a); return { ...a, Nodes: a.Nodes.map(o => o.Id === key ? q : o) }; }, tag);
const onPhoto = (f, tag) => edit(a => a.Photo && { ...a, Photo: { ...a.Photo, ...f(a.Photo) } }, tag);
function undo() {
  if (chain) { chain = { ...chain, stops: chain.stops.slice(0, -1) }; render(); return; } if (!past.length) return;
  const old = doc.Photo?.Path; doc = past.pop(); undoKey = null; if (!node()) selected = null; if (!doc.Photo) mode = ''; keepDraft(); calc(); if (doc.Photo?.Path !== old) loadPhoto(); render();
}
const setMode = m => { mode = m; points = []; render(); };

export async function openSet(a, fresh = false) {
  doc = structuredClone(a); baseline = fresh ? list.find(q => q.DocumentId === a.DocumentId) || null : structuredClone(a);
  selected = chain = null; mode = ''; points = []; past = []; undoKey = null; view = null; calc(); keepDraft(); enter(); await loadPhoto(); view = null; draw();
}
export function enter() { if (!doc) return; $('#setview').inert = false; document.body.classList.add('set'); render(); }
export function hide() { document.activeElement?.blur(); document.body.classList.remove('set'); $('#setview').inert = true; }
function drop() { doc = baseline = null; past = []; photo = null; dropDraft(); hide(); H.closed(); }
/** Cierra el conjunto. Con cambios sin guardar, pregunta. */
export async function leave() {
  if (!doc) return true;
  if (dirty() && (baseline || doc.Nodes.length || doc.Name || doc.Photo)) { const n = await ask('Cambios sin guardar', `${doc.Code} tiene cambios sin guardar.`, [['Cancelar'], ['Descartar', 'danger'], ['Guardar', 'main']]); if (n === 0 || n === 2 && !await keep()) return false; }
  drop(); return true;
}
async function keep() {
  if (chain) { say('Cadena sin terminar', 'Termina la cadena o cancélala antes de guardar.'); return false; }
  try {
    const old = doc.Code; doc = await store.saveSet(doc); baseline = structuredClone(doc); dropDraft(); await reload(); H.changed(); render();
    if (doc.Code !== old) await say('Guardado con otro número', `${old} ya estaba en el catálogo: este conjunto pasa a ser ${doc.Code}.`); return true;
  } catch (e) { say('No se ha guardado', e.message); return false; }
}
export async function create() { try { await openSet(A.create(await store.reserveSet()), true); } catch (e) { say('No se ha podido crear', e.message); } }
/** Ha llegado algo de Drive: si el conjunto abierto no tiene cambios, se pone el nuevo sin mover el encuadre. */
export async function synced() {
  await reload(); if (!doc || dirty()) return; const now = list.find(a => a.DocumentId === doc.DocumentId);
  if (!now && baseline) drop(); else if (now && JSON.stringify(now) !== JSON.stringify(doc)) { doc = structuredClone(now); baseline = structuredClone(now); selected = chain = null; mode = ''; past = []; calc(); render(); loadPhoto(); }
}

// ---- Foto ----
async function loadPhoto() {
  photo = null; const ref = doc?.Photo?.Path; if (!ref) { draw(); return; } const url = await store.photoUrl(ref).catch(() => ''); if (!url) { draw(); return; }
  const el = new Image(); el.src = url; try { await el.decode(); } catch { return; }
  if (doc?.Photo?.Path !== ref) return; photo = { el, w: el.naturalWidth, h: el.naturalHeight, aspect: el.naturalHeight / el.naturalWidth }; draw();
}
const aspect = () => photo?.aspect || .75, box = () => doc.Photo?.Visible ? S.photoBox(doc.Photo, aspect()) : null;
const scaled = (p, x, y, k) => { const w = clamp(p.Width * k, 5, 50000); k = w / p.Width; return { X: x + (p.X - x) * k, Y: y + (p.Y - y) * k, Width: w }; };
const onPlan = q => [doc.Photo.X + q[0] * doc.Photo.Width, doc.Photo.Y + q[1] * doc.Photo.Width], fraction = w => [(w[0] - doc.Photo.X) / doc.Photo.Width, (w[1] - doc.Photo.Y) / doc.Photo.Width];
const measured = () => points.length < 2 ? null : Math.hypot(points[1][0] - points[0][0], points[1][1] - points[0][1]) * doc.Photo.Width;
const corners = b => [[b.x, b.y], [b.x + b.w, b.y], [b.x, b.y + b.h], [b.x + b.w, b.y + b.h]];
async function addPhoto() {
  const f = await choose('image/*'); if (!f || !doc) return;
  try {
    const { ref, aspect } = await store.keepPhoto(f), c = center(), w = r2(clamp(area().w * .9 / view.z, 5, 50000)); selected = null; mode = 'photo'; points = [];
    edit(a => ({ ...a, Photo: { Path: ref, X: r2(c[0] - w / 2), Y: r2(c[1] - w * aspect / 2), Width: w, BaseWidth: w, Opacity: .5, Visible: true, CropX: 0, CropY: 0, CropW: 1, CropH: 1 } })); await loadPhoto(); render();
  } catch (e) { say('No se ha añadido la foto', e.message); }
}

// ---- Lienzo ----
const cv = $('#setcanvas'), area = () => ({ w: cv.clientWidth, h: cv.clientHeight }), center = () => [(area().w / 2 - view.x) / view.z, (area().h / 2 - view.y) / view.z], world = p => [(p[0] - view.x) / view.z, (p[1] - view.y) / view.z];
const screenOf = q => [q[0] * view.z + view.x, q[1] * view.z + view.y];
function encase(smooth = true) {
  const { w, h } = area(); if (w < 40 || h < 40) return; const to = S.fit(doc, resolve, box(), w, h, 26); cancelAnimationFrame(glide); if (!smooth || !view) { view = to; draw(); return; }
  const from = { ...view }, t0 = performance.now();
  const step = t => { const u = clamp((t - t0) / 340, 0, 1), k = 1 - (1 - u) ** 3; view = { z: from.z * (to.z / from.z) ** k, x: from.x + (to.x - from.x) * k, y: from.y + (to.y - from.y) * k }; draw(); if (u < 1) glide = requestAnimationFrame(step); };
  glide = requestAnimationFrame(step);
}
function draw() { cancelAnimationFrame(frameId); frameId = requestAnimationFrame(paint); }
function paint() {
  if (!doc || !shown()) return; const { w, h } = area(), d = devicePixelRatio || 1; if (w < 40 || h < 40) return; if (!view) { encase(false); return; }
  if (cv.width !== Math.round(w * d) || cv.height !== Math.round(h * d)) { cv.width = Math.round(w * d); cv.height = Math.round(h * d); }
  const c = cv.getContext('2d'); c.setTransform(d, 0, 0, d, 0, 0); c.globalAlpha = 1; c.fillStyle = '#f7fafc'; c.fillRect(0, 0, w, h);
  const pen = new S.CanvasPen(c), b = box(), p = doc.Photo, seen = !!(b && photo);
  if (seen) pen.group(() => pen.image({ el: photo.el, crop: [p.CropX * photo.w, p.CropY * photo.h, p.CropW * photo.w, p.CropH * photo.h] }, b.x * view.z + view.x, b.y * view.z + view.y, b.w * view.z, b.h * view.z), { alpha: p.Opacity });
  S.drawSet(pen, doc, resolve, view, { motion, selected, photo: seen, chains: lays, editing: chain && { ...chain, ink: S.color(doc.Chains.find(q => q.Id === chain.id)?.ColorIndex ?? doc.Chains.length) } });
  const dot = (q, r, full) => { c.beginPath(); c.arc(...screenOf(q), r, 0, 7); if (full) { c.fillStyle = full; c.fill(); } c.stroke(); }; c.strokeStyle = '#1783cd'; c.lineWidth = 2; c.setLineDash([]);
  if (mode === 'crop' && b) { c.strokeRect(...screenOf([b.x, b.y]), b.w * view.z, b.h * view.z); for (const q of corners(b)) dot(q, 10, '#fff'); }
  if (mode === 'scale') { const q = points.map(onPlan); if (q.length > 1) { c.beginPath(); c.moveTo(...screenOf(q[0])); c.lineTo(...screenOf(q[1])); c.stroke(); } for (const o of q) { dot(o, 11); dot(o, 1.5, '#1783cd'); } }
}

// ---- Dedos y ratón ----
const fingers = new Map(); let g = null;
const at = ev => { const r = cv.getBoundingClientRect(); return [ev.clientX - r.left, ev.clientY - r.top]; }, gap = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);
const under = p => { const w = world(p); return [...doc.Nodes].reverse().find(n => Math.hypot(n.X - w[0], n.Y - w[1]) <= Math.max(A.radius(n, resolve), 20 / view.z)); };
const marked = (p, n) => { const [dx, dy] = S.markAt(n, resolve, view.z, 17); return gap(screenOf([n.X + dx, n.Y + dy]), p) < 22; };
cv.addEventListener('pointerdown', ev => {
  if (!doc || !view || ev.button > 0) return; try { cv.setPointerCapture(ev.pointerId); } catch { /* ya no está */ }
  if (/INPUT|TEXTAREA/.test(document.activeElement?.tagName)) document.activeElement.blur();
  fingers.set(ev.pointerId, at(ev)); cancelAnimationFrame(glide); if (fingers.size > 1) { if (g) g.multi = true; return; }
  const p = at(ev), n = chain || mode ? null : node(), hit = under(p), spots = mode === 'crop' && box() ? corners(box()) : mode === 'scale' ? points.map(onPlan) : [];
  const near = spots.map((q, i) => [gap(screenOf(q), p), i]).filter(q => q[0] < 32).sort((a, b) => a[0] - b[0])[0];
  // Solo se arrastra lo que ya está seleccionado: así, al desplazar el plano no se mueve nada sin querer.
  const kind = near ? 'grip' : n && marked(p, n) ? 'mark' : n && hit?.Id === n.Id ? 'wheel' : mode === 'photo' ? 'photo' : 'pan';
  g = { p, w: world(p), kind, hit, grip: near?.[1], from: near ? spots[near[1]] : kind === 'wheel' ? [n.X, n.Y] : kind === 'mark' ? S.markAt(n, resolve, view.z, 17) : null, moved: false, multi: false };
});
cv.addEventListener('pointermove', ev => {
  if (!fingers.has(ev.pointerId) || !g || !doc) return; const old = [...fingers.values()], was = fingers.get(ev.pointerId), now = at(ev); fingers.set(ev.pointerId, now);
  if (old.length > 1) {
    const q = [...fingers.values()], mid = a => [(a[0][0] + a[1][0]) / 2, (a[0][1] + a[1][1]) / 2], c0 = mid(old), c1 = mid(q), k = gap(q[0], q[1]) / Math.max(1, gap(old[0], old[1]));
    if (mode === 'photo') { const w = world(c0); onPhoto(f => { const n = scaled(f, w[0], w[1], k); return { ...n, X: n.X + (c1[0] - c0[0]) / view.z, Y: n.Y + (c1[1] - c0[1]) / view.z }; }, 'foto'); } else zoom(c0, k, c1);
    return;
  }
  if (g.multi) return; if (!g.moved) { if (gap(now, g.p) < 8) return; g.moved = true; }
  const to = g.from && [g.from[0] + (now[0] - g.p[0]) / view.z, g.from[1] + (now[1] - g.p[1]) / view.z];
  if (g.kind === 'wheel') tweak(selected, (n, a) => { const [X, Y] = A.place(n, to[0], to[1], a, resolve); return { ...n, X, Y }; }, `mover ${selected}`);
  else if (g.kind === 'mark') tweak(selected, n => ({ ...n, MarkDx: r2(to[0]), MarkDy: r2(to[1]) }), `marca ${selected}`);
  else if (g.kind === 'photo') onPhoto(f => ({ X: f.X + (now[0] - was[0]) / view.z, Y: f.Y + (now[1] - was[1]) / view.z }), 'foto');
  else if (g.kind === 'grip' && mode === 'crop') cropTo(g.grip, to);
  else if (g.kind === 'grip') { points[g.grip] = fraction(to); draw(); }
  else { view = { ...view, x: view.x + now[0] - was[0], y: view.y + now[1] - was[1] }; draw(); }
});
const lift = ev => {
  if (!fingers.delete(ev.pointerId) || fingers.size || !g) return; const q = g; g = null; settleDown(); if (!doc) return;
  if (!q.moved && !q.multi && ev.type === 'pointerup') {
    if (chain) { if (q.hit) tapChain(q.hit); return; }
    if (mode === 'scale') { if (points.length < 2) points.push(fraction(q.w)); } else if (!mode) selected = (q.hit || [...doc.Nodes].reverse().find(n => marked(q.p, n)))?.Id || null; else return;
    render();
  } else if (q.kind !== 'pan') render();
};
cv.addEventListener('pointerup', lift); cv.addEventListener('pointercancel', lift);
const zoom = (c0, k, c1 = c0) => { const z = clamp(view.z * k, .02, 20); k = z / view.z; view = { z, x: c1[0] - (c0[0] - view.x) * k, y: c1[1] - (c0[1] - view.y) * k }; draw(); };
cv.addEventListener('wheel', ev => { ev.preventDefault(); if (doc && view) { cancelAnimationFrame(glide); zoom(at(ev), Math.exp(-clamp(ev.deltaY, -120, 120) * .0022)); } }, { passive: false });
/** Lleva una esquina del recorte (0 sup. izq., 1 sup. der., 2 inf. izq., 3 inf. der.) a un punto del plano. */
function cropTo(i, to) {
  onPhoto(q => {
    const fx = (to[0] - q.X) / q.Width, fy = (to[1] - q.Y) / (q.Width * aspect()), least = .05; let l = q.CropX, t = q.CropY, r = l + q.CropW, b = t + q.CropH;
    if (i % 2) r = clamp(fx, l + least, 1); else l = clamp(fx, 0, r - least); if (i < 2) t = clamp(fy, 0, b - least); else b = clamp(fy, t + least, 1); return { CropX: l, CropY: t, CropW: r - l, CropH: b - t };
  }, 'recorte');
}

// ---- Piñones, tensores y cadenas ----
/** A la derecha de lo que ya hay en ese punto, para no montarlo encima. */
function room(a, c, r) { let p = c; for (let i = 0; i < 40; i++) { const hit = a.Nodes.find(n => Math.hypot(n.X - p[0], n.Y - p[1]) < A.radius(n, resolve) + r + 20); if (!hit) break; p = [hit.X + A.radius(hit, resolve) + r + 60, p[1]]; } return p; }
function insert(n, r) {
  const [X, Y] = A.place(n, ...room(doc, center(), r), doc, resolve); selected = n.Id; mode = ''; edit(a => ({ ...a, Nodes: [...a.Nodes, { ...n, X, Y }] }));
  const { w, h } = area(), m = (r + 30) * view.z, s = screenOf([X, Y]); if (doc.Nodes.length === 1 || s[0] < m || s[1] < m || s[0] + m > w || s[1] + m > h) encase(); render(); // si queda fuera de la vista, se acerca hasta verlo
}
const blank = f => ({ Id: M.id(), Kind: 'part', PartId: '', PartCode: '', Label: '', Diameter: 60, Material: '', X: 0, Y: 0, MarkDx: -40, MarkDy: -40, Mark: doc.Nodes.length + 1, ...f });
async function addPart() {
  const all = H.docs().filter(d => !M.isShaft(d)), rows = all.map(d => `<button class="item" data-pick="${esc(d.DocumentId)}">${H.picture(d)}<span><b>${esc(d.Code)} · ${esc(d.Name || 'Sin nombre')}</b><small>${esc(A.describe(d))}</small></span></button>`).join('') || '<p class="wait">Todavía no hay piñones en el catálogo.</p>';
  const go = ask('Añadir piñón', '', [['Cerrar']], `<input type="search" id="pickfind" placeholder="Código, nombre o máquina" autocomplete="off" aria-label="Buscar"><div class="picks">${rows}</div>`);
  H.pictures($('.picks')); $('#pickfind').oninput = ev => { const ok = matcher(ev.target.value); document.querySelectorAll('.picks .item').forEach((b, i) => { const d = all[i]; b.hidden = !ok([d.Code, d.Name, d.Machine, d.Position]); }); };
  const key = await go, d = all.find(q => q.DocumentId === key); if (!d || !doc) return; const r = A.outer(d) / 2; insert(blank({ PartId: d.DocumentId, PartCode: d.Code, MarkDx: r2(-(r + 25)), MarkDy: r2(-(r + 15)) }), r);
}
/** Se tocan las ruedas en orden y se termina con el botón o tocando otra vez la primera. */
async function tapChain(n) {
  const on = chain.stops; if (on.length >= 2 && on[0].NodeId === n.Id) { finish(); return; } if (on.some(s => s.NodeId === n.Id)) { chain = { ...chain, stops: on.filter(s => s.NodeId !== n.Id) }; render(); return; }
  const stop = CrownId => { if (chain) { chain = { ...chain, stops: [...chain.stops, { NodeId: n.Id, CrownId, Side: '' }] }; render(); } }; if (!A.isPart(n)) { stop(''); return; }
  const p = resolve(n); if (!p) { say('Falta la pieza', `${n.PartCode} no está en el catálogo de este dispositivo.`); return; }
  const every = A.crowns(p), all = every.filter(e => e.Family === 'chain'); if (!all.length) { say('Sin corona de cadena', `${p.Code} no tiene ninguna corona de cadena.`); return; }
  const standard = on.map(s => { const o = A.node(doc, s.NodeId), q = o && A.isPart(o) && resolve(o); return q && A.crowns(q).find(e => e.Id === s.CrownId)?.ChainCode; }).find(Boolean), fit = standard ? all.filter(e => e.ChainCode === standard) : all;
  if (!fit.length) { say('Cadena distinta', `La cadena es ${standard} y ${p.Code} lleva ${all.map(e => e.ChainCode).join(', ')}.`); return; } if (fit.length === 1) { stop(fit[0].Id); return; }
  const key = await ask('¿Por qué corona pasa la cadena?', '', [['Cancelar']], fit.map(e => `<button class="btn" data-pick="${esc(e.Id)}">Z${e.Teeth} · ${esc(e.ChainCode)} · ${A.crownPlace(every.indexOf(e), every.length, n.Flipped)}</button>`).join('')); if (key) stop(key);
}
function finish() {
  if (chain.stops.length < 2) { say('Faltan ruedas', 'Una cadena necesita al menos dos paradas.'); return; }
  if (!A.layout({ Stops: chain.stops }, doc, resolve)) { say('Cadena imposible', 'Separa las ruedas y vuelve a intentarlo.'); return; }
  const c = chain; chain = null;
  edit(a => { if (c.id) return { ...a, Chains: a.Chains.map(q => q.Id === c.id ? { ...q, Stops: c.stops } : q) }; const k = Math.max(0, ...a.Chains.map(q => Number(q.Name.slice(1)) || 0)) + 1; return { ...a, Chains: [...a.Chains, { Id: M.id(), Name: `C${k}`, ColorIndex: k - 1, Stops: c.stops }] }; }); render();
}

// ---- PDF ----
async function cropped() { // solo la parte visible, en JPG y sin pasar de 2200 puntos
  const p = doc.Photo, sw = Math.max(1, p.CropW * photo.w), sh = Math.max(1, p.CropH * photo.h), k = Math.min(1, 2200 / Math.max(sw, sh)), c = document.createElement('canvas'), x = c.getContext('2d');
  c.width = Math.max(1, Math.round(sw * k)); c.height = Math.max(1, Math.round(sh * k)); x.fillStyle = '#fff'; x.fillRect(0, 0, c.width, c.height); x.drawImage(photo.el, p.CropX * photo.w, p.CropY * photo.h, sw, sh, 0, 0, c.width, c.height);
  const b = await new Promise(ok => c.toBlob(ok, 'image/jpeg', .88)); return { url: URL.createObjectURL(b), jpg: new Uint8Array(await b.arrayBuffer()), w: c.width, h: c.height, aspect: photo.aspect };
}
async function pdf() {
  const tick = (key, text) => `<label class="tick"><input type="checkbox" id="${key}" checked>${text}</label>`, has = !!(doc.Photo && photo);
  if ((has || motion) && await ask('PDF del conjunto', 'Una hoja A4 a escala con el croquis, las piezas y las cadenas.', [['Cancelar'], ['Generar', 'main']], (has ? tick('withphoto', 'Con la foto de la máquina') : '') + (motion ? tick('withmotion', 'Con el sentido de giro y las velocidades') : '')) !== 1) return;
  const a = structuredClone(doc), turning = !!motion && $('#withmotion').checked, pic = has && $('#withphoto').checked; open('setplan', `Plano ${a.Code}`, wait('Preparando el plano…'));
  try { const img = pic ? await cropped() : null; if (screen.name !== 'setplan') return; const b = sheet.pdf(a, resolve, img, turning); paper(sheet.preview(a, resolve, img, turning), new File([b], `${safe(a.Code + (a.Name ? ' ' + a.Name : ''))}.pdf`, { type: 'application/pdf' })); } catch (e) { broke(e); }
}

// ---- Barra y panel ----
function bar() {
  $('#setcode').textContent = doc.Code; $('#setname').textContent = doc.Name || (baseline ? 'Guardado en el catálogo' : 'Conjunto nuevo, sin guardar'); $('#setsave').disabled = !dirty();
  const html = chain ? button('Terminar cadena', 'done', 'check', 'main', chain.stops.length < 2) + button('Deshacer', 'undo', 'undo', '', !chain.stops.length) + button('Cancelar', 'nochain', 'close')
    : button('Piñón', 'part', 'plus') + button('Tensor', 'idler', 'idler') + button('Cadena', 'chain', 'chain', '', doc.Nodes.length < 2) + button('Deshacer', 'undo', 'undo', '', !past.length) + button('Foto', 'photo', 'photo', mode ? 'on' : '') + button('Encuadrar', 'fit', 'fit') + button('PDF', 'pdf', 'pdf', '', !doc.Nodes.length);
  const b = $('#settools'); if (b.dataset.html !== html) { b.dataset.html = html; b.innerHTML = html; }
}
const name = n => { if (!A.isPart(n)) return `${n.Label || 'Tensor'} Ø${M.fmt(n.Diameter)}`; const p = resolve(n); return p ? `${p.Code} · ${p.Name || A.describe(p)}` : `${n.PartCode} · no está en el catálogo`; };
const mark = n => `<b class="mark${n.Id === doc.Drive?.NodeId ? ' drive' : ''}">${n.Mark}</b>`, hint = s => `<p class="note">${s}</p>`, cap = (t, act = '') => `<div class="cap"><h3>${t}</h3>${act}</div>`, pill = (t, act, look = '', extra = '') => `<button class="pill ${look}" data-do="${act}" ${extra}>${t}</button>`;
const input = (k, label, value, more = '') => `<label>${label}<input data-f="${k}" autocomplete="off" enterkeyhint="done" value="${esc(value)}" ${more}></label>`, row = (...b) => `<div class="row">${b.join('')}</div>`;
function chainPanel() { return cap(chain.id ? 'Editar cadena' : 'Cadena nueva') + `<p class="route">${chain.stops.map(s => A.node(doc, s.NodeId)?.Mark).join(' → ') || 'Ninguna rueda todavía'}</p>` + hint('Toca las ruedas en el orden en que las recorre la cadena. Para cerrarla, toca otra vez la primera o pulsa «Terminar cadena». Si tocas otra que ya está, la quitas.'); }
function photoPanel(p) {
  if (mode === 'crop') return cap('Recortar la foto', pill('Listo', 'tophoto')) + hint('Arrastra las esquinas. La foto original no se toca: puedes volver a verla entera cuando quieras.') + row(button('Foto entera', 'uncrop', 'photo', '', p.CropW >= 1 && p.CropH >= 1));
  if (mode === 'scale') {
    const l = measured(); return cap('Escala con una medida', pill('Cancelar', 'tophoto')) + hint(['Toca en la foto el primer punto de algo que hayas medido. Con dos dedos acercas el plano para afinar.', 'Toca el segundo punto.', 'Escribe cuánto hay de verdad entre los dos puntos. Puedes arrastrarlos para afinar.'][points.length])
      + (l ? `<label>Medida real (mm) · ahora mide ${M.fmt(Math.round(l * 10) / 10)}<input id="realsize" inputmode="decimal" autocomplete="off" enterkeyhint="done"></label>${row(button('Aplicar escala', 'scaled', 'check', 'main'))}` : '');
  }
  const o = Math.round(p.Opacity * 100); return cap('Foto de fondo', pill('Listo', 'nophoto')) + hint('Con un dedo mueves la foto; con dos, la agrandas o la encoges.') + row(button('Escala', 'scale', 'ruler', '', !p.Visible), button('Recortar', 'crop', 'crop', '', !p.Visible))
    + `<label class="slide">Opacidad <output>${o} %</output><input type="range" data-f="Opacity" min="5" max="100" value="${o}"></label>` + row(button(p.Visible ? 'Ocultar' : 'Mostrar', 'seephoto', 'eye'), button('Cambiar', 'newphoto', 'photo'), button('Quitar', 'delphoto', 'trash', 'danger'));
}
function nodePanel(n) {
  const d = A.isPart(n) ? resolve(n) : null, m = motion?.nodes.get(n.Id), drive = doc.Drive?.NodeId === n.Id, way = m?.clockwise ? 'a derechas' : 'a izquierdas'; let html = `<div class="cap">${mark(n)}<h3>${esc(name(n))}</h3>${pill('Listo', 'unselect')}</div>`;
  if (m) html += `<p class="turn">${turnIcon(m.clockwise)}${motion.broken.has(n.Id) ? 'No cuadra: se bloquearía' : drive ? `Tracción · gira ${way}` : `${m.full} de la tracción${m.exact ? '' : ' (aproximada)'} · ${way}`}</p>`;
  if (d) html += (d.Name || A.crowns(d).length > 1 || n.Flipped ? `<p>${esc(A.describe(d, !!n.Flipped))}</p>` : '') + row(button(n.Flipped ? 'Volver a su cara' : 'Dar la vuelta', 'flip', 'flip'), button('Abrir ficha', 'open', 'edit')) + (drive ? row(button('Invertir giro', 'turn', 'turn', 'motor'), button('Quitar tracción', 'drive', 'close')) : row(button('Marcar como tracción (motor)', 'drive', 'power')));
  if (!A.isPart(n)) html += `<div class="grid">${input('Diameter', 'Diámetro (mm)', M.fmt(n.Diameter), 'inputmode="decimal"')}${input('Material', 'Material · opcional', n.Material, 'maxlength="60"')}</div>`;
  for (const c of doc.Chains) { const s = c.Stops.find(q => q.NodeId === n.Id); if (s) html += `<label>Lado de la cadena ${esc(c.Name)}<select data-side="${esc(c.Id)}">${[['', 'Automático'], ['out', 'Por fuera'], ['in', 'Por dentro']].map(([v, t]) => `<option value="${v}" ${v === s.Side ? 'selected' : ''}>${t}</option>`).join('')}</select></label>`; }
  return html + hint('Arrastra la rueda o su marca numerada para moverlas.') + row(button('Quitar del conjunto', 'remove', 'trash', 'danger'));
}
function homePanel() {
  const nodes = [...doc.Nodes].sort((a, b) => a.Mark - b.Mark).map(q => { const m = motion?.nodes.get(q.Id); return `<button class="line" data-node="${esc(q.Id)}">${mark(q)}<span>${esc(name(q))}</span>${motion ? `<em>${m ? turnIcon(m.clockwise) + (q.Id === motion.driveId ? 'tracción' : m.full) : 'sin conectar'}</em>` : ''}</button>`; }).join('');
  const chains = doc.Chains.map(c => { const l = lays.find(q => q.c.Id === c.Id)?.l; return `<div class="line"><i class="ink" style="background:${S.color(c.ColorIndex)}"></i><span><b>${esc(c.Name)}${l?.standard ? ' · ' + esc(l.standard) : ''} · ${c.Stops.map(s => A.node(doc, s.NodeId)?.Mark).join('–')}</b><small>${l ? `${Math.round(l.length)} mm${l.links ? ` · ${l.links} eslabones` : ''}` : 'No se puede trazar así'}</small></span>${pill('Editar', 'editchain', '', `data-c="${esc(c.Id)}"`)}${pill('Quitar', 'delchain', 'danger', `data-c="${esc(c.Id)}"`)}</div>`; }).join('');
  return (nodes ? cap(motion ? 'Giro y velocidades' : 'Piezas') + (motion ? '' : hint('Toca un piñón y márcalo como tracción para ver hacia dónde gira cada uno y a qué velocidad.')) + nodes : hint('Añade piñones del catálogo y colócalos. Después, toca uno para ver sus opciones.')) + (chains && cap('Cadenas') + chains)
    + cap('Ficha') + `<div class="grid"><div class="wide">${input('Name', 'Nombre', doc.Name, 'maxlength="120"')}</div><div class="wide">${input('Machine', 'Máquina', doc.Machine, 'maxlength="120"')}</div><label class="wide">Observaciones<textarea data-f="Notes" rows="3" maxlength="1000">${esc(doc.Notes)}</textarea></label></div>`;
}
let panelKey = '';
function render() {
  if (!doc) return; bar(); const b = $('#setpanel'), n = node(), key = [selected, mode, !!chain, doc.DocumentId].join(), top = b.scrollTop;
  b.innerHTML = (motion?.problem ? `<p class="warn">${esc(motion.problem)}</p>` : '') + (chain ? chainPanel() : mode && doc.Photo ? photoPanel(doc.Photo) : n ? nodePanel(n) : homePanel()); b.scrollTop = key === panelKey ? top : 0; panelKey = key; draw();
}
const also = f => () => { f(); render(); };
const ACTS = {
  part: addPart, idler: () => insert(blank({ Kind: 'idler', Label: 'Tensor', MarkDx: -55, MarkDy: -45 }), 30), chain: also(() => { selected = null; mode = ''; chain = { id: null, stops: [] }; }), nochain: also(() => { chain = null; }), done: finish, undo, fit: () => encase(), pdf,
  photo: () => { if (!doc.Photo) return addPhoto(); selected = null; setMode(mode ? '' : 'photo'); }, newphoto: addPhoto, nophoto: () => setMode(''), tophoto: () => setMode('photo'), scale: () => setMode('scale'), crop: () => setMode('crop'),
  seephoto: also(() => onPhoto(p => ({ Visible: !p.Visible }))), uncrop: also(() => onPhoto(() => ({ CropX: 0, CropY: 0, CropW: 1, CropH: 1 }))), delphoto: () => { edit(a => ({ ...a, Photo: null })); photo = null; setMode(''); },
  scaled: () => { const mm = number($('#realsize').value), l = measured(), q = onPlan(points[0]); if (!(mm >= 1 && mm <= 20000)) { $('#realsize').classList.add('bad'); return; } onPhoto(p => scaled(p, q[0], q[1], mm / l)); setMode('photo'); },
  unselect: also(() => { selected = null; }), flip: also(() => tweak(selected, ({ Flipped, ...n }) => Flipped ? n : { ...n, Flipped: true })), drive: also(() => edit(a => ({ ...a, Drive: a.Drive?.NodeId === selected ? null : { NodeId: selected, Clockwise: a.Drive?.Clockwise ?? true } }))), turn: also(() => edit(a => ({ ...a, Drive: { ...a.Drive, Clockwise: !a.Drive.Clockwise } }))),
  remove: also(() => { const key = selected; selected = null; edit(a => A.without(a, key)); }), open: () => { const d = resolve(node()); if (d) H.openPart(d); }, editchain: b => { const c = doc.Chains.find(q => q.Id === b.dataset.c); selected = null; mode = ''; chain = { id: c.Id, stops: c.Stops }; render(); }, delchain: b => { edit(a => ({ ...a, Chains: a.Chains.filter(q => q.Id !== b.dataset.c) })); render(); },
};
export async function duplicate() {
  if (dirty() && !await keep()) return;
  try { const c = await store.saveSet({ ...doc, DocumentId: M.id(), Code: await store.reserveSet(), Name: doc.Name && `${doc.Name} (copia)`, UpdatedUtc: '0001-01-01T00:00:00' }); await reload(); H.changed(); await openSet(c); say('Conjunto duplicado', `Nuevo código ${c.Code}.`); } catch (e) { say('No se ha duplicado', e.message); }
}
export async function erase() {
  if (await ask(`Eliminar ${doc.Code}`, `Se quitará el conjunto${H.linked() ? ', también de Google Drive y de tus otros dispositivos' : ''}. Sus piñones siguen en el catálogo.`, [['Cancelar'], ['Eliminar', 'danger']]) !== 1) return;
  try { await store.removeSet(doc.DocumentId); await reload(); H.changed(); drop(); } catch (e) { say('No se ha eliminado', e.message); }
}
export function setup(host) {
  H = host; $('#settools').onclick = ev => { const b = ev.target.closest('[data-do]'); if (b && doc) ACTS[b.dataset.do](b); }; $('#setsave').onclick = keep;
  const box = $('#setpanel'); box.onclick = ev => { const b = ev.target.closest('button'); if (!b || !doc) return; if (b.dataset.node) { selected = b.dataset.node; render(); } else if (b.dataset.do) ACTS[b.dataset.do](b); };
  box.oninput = ev => {
    const t = ev.target, k = t.dataset.f; if (!k) return;
    if (k === 'Opacity') { onPhoto(() => ({ Opacity: Number(t.value) / 100 }), 'opacidad'); t.parentElement.querySelector('output').textContent = `${t.value} %`; }
    else if (k === 'Diameter') { const v = number(t.value), ok = v >= 5 && v <= 2000; t.classList.toggle('bad', !ok); if (ok) tweak(selected, n => ({ ...n, Diameter: v }), `diámetro ${selected}`); }
    else if (k === 'Material') tweak(selected, n => ({ ...n, Material: t.value }), `material ${selected}`); else edit(a => ({ ...a, [k]: t.value }), k);
  };
  box.onchange = ev => { settleDown(); const c = ev.target.dataset.side; if (c) { edit(a => ({ ...a, Chains: a.Chains.map(q => q.Id === c ? { ...q, Stops: q.Stops.map(s => s.NodeId === selected ? { ...s, Side: ev.target.value } : s) } : q) })); render(); } };
  box.onkeydown = ev => { if (ev.key === 'Enter' && ev.target.tagName === 'INPUT') ev.target.blur(); };
  new ResizeObserver(() => { if (doc && view) draw(); else if (doc) paint(); }).observe(cv);
}

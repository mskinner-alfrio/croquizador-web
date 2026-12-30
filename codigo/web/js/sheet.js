// Ficha de medidas: las seis pestañas de Android (PropertySheet.kt y AdvancedEditor.kt) para piñones y ejes.
import * as M from './model.js';
import * as X from './machining.js';
import { $, esc, number, ask, say } from './ui.js';

let H = null, tab = 0; // H: { part, selected, pick(id), valid(), refresh(), revert() }
const TABS = [['Elemento', '<ellipse cx="6" cy="12" rx="2.7" ry="6.6"/><ellipse cx="18" cy="12" rx="2.7" ry="6.6"/><path d="M6 5.4H18M6 18.6H18"/>'], ['Agujero', '<circle cx="12" cy="12" r="9"/><circle cx="12" cy="12" r="4"/>'], ['Chavetas', '<circle cx="12" cy="12" r="9"/><path d="M9.6 3.4V8H14.4V3.4Z" fill="currentColor"/>'],
  ['Prision.', '<circle cx="12" cy="12" r="9"/><path d="M12 3V9.6M9.4 3H14.6" stroke-width="2.8"/>'], ['Taladros', '<circle cx="12" cy="12" r="9"/><circle cx="12" cy="7.2" r="1.5" fill="currentColor"/><circle cx="16.2" cy="14.4" r="1.5" fill="currentColor"/><circle cx="7.8" cy="14.4" r="1.5" fill="currentColor"/>'], ['Acabados', '<path d="M3.5 20V10L10 4H20.5"/><path d="M3.5 4 20.5 20" opacity=".4"/>']];
const SIGNED = new Set(['Angle', 'FlatAngle']), part = () => H.part(), current = () => part().Elements.find(e => e.Id === H.selected()) || part().Elements[0];
const target = (at, p = part()) => at === 'part' ? p : at === 'el' ? current() : p[at.split(':')[1]][Number(at.split(':')[2])];

const field = (at, key, label, o, whole) => `<label>${label}<input data-at="${at}" data-k="${key}" inputmode="${whole ? 'numeric' : 'decimal'}" autocomplete="off" enterkeyhint="done" value="${Number.isFinite(o[key]) ? M.fmt(o[key]) : ''}"></label>`;
const pick = (at, key, label, now, rows) => `<label>${label}<select data-at="${at}" data-k="${key}">${(rows.some(([v]) => String(v) === String(now)) ? rows : [[now ?? '', now || 'Elige…'], ...rows]).map(([v, t]) => `<option value="${esc(v)}" ${String(v) === String(now) ? 'selected' : ''}>${esc(t)}</option>`).join('')}</select></label>`;
const words = (at, key, label, o, list) => pick(at, key, label, o[key], list.map(v => [v, v]));
const tick = (at, key, label, on) => `<label class="tick wide"><input type="checkbox" data-at="${at}" data-k="${key}" ${on ? 'checked' : ''}>${label}</label>`;
const wide = s => `<div class="wide">${s}</div>`, note = s => `<p class="note wide">${s}</p>`, grid = (...s) => `<div class="grid">${s.join('')}</div>`;
const panel = (title, body, action = '') => `<section class="box"><div class="cap"><h3>${title}</h3>${action}</div>${body}</section>`;

function thread(at, o, d, internal) {
  const fine = X.fine(d); return words(at, 'ThreadKind', 'Tipo de paso', { ThreadKind: o.ThreadKind || 'Paso normal' }, ['Paso normal', 'Paso fino', 'Paso especial']) + field(at, 'ThreadPitch', 'Paso (mm)', o)
    + (o.ThreadKind === 'Paso fino' && fine.length > 1 ? wide(pick(at, 'FinePitch', 'Pasos finos disponibles', M.fmt(o.ThreadPitch), fine.map(v => [M.fmt(v), M.fmt(v)]))) : '') + tick(at, 'ThreadLeftHand', 'Rosca a izquierdas (LH)', o.ThreadLeftHand)
    + (internal ? wide(field(at, 'ThreadLength', 'Longitud roscada (mm) · 0 = todo el taladro', o)) : '') + note('Tabla ISO 262 / DIN 13. Si escribes otro paso, queda como especial.');
}
const TITLES = { ShaftKeyways: ['Chaveteros exteriores', 'Chavetero'], SetScrews: ['Prisioneros', 'Prisionero'], ExtraHoles: ['Taladros y roscas', 'Taladro'], Edges: ['Chaflanes y radios', 'Acabado'], Grooves: ['Ranuras para circlip', 'Ranura'], Recesses: ['Cajeados interiores', 'Cajeado'] };
const CARDS = {
  Recesses: (a, o) => wide(words(a, 'Side', 'Cara', o, ['Izquierda', 'Derecha'])) + field(a, 'EntranceDiameter', 'Ø entrada (mm)', o) + field(a, 'BottomDiameter', 'Ø fondo (mm)', o) + wide(field(a, 'Depth', 'Profundidad desde la cara (mm)', o)) + note('Entrada igual a fondo: recto. Distintos: cónico.'),
  SetScrews: (a, o) => wide(words(a, 'Thread', 'Rosca', o, ['M4', 'M5', 'M6', 'M8', 'M10', 'M12', 'M16'])) + field(a, 'Angle', 'Ángulo (°)', o) + field(a, 'LocalAxial', 'Centro desde inicio (mm)', o),
  ExtraHoles: (a, o) => { const radial = o.Direction === X.RADIAL; return wide(words(a, 'Direction', 'Entrada', o, ['Cara izquierda', 'Cara derecha', X.RADIAL])) + words(a, 'Kind', 'Tipo', o, ['Pasante', 'Ciego', 'Rosca', 'Avellanado'])
    + `<label>${o.Kind === 'Rosca' ? 'Métrica (M8, M10…)' : 'Diámetro (mm)'}<input data-at="${a}" data-k="Size" autocomplete="off" enterkeyhint="done" value="${esc(o.Size)}"></label>` + field(a, 'Angle', 'Ángulo (°)', o) + (radial ? field(a, 'LocalAxial', 'Centro desde inicio (mm)', o) : field(a, 'Radius', 'Radio al eje (mm)', o))
    + (o.Kind !== 'Pasante' ? wide(field(a, 'Depth', 'Profundidad del taladro (mm)', o)) : radial ? '' : tick(a, 'ThroughWholePart', 'Pasante por toda la pieza', o.ThroughWholePart)) + (o.Kind === 'Rosca' ? thread(a, o, X.nominal(o.Size), true) : ''); },
  ShaftKeyways: (a, o) => field(a, 'Width', 'Ancho (mm)', o) + field(a, 'Depth', 'Profundidad (mm)', o) + field(a, 'Length', 'Longitud total (mm)', o) + field(a, 'LocalAxial', 'Inicio en el tramo (mm)', o) + wide(field(a, 'Angle', 'Ángulo (°)', o)) + note('Extremos redondeados; si llega a la cara del tramo, ese lado queda abierto.'),
  Edges: (a, o) => words(a, 'Side', 'Cara', o, ['Izquierda', 'Derecha']) + words(a, 'Target', 'Borde', o, ['Exterior', 'Interior']) + words(a, 'Kind', 'Acabado', o, ['Chaflán', 'Radio']) + field(a, 'Size', 'Tamaño (mm)', o),
  Grooves: (a, o) => wide(words(a, 'Target', 'Alojamiento', o, ['Exterior', 'Interior'])) + wide(field(a, 'LocalAxial', 'Inicio dentro del tramo (mm)', o)) + field(a, 'Width', 'Ancho (mm)', o) + field(a, 'Depth', 'Profundidad (mm)', o),
};
function machining(list) {
  const p = part(), rows = p[list] || [], [title, one] = TITLES[list], angled = ['SetScrews', 'ExtraHoles', 'ShaftKeyways'].includes(list);
  return panel(title, note(rows.length ? angled ? '0° arriba · 90° derecha · 180° abajo · 270° izquierda. Por la cara derecha se ve al revés.' : 'Las posiciones se miden dentro del elemento elegido.' : 'Ninguno todavía.'), `<button class="pill" data-add="${list}">＋ Añadir</button>`)
    + rows.map((o, i) => { const at = `mach:${list}:${i}`; return panel(`${one} ${i + 1}`, grid(list === 'Recesses' ? '' : wide(pick(at, 'ElementId', 'En', o.ElementId, X.eligible(p, list).map(e => [e.Id, `${p.Elements.indexOf(e) + 1} · ${M.title(e)}`]))), CARDS[list](at, o)) + `<p class="fit" data-fit="${list}:${i}"></p>`, `<button class="pill danger" data-drop="${list}:${i}">Quitar</button>`); }).join('');
}
function key() {
  const p = part(), k = M.isShaft(p) ? 'ShaftInternalKeyway' : 'Keyway'; return panel('Chavetero interior del agujero', grid(tick('part', k, 'Con chavetero interior', p[k]), p[k] ? field('part', 'KeyWidth', 'Ancho (mm)', p) + field('part', 'KeyDepth', 'Profundidad (mm)', p) : ''));
}
function element(e, p) {
  if (M.isCrown(e)) return grid(wide(pick('el', 'Family', 'Familia', e.Family, [['chain', 'Cadena'], ['gear', 'Engranaje por módulo'], ['mesh', 'Banda metálica']])),
    e.Family === 'chain' ? wide(pick('el', 'ChainCode', 'Cadena', e.ChainCode, M.chains.map(c => [c.code, c.code]))) : e.Family === 'gear' ? wide(field('el', 'Module', 'Módulo', e)) : wide(pick('el', 'MeshIndex', 'Banda normalizada', e.MeshIndex ?? '', M.meshes.map((m, i) => [i, m.title]))),
    field('el', 'Teeth', 'Dientes · 6 a 120', e, true), field('el', 'Width', 'Ancho de la corona (mm)', e), e.Family === 'mesh' ? '' : wide(field('el', 'OuterDiameter', 'Ø exterior medido (mm) · 0 = calculado', e))) + '<p class="note" id="calc"></p>';
  const round = e.Section !== 'square'; let html = grid(wide(pick('el', 'Section', 'Sección', e.Section || 'round', [['round', 'Circular'], ['square', 'Cuadrada']])), field('el', 'Diameter', round ? 'Diámetro (mm)' : 'Lado (mm)', e), field('el', 'Length', 'Longitud (mm)', e));
  if (M.isShaft(p) && round) html += panel('Planificado / media luna', grid(tick('el', 'FlatEnabled', 'Planificado en todo el tramo', e.FlatEnabled), e.FlatEnabled ? field('el', 'FlatRemaining', 'Medida que queda (mm)', e) + field('el', 'FlatAngle', 'Orientación (°)', e) : ''))
    + panel('Rosca exterior', grid(tick('el', 'ExternalThread', 'Rosca en todo el tramo', e.ExternalThread), e.ExternalThread ? thread('el', e, e.Diameter, false) : ''));
  return html;
}
const label = e => M.title(e).replace(/NaN|null/g, '—');
export function render() {
  const p = part(), e = current(), i = p.Elements.indexOf(e), last = i === p.Elements.length - 1, off = v => v ? 'disabled' : '', box = $('#sheet'), scroll = $('#sheetbody')?.scrollTop || 0, shaft = M.isShaft(p), kind = `${box.dataset.tab}`;
  const body = tab === 0 ? element(e, p) : tab === 1 ? panel('Agujero', grid(shaft ? tick('part', 'ShaftSingleBore', 'El mismo agujero en todo el eje', p.ShaftSingleBore !== false) : '', wide(shaft && p.ShaftSingleBore === false ? field('el', 'AxialBoreDiameter', 'Ø de este tramo (mm) · 0 = macizo', e) : field('part', 'Bore', 'Ø del agujero (mm) · 0 = macizo', p)))) + key() + machining('Recesses')
    : tab === 2 ? (shaft ? machining('ShaftKeyways') : key()) : tab === 3 ? machining('SetScrews') : tab === 4 ? machining('ExtraHoles') : machining('Edges') + machining('Grooves');
  box.innerHTML = `<div class="who2"><button class="disc" data-go="-1" aria-label="Elemento anterior" ${off(!i)}>‹</button><div><h2></h2><p>${M.isCrown(e) ? 'Corona' : shaft ? 'Tramo' : 'Cuerpo'} · elemento ${i + 1} de ${p.Elements.length}</p></div><button class="disc" data-go="1" aria-label="Elemento siguiente" ${off(last)}>›</button></div>
    <div class="tabs" role="tablist">${TABS.map(([t, g], n) => `<button role="tab" aria-selected="${n === tab}" data-tab="${n}" class="${n === tab ? 'on' : ''}"><svg viewBox="0 0 24 24">${g}</svg>${t}</button>`).join('')}</div>
    <div id="sheetbody">${body}</div><p class="note err" id="sheeterr" role="alert"></p><div class="row">${tab ? '' : `<button class="btn" data-move="-1" ${off(!i)}>‹ Mover</button><button class="btn" data-move="1" ${off(last)}>Mover ›</button><button class="btn danger" data-del ${off(p.Elements.length < 2)}>Quitar</button>`}<button class="btn main" data-close>Listo</button></div>`;
  if (kind === `${tab}`) $('#sheetbody').scrollTop = scroll; box.dataset.tab = tab; hint();
}
/** Lo que cambia mientras se escribe, sin tocar los campos. */
function hint() {
  const p = part(), e = current(), c = $('#calc'), out = M.outer(e); $('#sheet .who2 h2').textContent = label(e); if (c) c.textContent = `Ø exterior ${Number.isFinite(out) ? M.fmt(out) : '—'} mm. ${M.oldWidth(e)}`;
  for (const f of document.querySelectorAll('#sheet [data-fit]')) { const [list, i] = f.dataset.fit.split(':'), bad = X.itemError(p, list, Number(i)); f.textContent = bad || 'Cabe en la pieza'; f.classList.toggle('no', !!bad); }
  $('#sheeterr').textContent = H.error() || '';
}
export const show = () => { render(); $('#sheet').inert = false; document.body.classList.add('sheet'); };
export const reset = () => { tab = 0; };
export async function close() {
  if (!document.body.classList.contains('sheet')) return true; const bad = H.error();
  if (bad) { if (await ask('Revisa las medidas', `${bad}\n\nSi lo dejas ahora, la pieza vuelve a como estaba la última vez que era correcta.`, [['Seguir editando', 'main'], ['Volver atrás', 'danger']]) === 0) return false; H.revert(); }
  document.activeElement?.blur(); document.body.classList.remove('sheet'); $('#sheet').inert = true; return true;
}
/** Un campo sin número que ya no está a la vista no puede bloquear la pieza: recupera su último valor bueno. */
function tidy() {
  const p = part(), good = H.valid(); let any = false;
  const heal = (o, old, at) => { for (const k of Object.keys(o)) if (Number.isNaN(o[k]) && !document.querySelector(`#sheet [data-at="${at}"][data-k="${k}"]`)) { o[k] = Number.isFinite(old?.[k]) ? old[k] : 0; any = true; } };
  heal(p, good, 'part'); for (const e of p.Elements) heal(e, good.Elements.find(q => q.Id === e.Id), e === current() ? 'el' : '-'); for (const l of X.LISTS) (p[l] || []).forEach((o, i) => heal(o, good[l]?.[i], `mach:${l}:${i}`)); return any;
}
const settle = () => { render(); if (tidy()) { H.refresh(); render(); } };
const change = f => { if (f() === false) { render(); return; } H.refresh(); settle(); };
const repitch = (o, d) => { if (o.ThreadKind === 'Paso especial') return; const v = X.pitch(d, o.ThreadKind || 'Paso normal'); if (v !== null) o.ThreadPitch = v; else o.ThreadKind = 'Paso especial'; };

function set(at, k, v) {
  const p = part(), o = target(at);
  if (at === 'el') {
    if (k === 'ChainCode') return M.applyChain(o, M.chains.find(c => c.code === v)); if (k === 'MeshIndex') return M.applyMesh(o, Number(v));
    if (k === 'Family') { o.Family = v; o.OuterDiameter = 0; if (v === 'mesh') M.applyMesh(o, 13); else { if (!Number.isInteger(o.Teeth)) o.Teeth = 20; if (v === 'chain') M.applyChain(o, M.chains.find(c => c.code === o.ChainCode) || M.chains[6]); else o.Module ||= 2; } return; }
    if (k === 'Section' && v === 'square' && (o.FlatEnabled || o.ExternalThread || (p.ShaftKeyways || []).some(q => q.ElementId === o.Id))) { say('Quita antes los mecanizados', 'Quita el planificado, la rosca exterior o el chavetero de este tramo antes de hacerlo cuadrado.'); return false; }
    if (k === 'FlatEnabled') { if (v && !(o.FlatRemaining > o.Diameter / 2 && o.FlatRemaining < o.Diameter)) o.FlatRemaining = Math.round(o.Diameter * 800) / 1000; o.FlatAngle ??= 0; }
    if (k === 'ExternalThread' && v && !(o.ThreadPitch > 0 && o.ThreadKind)) { const d = X.pitch(o.Diameter, 'Paso normal'); o.ThreadPitch = d ?? 1; o.ThreadKind = d === null ? 'Paso especial' : 'Paso normal'; }
  }
  if (k === 'FinePitch') { o.ThreadPitch = Number(v); o.ThreadKind = 'Paso fino'; return; }
  const size = at === 'el' ? o.Diameter : X.nominal(o.Size); if (k === 'ThreadKind' && v !== 'Paso especial') { const d = X.pitch(size, v); if (d === null) { say('Paso no disponible', 'Esa métrica no tiene ese paso en la tabla. Elige otro o «Paso especial».'); return false; } o.ThreadPitch = d; }
  o[k] = v;
  if (at.startsWith('mach:ExtraHoles') && (k === 'Kind' || k === 'Direction')) { if (o.Kind !== 'Pasante' || o.Direction === X.RADIAL) o.ThroughWholePart = false; if (k === 'Kind' && v === 'Rosca') { o.ThreadKind = 'Paso normal'; repitch(o, size); if (o.ThreadKind === 'Paso especial') o.ThreadPitch = o.ThreadPitch > 0 ? o.ThreadPitch : 1; o.ThreadLength = 0; } }
}

export function setup(host) {
  H = host; const box = $('#sheet');
  box.addEventListener('input', ev => {
    const t = ev.target, { at, k } = t.dataset; if (!k || t.type === 'checkbox' || t.tagName === 'SELECT') return; const o = target(at);
    if (k === 'Size') { o.Size = t.value.trim(); t.classList.toggle('bad', !X.nominal(o.Size)); if (o.Kind === 'Rosca' && X.nominal(o.Size)) repitch(o, X.nominal(o.Size)); }
    else { const v = number(t.value, SIGNED.has(k)); t.classList.toggle('bad', Number.isNaN(v)); o[k] = v; if (k === 'ThreadPitch') o.ThreadKind = 'Paso especial'; if (at === 'el' && k === 'Diameter' && o.ExternalThread) repitch(o, v); }
    for (const [key, v] of [['ThreadKind', o.ThreadKind], ['ThreadPitch', M.fmt(Number(o.ThreadPitch) || 0)]]) { const q = box.querySelector(`[data-at="${at}"][data-k="${key}"]`); if (q && q !== t) q.value = v; }
    H.refresh(); hint();
  });
  box.addEventListener('change', ev => { const t = ev.target, { at, k } = t.dataset; if (k && (t.type === 'checkbox' || t.tagName === 'SELECT')) change(() => set(at, k, t.type === 'checkbox' ? t.checked : t.value)); });
  box.addEventListener('keydown', ev => { if (ev.key === 'Enter' && ev.target.tagName === 'INPUT') ev.target.blur(); });
  box.addEventListener('focusin', ev => { if (ev.target.tagName === 'INPUT') setTimeout(() => ev.target.scrollIntoView({ block: 'nearest', behavior: 'smooth' }), 250); });
  box.addEventListener('click', ev => {
    const b = ev.target.closest('button'); if (!b) return; const d = b.dataset, p = part(), e = current(), i = p.Elements.indexOf(e);
    if ('close' in d) close(); else if (d.tab) { tab = Number(d.tab); settle(); $('#sheetbody').scrollTop = 0; } else if (d.go) { H.pick(p.Elements[i + Number(d.go)].Id); settle(); }
    else if (d.move) change(() => { p.Elements.splice(i, 1); p.Elements.splice(i + Number(d.move), 0, e); });
    else if ('del' in d) change(() => { p.Elements.splice(i, 1); for (const k of X.LISTS) if (k !== 'Recesses') p[k] = (p[k] || []).filter(o => o.ElementId !== e.Id); H.pick(p.Elements[Math.max(0, i - 1)].Id); });
    else if (d.add) { const o = X.fresh(p, d.add, e.Id); if (!o) { say('No hay dónde ponerlo', d.add === 'ShaftKeyways' ? 'Hace falta un tramo circular.' : 'Hace falta un cuerpo o tramo.'); return; } change(() => { (p[d.add] ||= []).push(o); }); $('#sheetbody').lastElementChild.scrollIntoView({ behavior: 'smooth', block: 'nearest' }); }
    else if (d.drop) { const [k, n] = d.drop.split(':'); change(() => { p[k].splice(Number(n), 1); }); }
  });
  $('#shade').onclick = close;
}

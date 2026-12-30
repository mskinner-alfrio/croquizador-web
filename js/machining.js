// Mecanizados: las mismas reglas que Windows y Android (Machining.kt y MetricThreads.kt). Milímetros y grados; 0° arriba.
// El motor exacto comprueba después el sólido por su cuenta.
import { isCrown, length, total, outer, root, bore, fmt, starts, keyOut } from './model.js';

export const RADIAL = 'Lateral (radial)', LISTS = ['SetScrews', 'ExtraHoles', 'Recesses', 'ShaftKeyways', 'Edges', 'Grooves'];
const rad = a => a * Math.PI / 180, turn = (a, b) => Math.abs(a - b - 360 * Math.round((a - b) / 360));
// ISO 262 / DIN 13: paso normal y pasos finos.
export const threads = { 1.2: [.25], 1.4: [.3], 1.6: [.35], 1.8: [.35], 2: [.4], 2.5: [.45, .35], 3: [.5, .35], 3.5: [.6, .35], 4: [.7, .5, .35], 5: [.8, .5], 6: [1, .75, .5], 7: [1, .75, .5], 8: [1.25, 1, .75, .5], 10: [1.5, 1.25, 1, .75, .5],
  12: [1.75, 1.25, 1.5, 1, .75, .5], 14: [2, 1.5, 1.25, 1, .75, .5], 16: [2, 1.5, 1.25, 1, .75, .5], 18: [2.5, 1.5, 2, 1.25, 1, .75, .5], 20: [2.5, 1.5, 2, 1.25, 1, .75, .5], 22: [2.5, 1.5, 2, 1.25, 1, .75, .5], 24: [3, 2, 1.5, 1.25, 1, .75, .5],
  25: [null, 1.5, 1], 27: [3, 2, 1.5, 1], 30: [3.5, 2, 3, 2.5, 1.5, 1], 33: [3.5, 2, 3, 1.5], 35: [null, 2, 1.5, 1], 36: [4, 3, 2, 1.5, 1], 39: [4, 3, 2, 1.5], 40: [null, 3, 2, 1.5, 1], 42: [4.5], 45: [4.5], 48: [5] };
export const nominal = s => { const n = Number(String(s ?? '').trim().replace(/^[MmØø]+/, '').replace(',', '.')); return Number.isFinite(n) && String(s ?? '').trim() ? n : 0; };
export const fine = d => (threads[d] || []).slice(1);
export const pitch = (d, kind) => (kind === 'Paso fino' ? fine(d)[0] : threads[d]?.[0]) ?? null;
const near = (a, b) => Math.abs(a - b) < 1e-8;
export const validThread = (d, p, kind) => p > 0 && p < d / 2 && (kind === 'Paso especial' || kind === 'Paso normal' && threads[d]?.[0] != null && near(threads[d][0], p) || kind === 'Paso fino' && fine(d).some(v => near(v, p)));

const at = (p, id) => starts(p).find(s => s.e.Id === id);
export const start = (p, id) => at(p, id).from;
/** Distancia del eje al contorno en una dirección. */
export function reach(e, angle) {
  const half = outer(e) / 2, c = Math.cos(rad(angle - (e.FlatAngle || 0)));
  if (e.Section === 'square' && !isCrown(e)) return half / Math.max(Math.abs(Math.sin(rad(angle))), Math.abs(Math.cos(rad(angle))));
  if (e.FlatEnabled && c > 0) return Math.min(half, (e.FlatRemaining - half) / c);
  return isCrown(e) ? root(e) : half;
}
/** Radio del agujero en un punto del eje, contando los cajeados. */
export function inner(p, x) {
  let from = 0, r = (p.Bore || 0) / 2; for (const e of p.Elements) { if (x < from + length(e) + 1e-7) { r = bore(p, e) / 2; break; } from += length(e); }
  for (const c of p.Recesses || []) { const d = c.Side === 'Izquierda' ? x : total(p) - x; if (d >= 0 && d <= c.Depth && c.Depth > 0) r = Math.max(r, (c.EntranceDiameter + (c.BottomDiameter - c.EntranceDiameter) * d / c.Depth) / 2); }
  return r;
}
function samples(p, e, from = 0, to = length(e)) {
  const x0 = start(p, e.Id), xs = [from, to, (from + to) / 2];
  for (const c of p.Recesses || []) { const d = (c.Side === 'Izquierda' ? c.Depth : total(p) - c.Depth) - x0; if (d >= from && d <= to) xs.push(Math.max(from, d - .0001), Math.min(to, d + .0001)); }
  for (const g of p.Grooves || []) if (g.ElementId === e.Id) for (const v of [g.LocalAxial, g.LocalAxial + g.Width]) if (v >= from && v <= to) xs.push(v);
  return xs.map(v => Math.min(Math.max(v, .000001), length(e) - .000001));
}
export function sectionHas(e, angle, radius, tool) {
  const a = rad(angle), half = (e.Diameter || 0) / 2;
  if (e.Section === 'square' && !isCrown(e)) return Math.abs(radius * Math.sin(a)) + tool <= half + .001 && Math.abs(radius * Math.cos(a)) + tool <= half + .001;
  return radius + tool <= reach(e, angle) + .001 && (!e.FlatEnabled || radius * Math.cos(rad(angle - (e.FlatAngle || 0))) + tool <= e.FlatRemaining - half + .001);
}
const need = (ok, text) => { if (!ok) throw Error(text); };
const real = (o, ...keys) => need(keys.every(k => Number.isFinite(o[k])), 'Corrige los campos marcados');

const rules = {
  Recesses(p, o) {
    real(o, 'EntranceDiameter', 'BottomDiameter', 'Depth'); need(['Izquierda', 'Derecha'].includes(o.Side), 'Selecciona la cara del cajeado'); need(o.Depth > 0 && o.Depth <= total(p), 'El cajeado es más profundo que la pieza'); let from = 0;
    for (const e of o.Side === 'Derecha' ? [...p.Elements].reverse() : p.Elements) {
      if (from >= o.Depth) break;
      for (const d of [from, Math.min(o.Depth, from + length(e))]) { const r = (o.EntranceDiameter + (o.BottomDiameter - o.EntranceDiameter) * d / o.Depth) / 2; need(r >= bore(p, e) / 2 && r < reach(e, 0) - .001, 'El cajeado invade el exterior o es menor que el agujero'); }
      from += length(e);
    }
  },
  SetScrews(p, o, e, x0, len) {
    real(o, 'Angle', 'LocalAxial'); const r = nominal(o.Thread) / 2, x = o.LocalAxial; need(!isCrown(e), 'Un prisionero va en un cuerpo o tramo, no en una corona');
    need(r > 0 && x - r >= 0 && x + r <= len, `El prisionero debe caber entero en el tramo: centro entre ${fmt(r)} y ${fmt(len - r)} mm`);
    need(samples(p, e, x - r, x + r).every(v => reach(e, o.Angle) > inner(p, x0 + v) + .5), 'No hay pared suficiente para el prisionero');
    need(!(p.Grooves || []).some(g => g.ElementId === e.Id && g.Target === 'Exterior' && x + r > g.LocalAxial && x - r < g.LocalAxial + g.Width), 'El prisionero invade una ranura');
  },
  ExtraHoles(p, o, e, x0, len, index) {
    const r = nominal(o.Size) / 2, radial = o.Direction === RADIAL, kind = o.Kind, clear = kind === 'Avellanado' ? r * 1.8 : r; real(o, 'Angle', radial ? 'LocalAxial' : 'Radius'); if (kind !== 'Pasante') real(o, 'Depth');
    need(['Pasante', 'Ciego', 'Rosca', 'Avellanado'].includes(kind) && r > 0 && (radial || o.Radius >= 0), 'Revisa el tipo, el diámetro o el radio del taladro'); need(['Cara izquierda', 'Cara derecha', RADIAL].includes(o.Direction), 'Selecciona por dónde entra el taladro');
    need(!o.ThroughWholePart || kind === 'Pasante' && !radial, 'Pasante por toda la pieza: la entrada debe ser una cara');
    if (radial) {
      const x = o.LocalAxial; need(!isCrown(e) && kind !== 'Avellanado', 'La entrada lateral va en un cuerpo o tramo, y el avellanado solo desde una cara'); need(x - clear >= 0 && x + clear <= len, 'El taladro se sale de los extremos del tramo');
      const out = reach(e, o.Angle), hole = inner(p, x0 + x); need(r < out && out > hole + .001, 'No hay material en la entrada lateral');
      if (kind !== 'Pasante') need(o.Depth > 0 && o.Depth < (hole > 0 ? out - hole : out + reach(e, o.Angle + 180)) - .001, 'El taladro se queda sin fondo: reduce la profundidad o elige Pasante');
      need(!(p.ShaftKeyways || []).some(k => k.ElementId === e.Id && turn(k.Angle, o.Angle) < .1 && x + r > k.LocalAxial && x - r < k.LocalAxial + k.Length), 'La entrada lateral invade el chavetero');
    } else {
      need(sectionHas(e, o.Angle, o.Radius, clear), 'El taladro se sale del contorno exterior'); const depth = kind === 'Pasante' ? len : o.Depth; need(depth > 0 && depth <= len, 'El taladro es más profundo que el elemento');
      const right = o.Direction === 'Cara derecha', whole = o.ThroughWholePart;
      for (const t of whole ? p.Elements : [e]) {
        need(sectionHas(t, o.Angle, o.Radius, clear), 'El taladro atraviesa una zona sin material'); const xa = start(p, t.Id);
        for (const x of samples(p, t, right && !whole ? len - depth : 0, !right && !whole ? depth : length(t))) { const hole = inner(p, xa + x); need(hole <= 0 || o.Radius - r >= hole - .001, 'El taladro invade el agujero o el cajeado: aumenta el radio al eje'); }
      }
    }
    if (kind === 'Rosca') {
      need(validThread(r * 2, o.ThreadPitch || pitch(r * 2, 'Paso normal') || 0, o.ThreadKind || 'Paso normal'), 'Ese paso no es el de la tabla: elige «Paso especial» si es a mano');
      const l = o.ThreadLength || o.Depth; need(l > 0 && l <= o.Depth, 'La rosca es más larga que el taladro');
    }
    (p.ExtraHoles || []).forEach((h, i) => {
      if (i === index || h.ElementId !== e.Id || (h.Direction === RADIAL) !== radial) return; const a = rad(o.Angle), b = rad(h.Angle);
      const same = radial ? Math.abs(h.LocalAxial - o.LocalAxial) < .001 && turn(h.Angle, o.Angle) < .001 : Math.hypot(o.Radius * Math.sin(a) - h.Radius * Math.sin(b), o.Radius * Math.cos(a) - h.Radius * Math.cos(b)) < .001;
      if (same) need(!radial && o.Direction !== h.Direction && (kind === 'Pasante' ? len : o.Depth) + (h.Kind === 'Pasante' ? len : h.Depth) <= len, 'Dos taladros ocupan el mismo sitio');
    });
  },
  ShaftKeyways(p, o, e, x0, len) {
    real(o, 'Width', 'Depth', 'Length', 'LocalAxial', 'Angle'); const x = o.LocalAxial;
    need(!isCrown(e) && e.Section !== 'square' && o.Width > 0 && o.Width < e.Diameter && o.Depth > 0 && o.Length >= o.Width && x >= 0 && x + o.Length <= len + .001, 'El chavetero debe caber en un tramo circular y medir de largo al menos su ancho');
    need(samples(p, e, x, x + o.Length).every(v => e.Diameter / 2 - o.Depth > inner(p, x0 + v) + .001), 'El chavetero llegaría al agujero'); need(!e.FlatEnabled || reach(e, o.Angle) > e.Diameter / 2 - o.Depth + .001, 'El chavetero coincide con el planificado');
  },
  Grooves(p, o, e, x0, len, index) {
    real(o, 'LocalAxial', 'Width', 'Depth'); const { LocalAxial: x, Width: w, Depth: d } = o;
    need((isCrown(e) || e.Section !== 'square') && !e.FlatEnabled && ['Exterior', 'Interior'].includes(o.Target), 'La ranura necesita un tramo circular sin planificado'); need(x > 0 && w > 0 && d > 0 && x + w < len, 'La ranura debe quedar entera dentro del tramo');
    const ri = Math.max(...samples(p, e, x, x + w).map(v => inner(p, x0 + v))); need(d < root(e) - ri - .001, 'La ranura se come toda la pared');
    if (o.Target === 'Exterior') need(!isCrown(e), 'La ranura exterior solo va en un cuerpo o tramo'); else need(ri > 0 && Math.abs(inner(p, x0 + x) - inner(p, x0 + x + w)) < .001, 'La ranura interior necesita un agujero recto');
    (p.Grooves || []).forEach((g, j) => { if (j === index || g.ElementId !== e.Id) return; const over = x < g.LocalAxial + g.Width && x + w > g.LocalAxial; need(!over || g.Target !== o.Target && d + g.Depth < root(e) - ri - .001, 'Dos ranuras se solapan'); });
    need(!(p.ShaftKeyways || []).some(k => k.ElementId === e.Id && o.Target === 'Exterior' && x + w > k.LocalAxial && x < k.LocalAxial + k.Length), 'La ranura invade un chavetero');
  },
  Edges(p, o, e, x0, len) {
    real(o, 'Size'); const right = o.Side === 'Derecha', size = o.Size, i = p.Elements.indexOf(e) + (right ? 1 : -1), next = p.Elements[i];
    need(['Izquierda', 'Derecha'].includes(o.Side) && ['Exterior', 'Interior'].includes(o.Target) && ['Chaflán', 'Radio'].includes(o.Kind), 'Selecciona la cara, el borde y el acabado');
    need(size > 0 && size < len / 2 && (isCrown(e) || e.Section !== 'square') && !e.FlatEnabled, 'El acabado necesita un tramo circular y medir menos de media longitud'); const ri = inner(p, x0 + (right ? len - .000001 : .000001)); need(size < root(e) - ri - .001, 'El acabado llega hasta el agujero');
    if (o.Target === 'Exterior') { need(!isCrown(e) && !e.ExternalThread, 'El acabado exterior va en un cuerpo sin rosca'); const rn = next ? root(next) : ri; need(Math.abs(root(e) - rn) > size + .001, 'En ese lado no hay escalón suficiente para el acabado'); need(rn < root(e) || o.Kind === 'Radio', 'En el pie del escalón usa un radio'); }
    else need(!next && ri > 0, 'El acabado interior va en la boca del agujero, en un extremo de la pieza');
    need((p.Edges || []).filter(a => a.ElementId === e.Id && a.Side === o.Side && a.Target === o.Target).length === 1, 'Ese borde ya tiene un acabado');
    need(!(p.Grooves || []).some(g => g.ElementId === e.Id && g.Target === o.Target && (right ? g.LocalAxial + g.Width > len - size : g.LocalAxial < size)), 'El borde invade una ranura');
  },
};
/** Motivo por el que un mecanizado no se puede hacer, o null. */
export function itemError(p, list, index) {
  const o = p[list][index]; try { const s = list === 'Recesses' ? {} : at(p, o.ElementId); need(s, 'Mecanizado sin elemento'); rules[list](p, o, s.e, s.from, s.e && length(s.e), index); return null; } catch (e) { return e.message; }
}
export const names = { SetScrews: 'Prisionero', ExtraHoles: 'Taladro', Recesses: 'Cajeado', ShaftKeyways: 'Chavetero', Edges: 'Acabado', Grooves: 'Ranura' };
export function validate(p) {
  try {
    for (const { e, from } of starts(p)) {
      if (!e.FlatEnabled && !e.ExternalThread) continue; const d = e.Diameter, holes = samples(p, e).map(v => inner(p, from + v));
      need(p.DocumentType === 'shaft' && !isCrown(e) && e.Section !== 'square', 'El planificado y la rosca exterior van en un tramo circular de un eje');
      if (e.FlatEnabled) { real(e, 'FlatRemaining', 'FlatAngle'); need(e.FlatRemaining > d / 2 && e.FlatRemaining < d, 'La medida del planificado debe estar entre el radio y el diámetro'); need(holes.every(r => r < e.FlatRemaining - d / 2 - .001), 'El planificado llega hasta el agujero'); }
      if (e.ExternalThread) { need(validThread(d, e.ThreadPitch, e.ThreadKind), 'Ese paso de rosca no es el de la tabla: elige «Paso especial» si es a mano'); need(holes.every(r => r * 2 < d - 17 * Math.sqrt(3) / 24 * e.ThreadPitch - .001), 'El agujero llega al fondo de la rosca exterior'); }
    }
    if (p.ShaftInternalKeyway) {
      const with_ = p.Elements.filter(e => bore(p, e) > 0); need(with_.length, 'El chavetero interior necesita un agujero');
      for (const e of with_) { const b = bore(p, e); need(p.KeyWidth > 0 && p.KeyWidth < b && p.KeyDepth > 0 && !keyOut(p, e, b, reach(e, 0)), 'El chavetero interior no tiene pared suficiente'); }
    }
    for (const list of LISTS) for (let i = 0; i < (p[list] || []).length; i++) { const bad = itemError(p, list, i); need(!bad, `${names[list]} ${i + 1}: ${bad}`); }
    return null;
  } catch (e) { return e.message; }
}
/** La misma pieza vista desde el otro lado. */
export function mirror(source) {
  const p = structuredClone(source), len = o => length(at(p, o.ElementId).e), side = s => s === 'Izquierda' ? 'Derecha' : 'Izquierda', of = k => p[k] || [];
  for (const o of of('SetScrews')) o.LocalAxial = len(o) - o.LocalAxial;
  for (const o of of('ExtraHoles')) { if (o.Direction === RADIAL) o.LocalAxial = len(o) - o.LocalAxial; else o.Direction = o.Direction === 'Cara izquierda' ? 'Cara derecha' : 'Cara izquierda'; o.Side = { 'Lado izq.': 'Lado der.', 'Lado der.': 'Lado izq.' }[o.Side] || o.Side; }
  for (const o of of('ShaftKeyways')) o.LocalAxial = len(o) - o.LocalAxial - o.Length;
  for (const o of of('Grooves')) o.LocalAxial = len(o) - o.LocalAxial - o.Width;
  for (const o of [...of('Edges'), ...of('Recesses')]) o.Side = side(o.Side);
  p.Elements.reverse(); return p;
}
export const eligible = (p, list) => p.Elements.filter(e => !['SetScrews', 'ShaftKeyways'].includes(list) || !isCrown(e) && (list !== 'ShaftKeyways' || e.Section !== 'square'));
const r3 = n => Math.round(n * 1000) / 1000;
/** Mecanizado nuevo con medidas razonables para el elemento. */
export function fresh(p, list, id) {
  const all = eligible(p, list), e = all.find(x => x.Id === id) || all[0]; if (!e) return null; const len = length(e), hole = inner(p, start(p, e.Id) + .001), first = list === 'Recesses' && r3(Math.max(hole * 2 + 2, outer(p.Elements[0]) * .7)), ElementId = e.Id, Target = isCrown(e) ? 'Interior' : 'Exterior';
  return { SetScrews: () => ({ ElementId, Thread: 'M6', Angle: 0, LocalAxial: r3(len / 2) }),
    ExtraHoles: () => ({ ElementId, Kind: 'Pasante', Size: '8', Direction: 'Cara izquierda', Depth: Math.min(5, len), LocalAxial: r3(len / 2), Angle: 0, Radius: hole > 0 ? r3((hole + root(e)) / 2) : 0, Side: 'Ambos', ThroughWholePart: false, ThreadPitch: 1.25, ThreadKind: 'Paso normal', ThreadLeftHand: false, ThreadLength: Math.min(5, len) }),
    Recesses: () => ({ Side: 'Izquierda', EntranceDiameter: first, BottomDiameter: first, Depth: r3(Math.min(5, total(p) / 4)) }),
    ShaftKeyways: () => ({ ElementId, Width: r3(Math.min(6, len / 4)), Depth: r3(Math.min(3, (root(e) - hole) / 3)), Length: r3(Math.min(20, len * .75)), LocalAxial: r3(len * .1), Angle: 0 }),
    Edges: () => ({ ElementId, Side: 'Izquierda', Target, Kind: 'Chaflán', Size: 1 }),
    Grooves: () => ({ ElementId, Target, LocalAxial: r3(len / 3), Width: r3(Math.min(1.5, len / 6)), Depth: .5 }) }[list]();
}

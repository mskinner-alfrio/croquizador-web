// Dibujo común: las mismas órdenes sirven para la pantalla (SVG) y para el plano (PDF vectorial).
import { outer, total, length, starts, root, teeth, isCrown, isShaft, bore, keyed, fmt, strands, sign, family } from './model.js';
import { RADIAL, inner, reach, sectionHas, nominal, pitch } from './machining.js';
export const TEXT = '#194e77', DIM = '#4c8fbc', BLACK = '#000000';

const probe = document.createElement('canvas').getContext('2d');
export function measure(s, size, bold) { probe.font = `${bold ? 'bold ' : ''}100px Helvetica, Arial, sans-serif`; const n = s.split('□').length - 1; return (probe.measureText(n ? s.replaceAll('□', '') : s).width / 100 + n * .72) * size; }

/** Pasa cualquier trazado SVG a tramos absolutos M, L, C y Z. */
export function segments(d) {
  const tokens = d.match(/[a-zA-Z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?/g) || [], out = [];
  const need = { M: 2, L: 2, H: 1, V: 1, C: 6, S: 4, Q: 4, T: 2, A: 7, Z: 0 };
  let i = 0, op = '', x = 0, y = 0, sx = 0, sy = 0, px = 0, py = 0, last = '';
  while (i < tokens.length) {
    if (/[a-zA-Z]/.test(tokens[i])) op = tokens[i++]; else if (op === 'M') op = 'L'; else if (op === 'm') op = 'l';
    const k = op.toUpperCase(), rel = op !== k, n = need[k]; if (n === undefined) throw Error('Trazado no reconocido');
    const a = tokens.slice(i, i + n).map(Number); i += n;
    const X = v => rel ? x + v : v, Y = v => rel ? y + v : v;
    if (k === 'M') { x = X(a[0]); y = Y(a[1]); sx = x; sy = y; out.push(['M', x, y]); }
    else if (k === 'Z') { out.push(['Z']); x = sx; y = sy; }
    else if (k === 'L' || k === 'H' || k === 'V') { const nx = k === 'V' ? x : X(a[0]), ny = k === 'H' ? y : k === 'V' ? Y(a[0]) : Y(a[1]); x = nx; y = ny; out.push(['L', x, y]); }
    else if (k === 'C' || k === 'S') {
      const q = k === 'C' ? [X(a[0]), Y(a[1]), X(a[2]), Y(a[3]), X(a[4]), Y(a[5])] : [...(/[CS]/.test(last) ? [2 * x - px, 2 * y - py] : [x, y]), X(a[0]), Y(a[1]), X(a[2]), Y(a[3])];
      px = q[2]; py = q[3]; x = q[4]; y = q[5]; out.push(['C', ...q]);
    } else if (k === 'Q' || k === 'T') {
      const cx = k === 'Q' ? X(a[0]) : /[QT]/.test(last) ? 2 * x - px : x, cy = k === 'Q' ? Y(a[1]) : /[QT]/.test(last) ? 2 * y - py : y, nx = X(a[k === 'Q' ? 2 : 0]), ny = Y(a[k === 'Q' ? 3 : 1]);
      out.push(['C', x + (cx - x) * 2 / 3, y + (cy - y) * 2 / 3, nx + (cx - nx) * 2 / 3, ny + (cy - ny) * 2 / 3, nx, ny]); px = cx; py = cy; x = nx; y = ny;
    } else { const nx = X(a[5]), ny = Y(a[6]); arc(out, x, y, ...a.slice(0, 5), nx, ny); x = nx; y = ny; }
    last = k;
  }
  return out;
}
function arc(out, x0, y0, rx, ry, turn, large, sweep, x1, y1) {
  if (x0 === x1 && y0 === y1) return; rx = Math.abs(rx); ry = Math.abs(ry); if (!rx || !ry) { out.push(['L', x1, y1]); return; }
  const f = turn * Math.PI / 180, c = Math.cos(f), s = Math.sin(f), dx = (x0 - x1) / 2, dy = (y0 - y1) / 2, u = c * dx + s * dy, v = -s * dx + c * dy;
  const grow = u * u / (rx * rx) + v * v / (ry * ry); if (grow > 1) { rx *= Math.sqrt(grow); ry *= Math.sqrt(grow); }
  const k = (large === sweep ? -1 : 1) * Math.sqrt(Math.max(0, (rx * rx * ry * ry - rx * rx * v * v - ry * ry * u * u) / (rx * rx * v * v + ry * ry * u * u)));
  const cu = k * rx * v / ry, cv = -k * ry * u / rx, cx = c * cu - s * cv + (x0 + x1) / 2, cy = s * cu + c * cv + (y0 + y1) / 2;
  const a0 = Math.atan2((v - cv) / ry, (u - cu) / rx); let da = Math.atan2((-v - cv) / ry, (-u - cu) / rx) - a0;
  if (sweep && da < 0) da += 2 * Math.PI; if (!sweep && da > 0) da -= 2 * Math.PI;
  const n = Math.max(1, Math.ceil(Math.abs(da) / (Math.PI / 2) - 1e-9)), t = 4 / 3 * Math.tan(da / n / 4);
  const at = (p, q) => [cx + c * rx * p - s * ry * q, cy + s * rx * p + c * ry * q];
  for (let i = 0; i < n; i++) {
    const a = a0 + da * i / n, b = a0 + da * (i + 1) / n, ca = Math.cos(a), sa = Math.sin(a), cb = Math.cos(b), sb = Math.sin(b);
    out.push(['C', ...at(ca - t * sa, sa + t * ca), ...at(cb + t * sb, sb - t * cb), ...(i === n - 1 ? [x1, y1] : at(cb, sb))]);
  }
}
export const place = (segs, f) => segs.map(s => [s[0], ...s.slice(1).map((v, i) => (i % 2 ? f.ty : f.tx) + v * f.scale)]);

const safe = s => String(s).replace(/[&<>"]/g, c => `&#${c.charCodeAt(0)};`);
export class SvgPen {
  out = [];
  group(f, { alpha = 1, clip } = {}) { const id = clip && `c${Math.random().toString(36).slice(2)}`; this.out.push(`${clip ? `<clipPath id="${id}"><rect x="${clip[0]}" y="${clip[1]}" width="${clip[2]}" height="${clip[3]}"/></clipPath>` : ''}<g${alpha < 1 ? ` opacity="${alpha}"` : ''}${clip ? ` clip-path="url(#${id})"` : ''}>`); f(); this.out.push('</g>'); }
  image(img, x, y, w, h) { this.out.push(`<image href="${img.url}" x="${x}" y="${y}" width="${w}" height="${h}" preserveAspectRatio="none"/>`); }
  path(segs, { stroke = BLACK, w = .6, dash, fill } = {}) { this.out.push(`<path d="${segs.map(s => s[0] + s.slice(1).map(n => n.toFixed(2)).join(' ')).join('')}" fill="${fill || 'none'}" fill-rule="evenodd" stroke="${stroke || 'none'}" stroke-width="${w}"${dash ? ` stroke-dasharray="${dash.join(' ')}"` : ''} stroke-linejoin="round"/>`); }
  text(s, x, y, size = 8, { bold, color = TEXT, halo } = {}) { this.out.push(`<text x="${x.toFixed(2)}" y="${y.toFixed(2)}" font-size="${size}" fill="${color}"${bold ? ' font-weight="bold"' : ''}${halo ? ` stroke="#fff" stroke-width="${halo}" stroke-linejoin="round" paint-order="stroke"` : ''}>${safe(s)}</text>`); }
  svg(w, h, extra = '') { return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}" font-family="Helvetica, Arial, sans-serif" ${extra}>${this.out.join('')}</svg>`; }
}
export const line = (pen, x0, y0, x1, y1, o) => pen.path([['M', x0, y0], ['L', x1, y1]], o);
export const rect = (pen, x, y, w, h, o) => pen.path([['M', x, y], ['L', x + w, y], ['L', x + w, y + h], ['L', x, y + h], ['Z']], o);

/** Encaje por medidas del modelo, no por la caja del dibujo: la vista rápida y la exacta coinciden sin saltos. */
export function frame(p, view, box, t) {
  const d = Math.max(...p.Elements.map(outer)), l = total(p);
  const b = view === 'iso' ? box : view === 'side' ? [0, -d / 2, l, d] : [-d / 2, -d / 2, d, d];
  const scale = Math.min(t.w / b[2], t.h / b[3]);
  return { scale, tx: t.x + t.w / 2 - (b[0] + b[2] / 2) * scale, ty: t.y + t.h / 2 - (b[1] + b[3] / 2) * scale };
}
/** Arco de circunferencia como curvas. Ángulos en radianes con la Y hacia abajo; go: añadir a un trazado empezado. */
export function bend(cx, cy, r, from, sweep, go) {
  const n = Math.max(1, Math.ceil(Math.abs(sweep) / (Math.PI / 2) - 1e-9)), step = sweep / n, t = 4 / 3 * Math.tan(step / 4), at = (a, k = 0) => [cx + r * (Math.cos(a) - k * Math.sin(a)), cy + r * (Math.sin(a) + k * Math.cos(a))], out = go ? [] : [['M', ...at(from)]];
  for (let i = 0; i < n; i++) out.push(['C', ...at(from + step * i, t), ...at(from + step * (i + 1), -t), ...at(from + step * (i + 1))]); return out;
}
export const disc = (pen, x, y, r, o) => pen.path([...bend(x, y, r, 0, Math.PI * 2), ['Z']], o);

const circle = (r, x = 0, y = 0) => `M ${x + r} ${y} A ${r} ${r} 0 1 0 ${x - r} ${y} A ${r} ${r} 0 1 0 ${x + r} ${y} Z`;
const polygon = pts => 'M' + pts.map(q => q.map(n => n.toFixed(4)).join(' ')).join(' L ') + ' Z', rad = a => a * Math.PI / 180;

/** Vista inmediata a partir de las medidas, en el mismo formato que devuelve el motor exacto. */
export function quick(p) {
  const l = total(p), list = k => p[k] || [];
  const front = view => {
    const side = view === 'left' ? 1 : -1, es = side > 0 ? p.Elements : [...p.Elements].reverse(), rows = []; let seen = 0;
    for (const e of es) { const r = outer(e) / 2; if (r <= seen + .001) continue; seen = r; rows.push(isCrown(e) ? polygon(teeth(e)) : e.Section === 'square' ? polygon([[-r, -r], [r, -r], [r, r], [-r, r]]) : e.FlatEnabled ? polygon([...Array(120)].map((_, i) => { const q = reach(e, i * 3); return [side * Math.sin(rad(i * 3)) * q, -Math.cos(rad(i * 3)) * q]; })) : circle(r)); }
    const x = side > 0 ? 1e-6 : l - 1e-6, mouth = inner(p, x), hole = bore(p, es[0]) / 2; if (mouth > hole + .001) rows.push(circle(mouth));
    if (hole > 0) { const w = p.KeyWidth / 2; rows.push(keyed(p) && w > 0 && w < hole ? `M ${-w} ${-Math.sqrt(hole * hole - w * w)} L ${-w} ${-(hole + p.KeyDepth)} L ${w} ${-(hole + p.KeyDepth)} L ${w} ${-Math.sqrt(hole * hole - w * w)} A ${hole} ${hole} 0 1 1 ${-w} ${-Math.sqrt(hole * hole - w * w)} Z` : circle(hole)); }
    for (const h of list('ExtraHoles')) if (h.Direction === (side > 0 ? 'Cara izquierda' : 'Cara derecha') || h.ThroughWholePart) rows.push(circle(nominal(h.Size) / 2, side * Math.sin(rad(h.Angle)) * h.Radius, -Math.cos(rad(h.Angle)) * h.Radius));
    return { visible: rows, hidden: [] };
  };
  const visible = [], hidden = []; for (const { e, from, to } of starts(p)) { const r = outer(e) / 2, b = bore(p, e) / 2; visible.push(polygon([[from, -r], [to, -r], [to, r], [from, r]])); if (b > 0) { for (const y of [b, -b]) hidden.push(`M ${from} ${y} L ${to} ${y}`); if (keyed(p)) hidden.push(`M ${from} ${-(b + p.KeyDepth)} L ${to} ${-(b + p.KeyDepth)}`); } }
  for (const c of list('Recesses')) { const a = c.Side === 'Izquierda' ? 0 : l, b = a + (a ? -c.Depth : c.Depth), m = c.EntranceDiameter / 2, n = c.BottomDiameter / 2; hidden.push(`M ${a} ${-m} L ${b} ${-n} L ${b} ${n} L ${a} ${m}`); }
  return { left: front('left'), right: front('right'), side: { visible, hidden } };
}
/** Las líneas ocultas de cada diente ensucian el plano: solo se dejan los cuerpos, los agujeros y los chaveteros. */
function tidyHidden(p, view, rows) {
  if (view === 'iso') return [];
  if (view !== 'side') {
    const radii = p.Elements.filter(e => !isCrown(e) && e.Section !== 'square').map(e => e.Diameter / 2), found = new Set();
    for (const d of rows) { const arcs = [...d.matchAll(/[Aa]\s*([0-9.eE+-]+)[\s,]+([0-9.eE+-]+)/g)]; if (arcs.length) { const hit = arcs.map(m => radii.find(r => Math.abs(r - m[1]) < .01 && Math.abs(r - m[2]) < .01)); if (hit.every(r => r !== undefined)) hit.forEach(r => found.add(r)); } }
    return [...found].map(r => segments(circle(r)));
  }
  const crowns = starts(p).filter(s => isCrown(s.e)).map(s => {
    const b = bore(p, s.e) / 2, levels = [b, -b, ...(keyed(p) ? [-(b + p.KeyDepth)] : [])];
    for (const h of p.ExtraHoles || []) if (h.ElementId === s.e.Id || h.ThroughWholePart) { const y = -h.Radius * Math.cos(rad(h.Angle)), r = nominal(h.Size) / 2; levels.push(y - r, y + r); }
    for (const c of p.Recesses || []) for (const d of [c.EntranceDiameter, c.BottomDiameter]) levels.push(d / 2, -d / 2); return { ...s, levels };
  });
  const omit = (a, b, y) => crowns.some(c => Math.min(a, b) >= c.from - .001 && Math.max(a, b) <= c.to + .001 && c.levels.every(v => Math.abs(y - v) >= .001));
  return rows.map(d => { let x = 0, y = 0, sx = 0, sy = 0; return segments(d).map(s => { if (s[0] === 'Z') { const gone = Math.abs(y - sy) < 1e-5 && omit(x, sx, y); x = sx; y = sy; return gone ? ['M', sx, sy] : s; } const nx = s.at(-2), ny = s.at(-1), flat = s[0] !== 'M' && s.slice(1).every((v, i) => i % 2 === 0 || Math.abs(v - y) < 1e-5), gone = flat && omit(x, nx, y); x = nx; y = ny; if (s[0] === 'M') { sx = x; sy = y; } return gone ? ['M', nx, ny] : s; }); });
}
export function drawView(pen, p, view, data, f, ink = BLACK, w = .65) {
  for (const s of tidyHidden(p, view, data.hidden)) pen.path(place(s, f), { stroke: ink, w: w * .6, dash: [3, 2] });
  for (const d of data.visible) pen.path(place(segments(d), f), { stroke: ink, w });
  // Rosca exterior según norma: línea fina continua en el fondo.
  if (view === 'side') for (const { e, from, to } of starts(p)) if (e.ExternalThread) for (const s of [-1, 1]) { const y = s * (e.Diameter / 2 - .6134 * e.ThreadPitch); pen.path(place([['M', from, y], ['L', to, y]], f), { stroke: ink, w: w * .5 }); }
}

/** Rosca en texto: M8 × 1.25, con LH si es a izquierdas. */
export const threadName = (d, o) => `M${fmt(d)} × ${fmt(o.ThreadPitch || pitch(d, 'Paso normal') || 0)}${o.ThreadLeftHand ? ' LH' : ''}`;
/** Mecanizados con su marca (S prisionero, T taladro, K chavetero, G ranura, R cajeado, A acabado), dónde se ven y qué cota llevan. */
export function callouts(p) {
  const s = starts(p), by = o => s.find(q => q.e.Id === o.ElementId), l = total(p), out = [], list = k => p[k] || [], add = (tag, text, where, extra = {}) => out.push({ tag, text, where, ...extra }), deg = a => `${fmt(a)}°`;
  list('SetScrews').forEach((o, i) => { const q = by(o), r = reach(q.e, o.Angle); add(`S${i + 1}`, `Prisionero ${o.Thread} · ${deg(o.Angle)}`, { x: q.from + o.LocalAxial, r, angle: o.Angle, id: q.e.Id }, { from: q.from, to: q.from + o.LocalAxial, size: o.LocalAxial }); });
  list('ExtraHoles').forEach((o, i) => {
    const q = by(o), radial = o.Direction === RADIAL, d = nominal(o.Size), L = o.ThreadLength || o.Depth;
    const text = (o.Kind === 'Rosca' ? `${threadName(d, o)} · rosca ${fmt(L)} · prof. ${fmt(o.Depth)}` : `${o.ThroughWholePart ? 'Pasante total' : o.Kind} Ø${fmt(d)}${o.Kind === 'Pasante' ? '' : ` · prof. ${fmt(o.Depth)}`}`) + ` · ${deg(o.Angle)}${radial ? '' : o.Radius > 0 ? ` a R${fmt(o.Radius)}` : ' · centrado'}`;
    add(`T${i + 1}`, text, { x: q.from + (radial ? o.LocalAxial : 0), r: radial ? reach(q.e, o.Angle) : o.Radius, angle: o.Angle, id: q.e.Id, face: radial ? null : o.Direction === 'Cara izquierda' ? 'left' : 'right' }, radial ? { from: q.from, to: q.from + o.LocalAxial, size: o.LocalAxial } : {});
  });
  list('Recesses').forEach((o, i) => { const left = o.Side === 'Izquierda', x = left ? 0 : l; add(`R${i + 1}`, `Cajeado Ø${fmt(o.EntranceDiameter)}${Math.abs(o.EntranceDiameter - o.BottomDiameter) > .001 ? ` a Ø${fmt(o.BottomDiameter)}` : ''} · prof. ${fmt(o.Depth)}`, { x, r: o.EntranceDiameter / 2, side: true }, { from: left ? 0 : l - o.Depth, to: left ? o.Depth : l, size: o.Depth }); });
  list('ShaftKeyways').forEach((o, i) => { const q = by(o), x = q.from + o.LocalAxial; add(`K${i + 1}`, `Chavetero ${fmt(o.Width)} × ${fmt(o.Depth)} · largo ${fmt(o.Length)} · ${deg(o.Angle)}`, { x: x + o.Length / 2, r: q.e.Diameter / 2, side: true }, o.LocalAxial > 0 ? { from: q.from, to: x, size: o.LocalAxial } : {}); });
  list('Grooves').forEach((o, i) => { const q = by(o), x = q.from + o.LocalAxial; add(`G${i + 1}`, `Ranura ${o.Target === 'Interior' ? 'interior' : 'exterior'} ${fmt(o.Width)} × ${fmt(o.Depth)}`, { x: x + o.Width / 2, r: o.Target === 'Interior' ? inner(p, x) : root(q.e), side: true }, { from: q.from, to: x, size: o.LocalAxial }); });
  list('Edges').forEach((o, i) => { const q = by(o), right = o.Side === 'Derecha', x = right ? q.to : q.from; add(`A${i + 1}`, `${o.Target === 'Interior' ? 'Boca ' : ''}${o.Kind === 'Radio' ? `R${fmt(o.Size)}` : `${fmt(o.Size)} × 45°`}`, { x, r: o.Target === 'Interior' ? inner(p, Math.min(Math.max(x, 1e-6), l - 1e-6)) : outer(q.e) / 2, side: true, at: `${right ? 'derecha' : 'izquierda'}` }); });
  for (const q of s) { if (q.e.ExternalThread) add('', threadName(q.e.Diameter, q.e), { x: (q.from + q.to) / 2, r: q.e.Diameter / 2, side: true }); if (q.e.FlatEnabled) add('', `Planificado a ${fmt(q.e.FlatRemaining)} · ${deg(q.e.FlatAngle || 0)}`, { x: (q.from + q.to) / 2, r: reach(q.e, q.e.FlatAngle || 0), angle: q.e.FlatAngle || 0, id: q.e.Id }); }
  return out;
}
/** Vista frontal donde se enseña: la izquierda si se ve desde allí; si no, la derecha. Nada tapado se deja sin cota. */
function faceOf(p, w) {
  if (w.face) return w.face; const i = p.Elements.findIndex(e => e.Id === w.id), s = starts(p), open = es => es.every(q => !(sectionHas(q.e, w.angle, w.r, 0) && w.r > inner(p, (q.from + q.to) / 2) + .001));
  return open(s.slice(0, i)) || !open(s.slice(i + 1)) ? 'left' : 'right';
}

/** Cotas: fuera de la pieza, con fondo blanco y flechas. c = celda {x,y,w,h}; k = tamaño relativo del texto. names = plano;
 *  notes: 'full' con los mecanizados rotulados, 'tags' solo con su marca. Devuelve lo que ha ocupado por arriba y por abajo. */
export function dimensions(pen, p, view, f, c, k = 1, names = true, notes = 'full') {
  const o = { stroke: DIM, w: .5 * k }, size = 8 * k, d = Math.max(...p.Elements.map(outer)), used = { up: 0, down: 0 };
  const later = [], label = (...a) => later.push(a), write = (s, x, y, z = size, center = true) => { const w = measure(s, z); if (center) x -= w / 2; rect(pen, x - 1, y - z, w + 2, z + 2, { stroke: null, fill: '#ffffff' }); pen.text(s, x, y, z); };
  const arrow = (x, y, dx, dy) => { const a = 3.4 * k, b = 1.3 * k; pen.path([['M', x, y], ['L', x + dx * a - dy * b, y + dy * a + dx * b], ['L', x + dx * a + dy * b, y + dy * a - dx * b], ['Z']], { stroke: null, fill: DIM }); };
  const hdim = (a, b, y, base, s, below) => { for (const x of [a, b]) line(pen, x, base, x, y + (below ? 2 : -2), o); line(pen, a, y, b, y, o); const tight = b - a < 9 * k; arrow(a, y, tight ? -1 : 1, 0); arrow(b, y, tight ? 1 : -1, 0); if (tight) { line(pen, a - 8 * k, y, a, y, o); line(pen, b, y, b + 8 * k, y, o); } label(s, (a + b) / 2, below ? y + size + 2 * k : y - 3 * k); };
  const X = x => f.tx + x * f.scale, Y = y => f.ty + y * f.scale, top = Y(-d / 2) - 2, low = Y(d / 2) + 2, marks = [];
  const all = names ? callouts(p) : [], mine = all.filter(q => view === 'side' ? q.where.side : !q.where.side && faceOf(p, q.where) === view);
  for (const q of mine) { const w = q.where, a = rad(w.angle || 0), x = view === 'side' ? X(w.x) : X((view === 'right' ? -1 : 1) * Math.sin(a) * w.r), y = view === 'side' ? Y(-w.r) : Y(-Math.cos(a) * w.r); marks.push({ s: notes === 'tags' ? q.tag || q.text : [q.tag, q.text].filter(Boolean).join(' · '), x, y, left: view === 'side' ? w.x <= total(p) / 2 : x <= f.tx }); }
  const lay = (rows, s, mid) => { const w = measure(s, size) + 7 * k; let n = rows.findIndex(l => l.every(q => mid + w / 2 <= q[0] || mid - w / 2 >= q[1])); if (n < 0) n = rows.push([]) - 1; rows[n].push([mid - w / 2, mid + w / 2]); return n; };
  if (view === 'side') {
    line(pen, X(0) - 10, Y(0), X(total(p)) + 10, Y(0), { ...o, dash: [8, 2, 2, 2] });
    const near = [], seen = new Set(); // coronas dobles y triples: ancho de una fila y distancia entre centros
    if (names) for (const { e, from } of starts(p)) { const q = strands(e), id = `${e.ChainCode} ${e.Width}`; if (!q || seen.has(id)) continue; seen.add(id); for (const [m, n] of [[from, q.width], [from + q.width / 2, q.step]]) { const s = fmt(+n.toFixed(2)), a = X(m), b = X(m + n); hdim(a, b, top - (9 + lay(near, s, (a + b) / 2) * 12.5) * k, top, s); } }
    const lanes = []; for (const { e, from, to } of starts(p)) { const s = fmt(length(e)), a = X(from), b = X(to); hdim(a, b, top - (9 + (near.length + lay(lanes, s, (a + b) / 2)) * 12.5) * k, top, s); }
    used.up = (9 + (near.length + lanes.length) * 12.5) * k;
    const crowns = starts(p).filter(s => isCrown(s.e)); let drop = 0;
    if (names) { crowns.forEach((s, i) => { const x = (X(s.from) + X(s.to)) / 2; line(pen, x, Y(outer(s.e) / 2) + 2, x, low + 5 * k, o); label(`C${i + 1}`, x, low + 13 * k, 7 * k); }); if (crowns.length) drop = 13 * k; }
    const under = []; for (const q of all) if (q.size !== undefined && (q.where.side || q.where.id) && q.to > q.from) { const s = `${q.tag} · ${fmt(q.size)}`, a = X(q.from), b = X(q.to), n = lay(under, s, (a + b) / 2); hdim(a, b, low + drop + (7 + n * 12.5) * k, low, s, true); } // posiciones dentro de cada tramo
    drop += under.length * 12.5 * k; hdim(X(0), X(total(p)), low + drop + 9 * k, low, `${names ? 'LONGITUD TOTAL' : 'L'} ${fmt(total(p))}`, true); used.down = drop + 22 * k;
    if (names) { // Ø de cada cuerpo, en la vista donde se ve el escalón
      const vertical = (x, r, s, put) => { line(pen, x, Y(-r), x, Y(r), o); arrow(x, Y(-r), 0, 1); arrow(x, Y(r), 0, -1); put(s); }, all_ = starts(p), busy = marks.length > 0;
      all_.forEach(({ e, from, to }, i) => {
        if (isCrown(e) || all_.slice(0, i).some(q => !isCrown(q.e) && outer(q.e) === outer(e) && sign(q.e) === sign(e))) return; const r = outer(e) / 2, s = sign(e) + fmt(outer(e)), w = measure(s, size), left = i === 0, end = left || i === all_.length - 1, taken = all.filter(q => q.where.side || q.where.id === e.Id).map(q => X(q.where.x)), clear = x => Math.min(60, ...taken.map(t => Math.abs(t - x)));
        const mid = [.5, .25, .75].map(t => X(from + (to - from) * t)).filter((x, j) => !j || Math.min(x - X(from), X(to) - x) > w / 2 + 3).reduce((a, x) => clear(x) > clear(a) + w / 2 ? x : a); // lejos de los mecanizados
        if (end && !busy) { const x = left ? X(0) - 22 : X(total(p)) + 22; for (const y of [-r, r]) line(pen, left ? X(0) - 2 : X(total(p)) + 2, Y(y), x + (left ? -2 : 2), Y(y), o); vertical(x, r, s, () => label(s, left ? x - w - 5 : x + 5, Y(0) + size / 3, size, false)); }
        else if (X(to) - X(from) > w + 8 && Y(r) - Y(-r) > 22 * k) vertical(mid, r, s, () => label(s, mid, Y(0) + size / 3)); else if (end || isShaft(p)) marks.push({ s, x: mid, y: Y(-r), left: (from + to) / 2 <= total(p) / 2 });
      });
    }
  } else {
    for (const [a, b] of [[[-1, 0], [1, 0]], [[0, -1], [0, 1]]]) line(pen, X(a[0] * d / 2) + a[0] * 8, Y(a[1] * d / 2) + a[1] * 4, X(b[0] * d / 2) + b[0] * 8, Y(b[1] * d / 2) + b[1] * 4, { ...o, dash: [8, 2, 2, 2] });
    const widest = p.Elements.reduce((a, e) => outer(e) > outer(a) ? e : a), hole = inner(p, view === 'left' ? 1e-6 : total(p) - 1e-6) * 2, near = bore(p, view === 'left' ? p.Elements[0] : p.Elements.at(-1));
    hdim(X(-d / 2), X(d / 2), top - 9 * k, Y(0), `${names ? '' : sign(widest) === 'Ø' ? 'Ø máx. ' : ''}${names || sign(widest) === '□' ? sign(widest) : ''}${fmt(d)}`);
    if (hole > 0) hdim(X(-hole / 2), X(hole / 2), low + 9 * k, Y(0), `Ø${fmt(hole)}${hole > near + .001 && near > 0 ? `  ·  fondo Ø${fmt(near)}` : ''}${keyed(p) && near > 0 ? `  ·  Chavetero ${fmt(p.KeyWidth)} × ${fmt(p.KeyDepth)}` : ''}`, true);
  }
  // Rótulos a los lados, fuera de la pieza, en el orden en que están.
  const z = 7 * k, wide = notes === 'tags' ? 30 * k : 80 * k, from = c.y + 21 * k, end = c.y + c.h - 5; let full = false;
  for (const left of [true, false]) {
    const rows = marks.filter(q => q.left === left).sort((a, b) => a.y - b.y).map(q => ({ ...q, lines: wrap(q.s, wide, z) })), tall = q => q.lines.length * 8 * k + 3 * k; let y = from; if (rows.reduce((a, q) => a + tall(q), 0) > end - from) full = true;
    rows.forEach((q, i) => {
      const rest = rows.slice(i + 1).reduce((a, r) => a + tall(r), 0); y = Math.max(y, Math.min(q.y - tall(q) / 2, end - rest - tall(q))); if (y + tall(q) > end + 1) return;
      const w = Math.max(...q.lines.map(s => measure(s, z))), x = left ? c.x + 6 : c.x + c.w - 6 - w, tip = left ? x + w + 2 : x - 2, ly = y + 4.5 * k, bendX = tip + (left ? 6 : -6) * k;
      line(pen, tip, ly, bendX, ly, o); line(pen, bendX, ly, q.x, q.y, o); const dx = bendX - q.x, dy = ly - q.y, m = Math.hypot(dx, dy) || 1; arrow(q.x, q.y, dx / m, dy / m); q.lines.forEach((s, j) => label(s, x, y + 7 * k + j * 8 * k, z, false)); y += tall(q);
    });
  }
  later.forEach(a => write(...a)); return { ...used, full };
}
export const wrap = (s, width, size) => { const rows = []; let row = ''; for (const w of String(s).replace(/\s+/g, ' ').split(' ')) { const next = row ? row + ' ' + w : w; if (measure(next, size) > width && row) { rows.push(row); row = w; } else row = next; } rows.push(row); return rows; };
/** Lápiz que no pinta: sirve para saber cuánto ocupan las cotas antes de encajar la vista. */
export const dry = { path() {}, text() {} };
export { family };

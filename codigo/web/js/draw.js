// Dibujo común: las mismas órdenes sirven para la pantalla (SVG) y para el plano (PDF vectorial).
import { outer, total, length, starts, root, teeth, isCrown, fmt, sign, family } from './model.js';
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
const place = (segs, f) => segs.map(s => [s[0], ...s.slice(1).map((v, i) => (i % 2 ? f.ty : f.tx) + v * f.scale)]);

export class SvgPen {
  out = [];
  path(segs, { stroke = BLACK, w = .6, dash, fill } = {}) { this.out.push(`<path d="${segs.map(s => s[0] + s.slice(1).map(n => n.toFixed(2)).join(' ')).join('')}" fill="${fill || 'none'}" fill-rule="evenodd" stroke="${stroke || 'none'}" stroke-width="${w}"${dash ? ` stroke-dasharray="${dash.join(' ')}"` : ''} stroke-linejoin="round"/>`); }
  text(s, x, y, size = 8, { bold, color = TEXT } = {}) { this.out.push(`<text x="${x.toFixed(2)}" y="${y.toFixed(2)}" font-size="${size}" fill="${color}"${bold ? ' font-weight="bold"' : ''}>${s.replace(/[&<>]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' })[c])}</text>`); }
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
const circle = r => `M ${r} 0 A ${r} ${r} 0 1 0 ${-r} 0 A ${r} ${r} 0 1 0 ${r} 0 Z`;
const boreOutline = p => { const r = p.Bore / 2; if (!r) return []; if (!p.Keyway) return [circle(r)]; const w = p.KeyWidth / 2, y = -Math.sqrt(r * r - w * w), top = -(r + p.KeyDepth); return [`M ${-w} ${y} L ${-w} ${top} L ${w} ${top} L ${w} ${y} A ${r} ${r} 0 1 1 ${-w} ${y} Z`]; };

/** Vista inmediata a partir de las medidas, en el mismo formato que devuelve el motor exacto. */
export function quick(p) {
  const front = es => { let seen = 0; const rows = []; for (const e of es) { const r = outer(e) / 2; if (r > seen + .001) { rows.push(isCrown(e) ? 'M' + teeth(e).map(q => q.map(n => n.toFixed(4)).join(' ')).join(' L ') + ' Z' : e.Section === 'square' ? `M ${-r} ${-r} L ${r} ${-r} L ${r} ${r} L ${-r} ${r} Z` : circle(r)); seen = isCrown(e) ? root(e) : r; if (isCrown(e)) seen = r; } } return { visible: [...rows, ...boreOutline(p)], hidden: [] }; };
  const side = starts(p).map(({ e, from, to }) => { const r = outer(e) / 2; return `M ${from} ${-r} L ${to} ${-r} L ${to} ${r} L ${from} ${r} Z`; });
  const l = total(p), hidden = []; if (p.Bore > 0) { hidden.push(`M 0 ${p.Bore / 2} L ${l} ${p.Bore / 2}`, `M 0 ${-p.Bore / 2} L ${l} ${-p.Bore / 2}`); if (p.Keyway) hidden.push(`M 0 ${-(p.Bore / 2 + p.KeyDepth)} L ${l} ${-(p.Bore / 2 + p.KeyDepth)}`); }
  return { left: front(p.Elements), right: front([...p.Elements].reverse()), side: { visible: side, hidden } };
}
/** Las líneas ocultas de cada diente ensucian el plano: solo se dejan los cuerpos, el agujero y el chavetero. */
function tidyHidden(p, view, rows) {
  if (view === 'iso') return [];
  if (view !== 'side') {
    const radii = p.Elements.filter(e => !isCrown(e) && e.Section !== 'square').map(e => e.Diameter / 2), found = new Set();
    for (const d of rows) { const arcs = [...d.matchAll(/[Aa]\s*([0-9.eE+-]+)[\s,]+([0-9.eE+-]+)/g)]; if (arcs.length) { const hit = arcs.map(m => radii.find(r => Math.abs(r - m[1]) < .01 && Math.abs(r - m[2]) < .01)); if (hit.every(r => r !== undefined)) hit.forEach(r => found.add(r)); } }
    return [...found].map(r => segments(circle(r)));
  }
  const crowns = starts(p).filter(s => isCrown(s.e)), levels = [p.Bore / 2, -p.Bore / 2, ...(p.Keyway ? [-(p.Bore / 2 + p.KeyDepth)] : [])];
  const omit = (a, b, y) => crowns.some(c => Math.min(a, b) >= c.from - .001 && Math.max(a, b) <= c.to + .001) && levels.every(v => Math.abs(y - v) >= .001);
  return rows.map(d => { let x = 0, y = 0, sx = 0, sy = 0; return segments(d).map(s => { if (s[0] === 'Z') { const gone = Math.abs(y - sy) < 1e-5 && omit(x, sx, y); x = sx; y = sy; return gone ? ['M', sx, sy] : s; } const nx = s.at(-2), ny = s.at(-1), flat = s[0] !== 'M' && s.slice(1).every((v, i) => i % 2 === 0 || Math.abs(v - y) < 1e-5), gone = flat && omit(x, nx, y); x = nx; y = ny; if (s[0] === 'M') { sx = x; sy = y; } return gone ? ['M', nx, ny] : s; }); });
}
export function drawView(pen, p, view, data, f, ink = BLACK, w = .65) {
  for (const s of tidyHidden(p, view, data.hidden)) pen.path(place(s, f), { stroke: ink, w: w * .6, dash: [3, 2] });
  for (const d of data.visible) pen.path(place(segments(d), f), { stroke: ink, w });
}

/** Cotas: fuera de la pieza, con fondo blanco y flechas. c = celda {x,y,w,h}; k = tamaño relativo del texto. */
export function dimensions(pen, p, view, f, c, k = 1, names = true) {
  const o = { stroke: DIM, w: .5 * k }, size = 8 * k, d = Math.max(...p.Elements.map(outer)), bottom = c.y + c.h;
  const later = [], label = (...a) => later.push(a), write = (s, x, y, z = size, center = true) => { const w = measure(s, z); if (center) x -= w / 2; rect(pen, x - 1, y - z, w + 2, z + 2, { stroke: null, fill: '#ffffff' }); pen.text(s, x, y, z); };
  const arrow = (x, y, dx, dy) => { const a = 3.4 * k, b = 1.3 * k; pen.path([['M', x, y], ['L', x + dx * a - dy * b, y + dy * a + dx * b], ['L', x + dx * a + dy * b, y + dy * a - dx * b], ['Z']], { stroke: null, fill: DIM }); };
  const hdim = (a, b, y, base, s, below) => { for (const x of [a, b]) line(pen, x, base, x, y + (below ? 2 : -2), o); line(pen, a, y, b, y, o); const tight = b - a < 9 * k; arrow(a, y, tight ? -1 : 1, 0); arrow(b, y, tight ? 1 : -1, 0); if (tight) { line(pen, a - 8 * k, y, a, y, o); line(pen, b, y, b + 8 * k, y, o); } label(s, (a + b) / 2, below ? y + size + 2 * k : y - 3 * k); };
  const X = x => f.tx + x * f.scale, Y = y => f.ty + y * f.scale, top = Y(-d / 2) - 2, low = Y(d / 2) + 2;
  if (view === 'side') {
    line(pen, X(0) - 10, Y(0), X(total(p)) + 10, Y(0), { ...o, dash: [8, 2, 2, 2] });
    const lanes = []; const dims = starts(p).map(({ e, from, to }) => { const s = fmt(length(e)), w = measure(s, size) + 7 * k, mid = (X(from) + X(to)) / 2; let n = lanes.findIndex(l => l.every(q => mid + w / 2 <= q[0] || mid - w / 2 >= q[1])); if (n < 0) n = lanes.push([]) - 1; lanes[n].push([mid - w / 2, mid + w / 2]); return { a: X(from), b: X(to), n, s }; });
    for (const q of dims) hdim(q.a, q.b, top - (9 + q.n * 12.5) * k, top, q.s);
    const crowns = starts(p).filter(s => isCrown(s.e)); let drop = 0;
    if (names) { crowns.forEach((s, i) => { const x = (X(s.from) + X(s.to)) / 2; line(pen, x, Y(outer(s.e) / 2) + 2, x, low + 5 * k, o); label(`C${i + 1}`, x, low + 13 * k, 7 * k); }); if (crowns.length) drop = 13 * k; }
    hdim(X(0), X(total(p)), low + drop + 9 * k, low, `${names ? 'LONGITUD TOTAL' : 'L'} ${fmt(total(p))}`, true);
    if (names) { // Ø de cada cuerpo, en la vista donde se ve el escalón
      const ends = [p.Elements[0], p.Elements.at(-1)]; ends.forEach((e, i) => { if (isCrown(e) || ends[1 - i] === e && i) return; const r = outer(e) / 2, left = i === 0, x = left ? X(0) - 22 : X(total(p)) + 22; for (const y of [-r, r]) line(pen, left ? X(0) - 2 : X(total(p)) + 2, Y(y), x + (left ? -2 : 2), Y(y), o); line(pen, x, Y(-r), x, Y(r), o); arrow(x, Y(-r), 0, 1); arrow(x, Y(r), 0, -1); const s = sign(e) + fmt(outer(e)), w = measure(s, size); label(s, left ? x - w - 5 : x + 5, Y(0) + size / 3, size, false); });
    }
    later.forEach(a => write(...a)); return;
  }
  for (const [a, b] of [[[-1, 0], [1, 0]], [[0, -1], [0, 1]]]) line(pen, X(a[0] * d / 2) + a[0] * 8, Y(a[1] * d / 2) + a[1] * 4, X(b[0] * d / 2) + b[0] * 8, Y(b[1] * d / 2) + b[1] * 4, { ...o, dash: [8, 2, 2, 2] });
  const widest = p.Elements.reduce((a, e) => outer(e) > outer(a) ? e : a);
  hdim(X(-d / 2), X(d / 2), top - 9 * k, Y(0), `${names ? '' : sign(widest) === 'Ø' ? 'Ø máx. ' : ''}${names || sign(widest) === '□' ? sign(widest) : ''}${fmt(d)}`);
  if (p.Bore > 0) hdim(X(-p.Bore / 2), X(p.Bore / 2), low + 9 * k, Y(0), `Ø${fmt(p.Bore)}${p.Keyway ? `  ·  Chavetero ${fmt(p.KeyWidth)} × ${fmt(p.KeyDepth)}` : ''}`, true);
  later.forEach(a => write(...a));
}
export { family };

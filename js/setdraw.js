// Dibujo de un conjunto: el mismo para la pantalla (lienzo) y para la hoja (SVG y PDF). v: { z píxeles por mm, x, y del origen }.
import { teeth, bore as boreOf } from './model.js';
import { bend, disc, line, measure, TEXT } from './draw.js';
import { isPart, radius, layers, layout, solve } from './assembly.js';

export const colors = ['#2b3a48', '#d8642f', '#1d9e75', '#7f77dd', '#ba7517', '#d4537e'], color = i => colors[i % colors.length], MARK = '#b3261e', DRIVE = '#c24e14', BLUE = '#1783cd', FONT = 'Helvetica, Arial, sans-serif';
export class CanvasPen {
  constructor(ctx) { this.c = ctx; }
  trace(segs) { const c = this.c; c.beginPath(); for (const s of segs) { if (s[0] === 'M') c.moveTo(s[1], s[2]); else if (s[0] === 'L') c.lineTo(s[1], s[2]); else if (s[0] === 'C') c.bezierCurveTo(s[1], s[2], s[3], s[4], s[5], s[6]); else c.closePath(); } }
  path(segs, { stroke = '#000000', w = .6, dash, fill } = {}) { const c = this.c; this.trace(segs); if (fill) { c.fillStyle = fill; c.fill('evenodd'); } if (stroke) { c.strokeStyle = stroke; c.lineWidth = w; c.lineJoin = 'round'; c.setLineDash(dash || []); c.stroke(); } }
  text(s, x, y, size = 8, { bold, color = TEXT, halo } = {}) { const c = this.c; c.font = `${bold ? 'bold ' : ''}${size}px ${FONT}`; if (halo) { c.lineJoin = 'round'; c.setLineDash([]); c.lineWidth = halo; c.strokeStyle = '#fff'; c.strokeText(s, x, y); } c.fillStyle = color; c.fillText(s, x, y); }
  group(f, { alpha = 1, clip } = {}) { const c = this.c; c.save(); c.globalAlpha *= alpha; if (clip) { c.beginPath(); c.rect(...clip); c.clip(); } f(); c.restore(); }
  image(img, x, y, w, h) { this.c.drawImage(img.el, ...(img.crop || [0, 0, img.w, img.h]), x, y, w, h); }
}
/** Parte visible de la foto, en mm. aspect: alto entre ancho de la foto entera. */
export const photoBox = (p, aspect) => ({ x: p.X + p.CropX * p.Width, y: p.Y + p.CropY * p.Width * aspect, w: p.CropW * p.Width, h: p.CropH * p.Width * aspect });
/** Dónde va la marca respecto al centro: nunca encima de su rueda, aunque el dibujo esté muy reducido. */
export function markAt(n, resolve, z, gap) { const l = Math.hypot(n.MarkDx, n.MarkDy), min = radius(n, resolve) + gap / z; return l >= min ? [n.MarkDx, n.MarkDy] : l < 1e-6 ? [-min, 0] : [n.MarkDx * min / l, n.MarkDy * min / l]; }
/** Lo que ocupa, en píxeles con el origen en (0,0). u: tamaño de las marcas y los rótulos, que no encogen con la escala. */
export function extent(a, resolve, box, z, u, marks = true) {
  let r = null; const add = (x0, y0, x1, y1) => { r = r ? [Math.min(r[0], x0), Math.min(r[1], y0), Math.max(r[2], x1), Math.max(r[3], y1)] : [x0, y0, x1, y1]; };
  for (const n of a.Nodes) { const q = Math.max(radius(n, resolve) * z + 3 * u, marks ? 30 * u : 0); add(n.X * z - q, n.Y * z - q, n.X * z + q, n.Y * z + q); if (marks) { const [dx, dy] = markAt(n, resolve, z, 17 * u); add((n.X + dx) * z - 14 * u, (n.Y + dy) * z - 14 * u, (n.X + dx) * z + 14 * u, (n.Y + dy) * z + 14 * u); } }
  if (box) add(box.x * z, box.y * z, (box.x + box.w) * z, (box.y + box.h) * z); return r;
}
export function fit(a, resolve, box, w, h, margin, marks = true) {
  let z = 1, e = null; for (let i = 0; i < 6; i++) { e = extent(a, resolve, box, z, 1, marks); if (!e) return { z: Math.min(w, h) / 500, x: w / 2, y: h / 2 }; z = Math.min(Math.max(z * Math.min((w - 2 * margin) / Math.max(1, e[2] - e[0]), (h - 2 * margin) / Math.max(1, e[3] - e[1])), .02), 20); }
  e = extent(a, resolve, box, z, 1, marks); return { z, x: w / 2 - (e[0] + e[2]) / 2, y: h / 2 - (e[1] + e[3]) / 2 };
}
const profiles = new Map(), profile = e => { const k = [e.Family, e.Teeth, e.Module, e.Pitch, e.RollerDiameter, e.OuterDiameter, e.MeshPitchDiameter, e.MeshWire].join(); if (!profiles.has(k)) { if (profiles.size > 200) profiles.clear(); profiles.set(k, teeth(e)); } return profiles.get(k); };

export function drawSet(pen, a, resolve, v, { u = 1, small, motion = null, selected, editing, photo, chains = a.Chains.map(c => ({ c, l: layout(c, a, resolve) })).filter(q => q.l) } = {}) {
  const X = x => x * v.z + v.x, Y = y => y * v.z + v.y, w = (small ? .8 : 1.3) * u, veil = photo ? .45 : 1, center = (s, x, y, size, ink, halo) => pen.text(s, x - measure(s, size, true) / 2, y + size * .36, size, { bold: true, color: ink, halo: halo && 3.5 * u });
  const soft = (f) => veil < 1 ? pen.group(f, { alpha: veil }) : f(), head = (x, y, dx, dy, s, ink) => { const bx = x - dx * s * 1.3, by = y - dy * s * 1.3; pen.path([['M', x, y], ['L', bx - dy * s * .6, by + dx * s * .6], ['L', bx + dy * s * .6, by - dx * s * .6], ['Z']], { stroke: null, fill: ink }); };
  for (const n of a.Nodes) {
    const x = X(n.X), y = Y(n.Y), part = isPart(n) ? resolve(n) : null, r = radius(n, resolve) * v.z;
    if (!part) {
      const ink = isPart(n) ? MARK : '#6a7781'; soft(() => disc(pen, x, y, r, { stroke: null, fill: isPart(n) ? '#fbe3e3' : '#e3e7ea' })); disc(pen, x, y, r, { stroke: ink, w }); if (!isPart(n)) disc(pen, x, y, Math.max(2 * u, r * .2), { stroke: ink, w }); else if (!small) center(`${n.PartCode} no está`, x, y, 11 * u, MARK, true);
    } else {
      for (const l of layers(part, n.Flipped)) {
        const q = l.d / 2 * v.z; if (l.hidden) { disc(pen, x, y, q, { stroke: '#5e839f', w: w * .8, dash: [4 * u, 3 * u] }); continue; }
        if (l.crown) { const segs = profile(l.e).map((p, i) => [i ? 'L' : 'M', x + p[0] * v.z, y + p[1] * v.z]); segs.push(['Z']); soft(() => pen.path(segs, { stroke: null, fill: '#d9e8f3' })); pen.path(segs, { stroke: TEXT, w }); }
        else if (l.e.Section === 'square') { const s = [['M', x - q, y - q], ['L', x + q, y - q], ['L', x + q, y + q], ['L', x - q, y + q], ['Z']]; soft(() => pen.path(s, { stroke: null, fill: '#edf4fa' })); pen.path(s, { stroke: TEXT, w: w * .8 }); }
        else { soft(() => disc(pen, x, y, q, { stroke: null, fill: '#edf4fa' })); disc(pen, x, y, q, { stroke: TEXT, w: w * .8 }); }
      }
      disc(pen, x, y, Math.max((small ? 1.5 : 3) * u, boreOf(part, part.Elements[0]) / 2 * v.z), { stroke: TEXT, w, fill: '#ffffff' });
    }
    const ring = n.Id === selected ? BLUE : editing?.stops.some(s => s.NodeId === n.Id) ? editing.ink : null; if (ring) disc(pen, x, y, r + 6 * u, { stroke: ring, w: 2.5 * u });
  }
  const chain = (l, ink, forward) => {
    const t = Math.min(Math.max(3.2 * Math.sqrt(v.z / u * 2.6), small ? 1.2 : 2), 6) * u, segs = []; l.arcs.forEach((q, i) => { segs.push(['M', X(q.from[0]), Y(q.from[1])]); if (q.sweep > 1e-4) segs.push(...bend(X(q.center[0]), Y(q.center[1]), q.radius * v.z, q.start, q.clockwise ? q.sweep : -q.sweep, true)); segs.push(['L', X(l.lines[i][1][0]), Y(l.lines[i][1][1])]); });
    pen.path(segs, { stroke: ink, w: t, dash: small ? null : [t * 1.3, t * .55] });
    if (forward !== undefined && !small) for (const [p, q] of l.lines) { const dx = X(q[0]) - X(p[0]), dy = Y(q[1]) - Y(p[1]), len = Math.hypot(dx, dy), s = forward ? 1 : -1, k = forward ? .36 : .64; if (len > 60 * u) head(X(p[0]) + dx * k, Y(p[1]) + dy * k, dx / len * s, dy / len * s, 9 * u, ink); }
  };
  for (const { c, l } of chains) if (c.Id !== editing?.id) chain(l, color(c.ColorIndex), motion?.forward[c.Id]);
  if (editing) { const l = layout({ Stops: editing.stops }, a, resolve); if (l) chain(l, editing.ink); } if (small) return;
  if (motion) for (const n of a.Nodes) {
    const m = motion.nodes.get(n.Id); if (!m) continue; const x = X(n.X), y = Y(n.Y), r = Math.max(radius(n, resolve) * v.z * .66, 11 * u), drive = n.Id === motion.driveId, ink = motion.broken.has(n.Id) ? MARK : drive ? DRIVE : '#0f5e98', s = m.clockwise ? 1 : -1, half = .942;
    pen.path(bend(x, y, r, -Math.PI / 2 - half * s, 2 * half * s), { stroke: ink, w: (drive ? 3.4 : 2.4) * u }); const t = -Math.PI / 2 + half * s, dx = -Math.sin(t) * s, dy = Math.cos(t) * s, z = Math.min(Math.max(r * .22, 5 * u), 10 * u); head(x + Math.cos(t) * r + dx * z * 1.1, y + Math.sin(t) * r + dy * z * 1.1, dx, dy, z, ink);
    center(drive ? 'Tracción' : m.label, x, y + Math.max(r * .5, 12 * u), 12 * u, ink, true);
  }
  for (const n of a.Nodes) {
    const [dx, dy] = markAt(n, resolve, v.z, 17 * u), x = X(n.X), y = Y(n.Y), px = X(n.X + dx), py = Y(n.Y + dy), q = 12 * u, l = Math.hypot(x - px, y - py), ink = n.Id === a.Drive?.NodeId ? DRIVE : MARK;
    if (l > q) line(pen, px + (x - px) * q / l, py + (y - py) * q / l, x, y, { stroke: ink, w: u }); disc(pen, x, y, 2 * u, { stroke: null, fill: ink }); disc(pen, px, py, q, { stroke: ink, w: 1.5 * u, fill: '#ffffff' }); center(String(n.Mark), px, py, 12 * u, ink);
  }
}
export { solve, layout };

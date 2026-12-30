// Plano A4 apaisado de una pieza. Lleva la pieza dentro (document.json) y su código de recuperación, como en Windows y Android.
import { SvgPen, line, rect, frame, drawView, dimensions, callouts, measure, wrap, dry, TEXT, family } from './draw.js';
import { PdfPen, build } from './pdf.js';
import { isCrown, isShaft, outer, length, bore, fmt, strands, sign, VERSION } from './model.js';
import { encode } from './code.js';
import { qr } from './qr.js';

const EDGE = { stroke: '#afc8da', w: .55 }, today = () => new Date().toLocaleDateString('es-ES', { day: '2-digit', month: '2-digit', year: 'numeric' });
const chop = (s, width, size) => { const rows = []; let row = ''; for (const c of s) { if (measure(row + c, size) > width) { rows.push(row); row = c; } else row += c; } rows.push(row); return rows; };
export function head(pen) {
  rect(pen, 9, 9, 824, 577, { stroke: TEXT, w: .55 }); rect(pen, 9, 9, 824, 27, { stroke: null, fill: TEXT }); pen.text('CROQUIZADOR DE EJES Y PIÑONES', 19, 27, 12, { bold: true, color: '#ffffff' });
  const by = `Web ${VERSION}  ·  Creado por Kolopenco`; pen.text(by, 823 - measure(by, 8), 26, 8, { color: '#ffffff' });
}
/** Piezas que se preparan antes de dibujar: el código y su QR. */
export async function prepare(p) { let code = ''; try { code = await encode(p); } catch { /* demasiado grande: la pieza va igualmente dentro del PDF */ } return { code, grid: code && qr(code) }; }

const split = e => { const s = strands(e); return s ? ` · ${s.count} filas de ${fmt(+s.width.toFixed(2))} cada ${fmt(+s.step.toFixed(2))}` : ''; };
const rowsOf = p => { let n = 0; return p.Elements.map((e, i) => isCrown(e) ? `C${++n} · ${family(e)} · Z${e.Teeth} · Ø ext. ${fmt(outer(e))} × ${fmt(e.Width)}${split(e)}` : `${isShaft(p) ? `Tramo ${i + 1}` : 'Cuerpo'} · ${sign(e)}${fmt(e.Diameter)} × ${fmt(e.Length)}${isShaft(p) && p.ShaftSingleBore === false && bore(p, e) ? ` · agujero Ø${fmt(bore(p, e))}` : ''}`); };

/** Devuelve las hojas ya dibujadas. */
export function compose(Pen, p, views, { code = '', grid = null } = {}) {
  const pen = new Pen(), pages = [pen]; head(pen); let detail = false; const marks = callouts(p);
  const cells = [['side', 'VISTA LATERAL', 16, 44], ['left', 'VISTA FRONTAL IZQUIERDA', 428, 44], ['iso', 'VISTA ISOMÉTRICA', 16, 247], ['right', 'VISTA FRONTAL DERECHA', 428, 247]];
  for (const [view, title, x, y] of cells) {
    const c = { x, y, w: 398, h: 198 }; rect(pen, x, y, c.w, c.h, EDGE); rect(pen, x, y, c.w, 17, { stroke: null, fill: '#eef5fa' }); pen.text(title, x + 7, y + 12, 7.6, { bold: true });
    if (view === 'iso') { const f = frame(p, view, views.iso.box, { x: x + 36, y: y + 30, w: c.w - 72, h: c.h - 44 }); drawView(pen, p, view, views.iso, f); continue; }
    const side = view === 'side', fit = (notes, up, down) => { const m = marks.length ? (notes === 'tags' ? 50 : side ? 96 : 104) : side ? 85 : 73; return frame(p, view, null, { x: x + m, y: y + up, w: c.w - 2 * m, h: Math.max(14, c.h - up - down) }); };
    let f, notes; for (notes of ['full', 'tags']) { // se mide cuánto ocupan las cotas y se encaja la pieza en lo que queda
      let up = side ? 52 : 45, down = side ? 30 : 33, r; for (let i = 0; i < 3; i++) { f = fit(notes, up, down); r = dimensions(dry, p, view, f, c, 1, true, notes); if (!side) break; up = Math.max(30, 22 + r.up); down = Math.max(24, 8 + r.down); } if (!r.full) break;
    }
    if (notes === 'tags') detail = true; dimensions(pen, p, view, f, c, 1, true, notes); drawView(pen, p, view, views[view], f);
  }
  rect(pen, 16, 454, 810, 125, EDGE); for (const x of [395, 666]) line(pen, x, 454, x, 579, EDGE);
  pen.text((p.Name || (isShaft(p) ? 'Eje sin nombre' : 'Piñón sin nombre')).slice(0, 60), 24, 471, 11, { bold: true }); let y = 487;
  const extra = [['Tratamiento', p.Treatment], ['Dureza', p.Hardness], ['Acabado', p.Finish]].filter(([, v]) => v).map(([k, v]) => `${k}: ${v}`).join(' · ');
  for (const [k, v, n] of [['Código', p.Code, 1], ['Máquina', p.Machine, 1], ['Posición', p.Position, 1], ['Material', [p.Material, extra].filter(Boolean).join(' · '), 2], ['Observaciones', p.Notes, 3]]) for (const row of wrap(`${k}: ${v || '—'}`, 360, 7.5).slice(0, n)) { if (y > 574) break; pen.text(row, 24, y, 7.5); y += 11; }
  const rows = rowsOf(p), room = 14, step = Math.min(11.5, 86 / Math.min(rows.length, room)), many = rows.length > room; if (many) detail = true;
  pen.text('Elementos de la pieza · de izquierda a derecha', 405, 471, 8, { bold: true });
  rows.slice(0, many ? room - 1 : room).forEach((s, i) => { let z = Math.min(8, step); while (measure(s, z) > 252) z -= .25; pen.text(s, 405, 484 + i * step, z); }); if (many) pen.text(`… y ${rows.length - room + 1} más en la hoja siguiente`, 405, 484 + (room - 1) * step, Math.min(8, step));
  pen.text(`Fecha de creación del plano: ${today()}`, 405, 575, 6.5);
  pen.text('RECUPERAR GEOMETRÍA', 674, 466, 7, { bold: true }); const small = code ? chop(code, 144, 4.8) : [];
  if (grid) { const q = 74, dot = q / (grid.length + 8), x0 = 671 + 4 * dot, y0 = 469 + 4 * dot, segs = []; grid.forEach((r, j) => { for (let i = 0; i < r.length; i++) if (r[i]) { let w = 1; while (r[i + w]) w++; const a = x0 + i * dot, b = y0 + j * dot, c = a + w * dot, d = b + dot; segs.push(['M', a, b], ['L', c, b], ['L', c, d], ['L', a, d], ['Z']); i += w; } }); pen.path(segs, { stroke: null, fill: '#000000' }); }
  ['Con Croquizador:', 'menú, «Importar', 'con código».', 'Sin ficha ni fotos.'].forEach((s, i) => pen.text(s, 752, 484 + i * 9, 6.5));
  if (small.length <= 6) small.forEach((s, i) => pen.text(s, 674, 549 + i * 5, 4.8)); else pen.text('Código completo en la hoja siguiente', 674, 559, 6.5);
  if (detail || small.length > 6) {
    let page = null, at = 0; const open = () => { page = new Pen(); pages.push(page); head(page); page.text(`${p.Code}${p.Name ? ' · ' + p.Name : ''} · detalle`, 24, 56, 12, { bold: true }); at = 76; }, put = (s, z = 9, gap = 13, o) => { if (!page || at > 572) open(); page.text(s, 24, at, z, o); at += gap; };
    if (many) { put('Elementos, de izquierda a derecha', 10, 15, { bold: true }); rows.forEach(s => put(s)); if (page) at += 8; }
    if (detail && marks.length) { put('Mecanizados', 10, 15, { bold: true }); for (const q of marks) { const i = p.Elements.findIndex((e, n) => { let from = 0; for (let k = 0; k < n; k++) from += length(p.Elements[k]); return q.from !== undefined && q.where.x >= from - 1e-6 && q.where.x <= from + length(e) + 1e-6; }); for (const s of wrap(`${q.tag ? q.tag + ' · ' : ''}${q.text}${q.where.at ? ` · cara ${q.where.at}` : ''}${q.size !== undefined && !q.tag.startsWith('R') ? ` · a ${fmt(q.size)} mm del inicio del elemento ${i + 1}` : ''}`, 780, 9)) put(s); } if (page) at += 8; }
    if (small.length > 6) { put('Código de recuperación: cópialo entero, sin este título', 10, 15, { bold: true }); chop(code, 780, 9).forEach(s => put(s, 9, 11)); }
  }
  return pages;
}
const label = (p, i) => `role="img" aria-label="Plano de la pieza, hoja ${i + 1}"`;
export const preview = (p, views, more) => compose(SvgPen, p, views, more).map((pen, i) => pen.svg(842, 595, label(p, i))).join('');
export const pdf = (p, views, more) => build(compose(PdfPen, p, views, more), { title: p.Name || p.Code, attach: ['document.json', 'application/json', new TextEncoder().encode(JSON.stringify(p, null, 2))] });

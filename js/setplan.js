// Hoja A4 de un conjunto, con la disposición de Windows y Android: croquis a escala, piezas y cadenas a la derecha y cajetín abajo.
import { SvgPen, line, rect, disc, measure, wrap, TEXT } from './draw.js';
import { PdfPen, build } from './pdf.js';
import { head } from './plan.js';
import { fmt, bore } from './model.js';
import { isPart, describe, layout, solve, node } from './assembly.js';
import { drawSet, extent, photoBox, color } from './setdraw.js';

const SCALES = [1, 1.5, 2, 2.5, 3, 3.5, 4, 5, 6, 7, 8, 10, 12, 15, 18, 20, 25, 30, 35, 40, 50, 60, 75, 100, 150, 200, 300, 500, 1000], EDGE = { stroke: '#afc8da', w: .7 }, DARK = '#173b56', GRAY = '#4b657a';
const cut = (s, size, width, bold) => { if (measure(s, size, bold) <= width) return s; while (s && measure(s + '…', size, bold) > width) s = s.slice(0, -1); return s.trimEnd() + '…'; };
const panel = (pen, x, y, w, h, title) => { rect(pen, x, y, w, h, { ...EDGE, fill: '#ffffff' }); rect(pen, x, y, w, 17, { ...EDGE, fill: '#eef5fa' }); pen.text(cut(title, 7.6, w - 12, true), x + 7, y + 12, 7.6, { bold: true }); };

function rowsOf(a, resolve, motion) {
  const parts = [...a.Nodes].sort((x, y) => x.Mark - y.Mark).map(n => {
    const p = isPart(n) ? resolve(n) : null, on = a.Chains.filter(c => c.Stops.some(s => s.NodeId === n.Id)).map(c => c.Name).join(', '), m = motion?.nodes.get(n.Id), drive = n.Id === motion?.driveId, tail = on ? ` · ${on}` : '';
    return { mark: n.Mark, title: !isPart(n) ? n.Label || 'Tensor / rodillo' : p ? `${p.Code} · ${p.Name || 'Sin nombre'}` : `${n.PartCode} · no está en el catálogo`, detail: !isPart(n) ? `Ø${fmt(n.Diameter)} mm aprox.${n.Material ? ` · ${n.Material}` : ''}${tail}` : p ? describe(p, !!n.Flipped) + (p.Bore > 0 ? ` · Ø${fmt(p.Bore)}` : '') + tail : 'Sin ficha',
      extra: !m ? '' : motion.broken.has(n.Id) ? 'Giro: no cuadra, se bloquearía' : `${drive ? 'Tracción · ' : ''}${m.clockwise ? 'Horario' : 'Antihorario'}${drive ? '' : ` · ${m.full} vueltas`}` };
  });
  const chains = a.Chains.map(c => { const l = layout(c, a, resolve); return { ink: color(c.ColorIndex), title: `${c.Name}${l?.standard ? ` · ${l.standard}` : ''}${!l ? '' : l.links ? ` · aprox. ${l.links} eslabones` : ` · aprox. ${Math.round(l.length)} mm`}`, detail: `Pasa por ${c.Stops.map(s => node(a, s.NodeId)?.Mark ?? '?').join(' – ')}`, extra: '' }; });
  return [['PIEZAS · MARCAS DEL PLANO', parts], ['CADENAS', chains]].filter(([, r]) => r.length);
}
const tall = r => r.extra ? 34 : 24;
/** Llena una columna con lo pendiente; lo que no cabe se queda en la cola. */
function column(pen, queue, x, top, width, bottom) {
  let y = top; while (queue.length) {
    const [title, rows] = queue[0]; if (y + 27 + tall(rows[0]) > bottom) return; const now = []; let h = 22; while (rows.length && y + h + tall(rows[0]) + 5 <= bottom) { h += tall(rows[0]); now.push(rows.shift()); } h += 5; panel(pen, x, y, width, h, title); let ry = y + 22;
    for (const r of now) { const cy = ry + tall(r) / 2; if (r.mark) { disc(pen, x + 14, cy, 7.5, { stroke: TEXT, w: .8 }); const s = String(r.mark); pen.text(s, x + 14 - measure(s, 8, true) / 2, cy + 2.9, 8, { bold: true }); } else rect(pen, x + 6.5, cy - 1.5, 15, 3, { stroke: null, fill: r.ink });
      pen.text(cut(r.title, 8, width - 36, true), x + 29, ry + 9, 8, { bold: true, color: DARK }); pen.text(cut(r.detail, 6.8, width - 36), x + 29, ry + 18.5, 6.8, { color: GRAY }); if (r.extra) pen.text(cut(r.extra, 6.8, width - 36, true), x + 29, ry + 28.5, 6.8, { bold: true, color: '#16609a' }); ry += tall(r); }
    y += h + 9; if (rows.length) return; queue.shift();
  }
}
/** photo: { el, url, jpg, w, h, aspect } con la parte visible ya recortada, o null. */
function compose(Pen, a, resolve, photo, withMotion) {
  const motion = withMotion ? solve(a, resolve) : null, queue = rowsOf(a, resolve, motion), pen = new Pen(), pages = [pen], U = .725, area = { x: 21, y: 44, w: 581, h: 473 }, shown = photo && a.Photo; head(pen);
  panel(pen, area.x, area.y, area.w, area.h, `CONJUNTO DE PIÑONES${shown ? ' · SOBRE FOTO DE LA MÁQUINA' : ''}`); const inside = [area.x + 7, area.y + 24, area.w - 14, area.h - 31], box = shown && photoBox(shown, photo.aspect);
  let scale, v; for (scale of SCALES) { const z = 842 / 297 / scale, e = extent(a, resolve, box, z, U); v = { z, x: inside[0] + inside[2] / 2 - (e[0] + e[2]) / 2, y: inside[1] + inside[3] / 2 - (e[1] + e[3]) / 2 }; if (e[2] - e[0] <= inside[2] && e[3] - e[1] <= inside[3]) break; }
  pen.group(() => { if (shown) pen.group(() => pen.image(photo, box.x * v.z + v.x, box.y * v.z + v.y, box.w * v.z, box.h * v.z), { alpha: shown.Opacity }); drawSet(pen, a, resolve, v, { u: U, motion, photo: !!shown }); }, { clip: inside });
  column(pen, queue, 611, 44, 210, 517); rect(pen, 21, 526, 800, 53, { ...EDGE, fill: '#ffffff' }); for (const x of [345, 645]) line(pen, x, 526, x, 579, EDGE);
  pen.text(cut(`${a.Code} · ${a.Name || 'Sin nombre'}`, 11, 308, true), 29, 542, 11, { bold: true, color: DARK }); pen.text(cut(`Máquina: ${a.Machine || '—'}`, 7.5, 308), 29, 557, 7.5, { color: GRAY }); pen.text(`Fecha del plano: ${new Date().toLocaleDateString('es-ES', { day: '2-digit', month: '2-digit', year: 'numeric' })}`, 29, 569, 7.5, { color: GRAY });
  pen.text('Observaciones', 353, 538, 6.5, { bold: true }); const notes = wrap(a.Notes || '—', 284, 7); notes.slice(0, 3).forEach((s, i) => pen.text(i === 2 && notes.length > 3 ? cut(s + ' …', 7, 284) : s, 353, 549 + i * 10, 7, { color: DARK }));
  pen.text(`Escala 1:${fmt(scale)} en A4`, 653, 541, 8.5, { bold: true, color: DARK }); pen.text('Medidas en mm · croquis orientativo', 653, 555, 6.8, { color: GRAY }); pen.text('La cara delantera es la que se ve.', 653, 566, 6.8, { color: GRAY });
  while (queue.length) { const p = new Pen(); pages.push(p); head(p); p.text(cut(`${a.Code} · ${a.Name || 'Sin nombre'} · continuación de la lista`, 10, 780, true), 22, 54, 10, { bold: true }); for (let i = 0; i < 3; i++) column(p, queue, 21 + i * 270, 66, 260, 576); }
  return pages;
}
export const preview = (...q) => compose(SvgPen, ...q).map((pen, i) => pen.svg(842, 595, `role="img" aria-label="Hoja ${i + 1} del conjunto"`)).join('');
export const pdf = (a, ...q) => build(compose(PdfPen, a, ...q), { title: a.Name || a.Code });

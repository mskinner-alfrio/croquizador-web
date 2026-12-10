// Plano A4 apaisado: PDF vectorial escrito a mano, sin bibliotecas. Lleva la pieza dentro (document.json), como en Windows y Android.
import { SvgPen, line, rect, frame, drawView, dimensions, measure, TEXT, family } from './draw.js';
import { isCrown, outer, fmt, sign, VERSION } from './model.js';

// Juego de caracteres de las fuentes básicas de PDF; □ no existe en ellas y se dibuja.
const win = s => { const extra = { '–': 0x96, '—': 0x97, '’': 0x92, '“': 0x93, '”': 0x94, '…': 0x85, '€': 0x80 }; return [...s].map(c => { const n = extra[c] ?? c.codePointAt(0); return n < 256 ? n : 63; }); };
const rgb = hex => [1, 3, 5].map(i => (parseInt(hex.slice(i, i + 2), 16) / 255).toFixed(3)).join(' ');
class PdfPen {
  out = [];
  path(segs, { stroke = '#000000', w = .6, dash, fill } = {}) {
    const n = v => v.toFixed(3), body = segs.map(s => s[0] === 'Z' ? 'h' : s[0] === 'C' ? s.slice(1).map(n).join(' ') + ' c' : `${n(s[1])} ${n(s[2])} ${s[0] === 'M' ? 'm' : 'l'}`).join('\n');
    this.out.push(`${fill ? rgb(fill) + ' rg ' : ''}${stroke ? rgb(stroke) + ' RG ' : ''}${w} w [${dash ? dash.join(' ') : ''}] 0 d\n${body}\n${fill && stroke ? 'B*' : fill ? 'f*' : 'S'}`);
  }
  text(s, x, y, size = 8, { bold, color = TEXT } = {}) {
    for (const part of s.split(/(□)/)) {
      if (part === '□') { const a = size * .55; rect(this, x + size * .08, y - a, a, a, { stroke: color, w: size * .07 }); }
      else if (part) this.out.push(`BT /${bold ? 'B' : 'F'} ${size} Tf ${rgb(color)} rg 1 0 0 -1 ${x.toFixed(3)} ${y.toFixed(3)} Tm <${win(part).map(b => b.toString(16).padStart(2, '0')).join('')}> Tj ET`);
      x += measure(part, size, bold);
    }
  }
}
const wrap = (s, width, size) => { const rows = []; let row = ''; for (const w of s.replace(/\s+/g, ' ').split(' ')) { const next = row ? row + ' ' + w : w; if (measure(next, size) > width && row) { rows.push(row); row = w; } else row = next; } rows.push(row); return rows; };

function compose(pen, p, views) {
  rect(pen, 9, 9, 824, 577, { stroke: TEXT, w: .55 }); rect(pen, 9, 9, 824, 27, { stroke: null, fill: TEXT });
  pen.text('CROQUIZADOR DE EJES Y PIÑONES', 19, 27, 12, { bold: true, color: '#ffffff' });
  const by = `Web ${VERSION}  ·  Creado por Kolopenco`; pen.text(by, 823 - measure(by, 8), 26, 8, { color: '#ffffff' });
  const cells = [['side', 'VISTA LATERAL', 16, 44], ['left', 'VISTA FRONTAL IZQUIERDA', 428, 44], ['iso', 'VISTA ISOMÉTRICA', 16, 247], ['right', 'VISTA FRONTAL DERECHA', 428, 247]];
  for (const [view, title, x, y] of cells) {
    const c = { x, y, w: 398, h: 198 }; rect(pen, x, y, c.w, c.h, { stroke: '#afc8da', w: .55 }); rect(pen, x, y, c.w, 17, { stroke: null, fill: '#eef5fa' }); pen.text(title, x + 7, y + 12, 7.6, { bold: true });
    const t = view === 'iso' ? { x: x + 36, y: y + 30, w: c.w - 72, h: c.h - 44 } : view === 'side' ? { x: x + 85, y: y + 66, w: c.w - 170, h: c.h - 110 } : { x: x + 73, y: y + 45, w: c.w - 146, h: c.h - 78 };
    const f = frame(p, view, views[view].box, t); if (view !== 'iso') dimensions(pen, p, view, f, c); drawView(pen, p, view, views[view], f);
  }
  rect(pen, 16, 454, 810, 125, { stroke: '#afc8da', w: .55 }); line(pen, 395, 454, 395, 579, { stroke: '#afc8da', w: .55 });
  pen.text((p.Name || 'Piñón sin nombre').slice(0, 60), 24, 471, 11, { bold: true }); let y = 487;
  for (const [k, v] of [['Código', p.Code], ['Máquina', p.Machine], ['Posición', p.Position], ['Material', p.Material], ['Observaciones', p.Notes]]) for (const row of wrap(`${k}: ${v || '—'}`, 360, 7.5).slice(0, k === 'Observaciones' ? 3 : 1)) { pen.text(row, 24, y, 7.5); y += 11; }
  const rows = Math.max(6, Math.ceil(p.Elements.length / 2)), step = 78 / rows; let nth = 0;
  pen.text('Elementos de la pieza · de izquierda a derecha', 405, 471, 8, { bold: true });
  p.Elements.forEach((e, i) => pen.text(isCrown(e) ? `C${++nth} · ${family(e)} · Z${e.Teeth} · Ø ext. ${fmt(outer(e))} × ${fmt(e.Width)}` : `Cuerpo · ${sign(e)}${fmt(e.Diameter)} × ${fmt(e.Length)}`, 405 + (i >= rows ? 208 : 0), 487 + (i % rows) * step, Math.min(8, step)));
  pen.text(`Fecha de creación del plano: ${new Date().toLocaleDateString('es-ES', { day: '2-digit', month: '2-digit', year: 'numeric' })}`, 405, 572, 7);
  const warn = 'Versión de prueba: comprobar medidas antes de fabricar'; pen.text(warn, 818 - measure(warn, 7), 572, 7);
}
export const preview = (p, views) => { const pen = new SvgPen(); compose(pen, p, views); return pen.svg(842, 595, 'role="img" aria-label="Plano de la pieza"'); };

export function pdf(p, views) {
  const pen = new PdfPen(); compose(pen, p, views);
  const enc = new TextEncoder(), chunks = [], at = []; let size = 0;
  const put = b => { if (typeof b === 'string') b = Uint8Array.from(b, c => c.charCodeAt(0)); chunks.push(b); size += b.length; };
  const obj = (n, s, data) => { at[n] = size; put(`${n} 0 obj\n${s}\n`); if (data) { put('stream\n'); put(data); put('\nendstream\n'); } put('endobj\n'); };
  const utf16 = s => '<FEFF' + [...s].flatMap(c => [...Array(c.length)].map((_, i) => c.charCodeAt(i).toString(16).padStart(4, '0'))).join('') + '>';
  const page = enc.encode(`1 0 0 -1 0 595 cm\n${pen.out.join('\n')}`), json = enc.encode(JSON.stringify(p, null, 2));
  put('%PDF-1.7\n%\xE2\xE3\xCF\xD3\n');
  obj(1, '<</Type/Catalog/Pages 2 0 R/Names<</EmbeddedFiles<</Names[(document.json) 7 0 R]>>>>>>');
  obj(2, '<</Type/Pages/Kids[3 0 R]/Count 1>>');
  obj(3, '<</Type/Page/Parent 2 0 R/MediaBox[0 0 842 595]/Contents 4 0 R/Resources<</Font<</F 5 0 R/B 6 0 R>>>>>>');
  obj(4, `<</Length ${page.length}>>`, page);
  for (const [n, name] of [[5, 'Helvetica'], [6, 'Helvetica-Bold']]) obj(n, `<</Type/Font/Subtype/Type1/BaseFont/${name}/Encoding/WinAnsiEncoding>>`);
  obj(7, '<</Type/Filespec/F(document.json)/UF(document.json)/EF<</F 8 0 R/UF 8 0 R>>>>');
  obj(8, `<</Type/EmbeddedFile/Subtype/application#2Fjson/Params<</Size ${json.length}>>/Length ${json.length}>>`, json);
  obj(9, `<</Title ${utf16(p.Name || p.Code)}/Author(Kolopenco)>>`);
  const start = size; put(`xref\n0 10\n0000000000 65535 f \n${[1, 2, 3, 4, 5, 6, 7, 8, 9].map(n => String(at[n]).padStart(10, '0') + ' 00000 n \n').join('')}trailer\n<</Size 10/Root 1 0 R/Info 9 0 R>>\nstartxref\n${start}\n%%EOF\n`);
  return new Blob(chunks, { type: 'application/pdf' });
}

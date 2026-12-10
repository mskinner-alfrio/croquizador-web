// PDF vectorial escrito a mano, sin bibliotecas: varias hojas, transparencias, fotos JPG y archivos adjuntos.
import { rect, measure, TEXT } from './draw.js';

// Juego de caracteres de las fuentes básicas de PDF; □ no existe en ellas y se dibuja.
const extra = { '–': 0x96, '—': 0x97, '’': 0x92, '‘': 0x91, '“': 0x93, '”': 0x94, '…': 0x85, '€': 0x80, '•': 0x95 }, swap = { '→': '–', '≈': '~', '≈×': '~×' };
const win = s => [...s].map(c => { const n = extra[c] ?? (swap[c] || c).codePointAt(0); return n < 256 ? n : 63; });
const rgb = hex => [1, 3, 5].map(i => (parseInt(hex.slice(i, i + 2), 16) / 255).toFixed(3)).join(' '), n3 = v => v.toFixed(3);
export class PdfPen {
  out = []; alphas = new Set(); images = [];
  path(segs, { stroke = '#000000', w = .6, dash, fill } = {}) {
    const body = segs.map(s => s[0] === 'Z' ? 'h' : s[0] === 'C' ? s.slice(1).map(n3).join(' ') + ' c' : `${n3(s[1])} ${n3(s[2])} ${s[0] === 'M' ? 'm' : 'l'}`).join('\n');
    this.out.push(`${fill ? rgb(fill) + ' rg ' : ''}${stroke ? rgb(stroke) + ' RG ' : ''}${w.toFixed(4)} w 1 j [${dash ? dash.map(n3).join(' ') : ''}] 0 d\n${body}\n${fill && stroke ? 'B*' : fill ? 'f*' : 'S'}`);
  }
  text(s, x, y, size = 8, { bold, color = TEXT, halo } = {}) {
    for (const part of String(s).split(/(□)/)) {
      if (part === '□') { const a = size * .55; rect(this, x + size * .08, y - a, a, a, { stroke: color, w: size * .07 }); }
      else if (part) { const put = mode => `BT ${mode} /${bold ? 'B' : 'F'} ${n3(size)} Tf 1 0 0 -1 ${n3(x)} ${n3(y)} Tm <${win(part).map(b => b.toString(16).padStart(2, '0')).join('')}> Tj ET`; if (halo) this.out.push(`1 1 1 RG ${n3(halo)} w 1 j [] 0 d ${put('1 Tr')}`); this.out.push(`${rgb(color)} rg ${put('0 Tr')}`); }
      x += measure(part, size, bold);
    }
  }
  group(f, { alpha = 1, clip } = {}) { this.out.push('q'); if (clip) this.out.push(`${clip.map(n3).join(' ')} re W n`); if (alpha < 1) { const a = Math.round(alpha * 100); this.alphas.add(a); this.out.push(`/A${a} gs`); } f(); this.out.push('Q'); }
  image(img, x, y, w, h) { let i = this.images.indexOf(img); if (i < 0) i = this.images.push(img) - 1; this.out.push(`q ${n3(w)} 0 0 ${n3(-h)} ${n3(x)} ${n3(y + h)} cm /I${i} Do Q`); }
}
/** pages: lápices ya dibujados, en puntos de A4 apaisado con la Y hacia abajo. attach: [nombre, tipo, bytes]. */
export function build(pages, { title, attach }) {
  const enc = new TextEncoder(), chunks = [], at = []; let size = 0, count = 2;
  const put = b => { if (typeof b === 'string') b = Uint8Array.from(b, c => c.charCodeAt(0)); chunks.push(b); size += b.length; }, next = () => ++count;
  const obj = (n, s, data) => { at[n] = size; put(`${n} 0 obj\n${s}\n`); if (data) { put('stream\n'); put(data); put('\nendstream\n'); } put('endobj\n'); return n; };
  const utf16 = s => '<FEFF' + [...Array(s.length)].map((_, i) => s.charCodeAt(i).toString(16).padStart(4, '0')).join('') + '>';
  put('%PDF-1.7\n%\xE2\xE3\xCF\xD3\n');
  const [f, b] = ['Helvetica', 'Helvetica-Bold'].map(name => obj(next(), `<</Type/Font/Subtype/Type1/BaseFont/${name}/Encoding/WinAnsiEncoding>>`)), images = new Map();
  const kids = pages.map(pen => {
    for (const i of pen.images) if (!images.has(i)) images.set(i, obj(next(), `<</Type/XObject/Subtype/Image/Width ${i.w}/Height ${i.h}/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length ${i.jpg.length}>>`, i.jpg));
    const body = enc.encode(`1 0 0 -1 0 595 cm\n${pen.out.join('\n')}`), content = obj(next(), `<</Length ${body.length}>>`, body);
    return obj(next(), `<</Type/Page/Parent 2 0 R/MediaBox[0 0 842 595]/Contents ${content} 0 R/Resources<</Font<</F ${f} 0 R/B ${b} 0 R>>/ExtGState<<${[...pen.alphas].map(a => `/A${a}<</ca ${a / 100}/CA ${a / 100}>>`).join('')}>>/XObject<<${pen.images.map((i, n) => `/I${n} ${images.get(i)} 0 R`).join('')}>>>>>>`);
  });
  let names = ''; if (attach) { const [name, type, data] = attach, file = obj(next(), `<</Type/EmbeddedFile/Subtype/${type.replace('/', '#2F')}/Params<</Size ${data.length}>>/Length ${data.length}>>`, data), spec = obj(next(), `<</Type/Filespec/F(${name})/UF(${name})/EF<</F ${file} 0 R/UF ${file} 0 R>>>>`); names = `/Names<</EmbeddedFiles<</Names[(${name}) ${spec} 0 R]>>>>`; }
  const info = obj(next(), `<</Title ${utf16(title)}/Author(Kolopenco)>>`); obj(1, `<</Type/Catalog/Pages 2 0 R${names}>>`); obj(2, `<</Type/Pages/Kids[${kids.map(k => `${k} 0 R`).join(' ')}]/Count ${kids.length}>>`);
  const start = size; put(`xref\n0 ${count + 1}\n0000000000 65535 f \n${[...Array(count)].map((_, i) => String(at[i + 1]).padStart(10, '0') + ' 00000 n \n').join('')}trailer\n<</Size ${count + 1}/Root 1 0 R/Info ${info} 0 R>>\nstartxref\n${start}\n%%EOF\n`);
  return new Blob(chunks, { type: 'application/pdf' });
}

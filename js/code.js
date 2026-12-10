// Código de recuperación CEP1…CEP5: el mismo texto que leen y escriben Windows y Android (GeometryCode.kt y PartWireCodec.kt).
import { create, body, crown } from './model.js';
import { RADIAL } from './machining.js';

const ABC = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567', MAX = 16000;
export const hex = b => [...new Uint8Array(b)].map(n => n.toString(16).padStart(2, '0')).join('');
export const sha = async b => hex(await crypto.subtle.digest('SHA-256', b));
export async function squeeze(bytes, format, max = 64 * 1024 * 1024) { // comprime o descomprime con lo que trae el navegador
  const S = format.startsWith('-') ? DecompressionStream : CompressionStream, r = new Blob([bytes]).stream().pipeThrough(new S(format.replace(/^-/, ''))).getReader(), parts = []; let size = 0;
  for (;;) { const { done, value } = await r.read(); if (done) break; size += value.length; if (size > max) { r.cancel(); throw Error('Contenido demasiado grande'); } parts.push(value); }
  const out = new Uint8Array(size); let at = 0; for (const p of parts) { out.set(p, at); at += p.length; } return out;
}
const to32 = bytes => { let bits = 0, n = 0, s = ''; for (const b of bytes) { bits = (bits << 8 | b) & 0xffff; n += 8; while (n >= 5) { n -= 5; s += ABC[bits >> n & 31]; } } return n ? s + ABC[bits << 5 - n & 31] : s; };
const from32 = s => { const out = []; let bits = 0, n = 0; for (const c of s) { bits = (bits << 5 | ABC.indexOf(c)) & 0xffff; n += 5; if (n >= 8) { n -= 8; out.push(bits >> n & 255); } } return Uint8Array.from(out); };
const flag = b => b ? 1 : 0, num = v => Number(v) || 0;

export async function encode(p) {
  const of = k => p[k] || [], at = o => p.Elements.findIndex(e => e.Id === o.ElementId), holes = of('ExtraHoles');
  const v = of('Edges').length || of('Grooves').length || holes.some(h => h.ThroughWholePart || h.ThreadPitch > 0 || h.ThreadLength > 0 || h.ThreadLeftHand) ? 5 : holes.some(h => h.Direction === RADIAL) ? 4
    : p.Elements.some(e => e.ExternalThread && e.ThreadLeftHand) ? 3 : p.Elements.some(e => e.FlatEnabled || e.ExternalThread) ? 2 : 1;
  const es = p.Elements.map(e => e.Type === 'body' ? [0, flag(e.Section === 'square'), e.Diameter, e.Length, num(e.AxialBoreDiameter), ...(v >= 2 ? [flag(e.FlatEnabled), e.FlatEnabled ? num(e.FlatRemaining) : 0, e.FlatEnabled ? num(e.FlatAngle) : 0, flag(e.ExternalThread), e.ExternalThread ? num(e.ThreadPitch) : 0, e.ExternalThread ? e.ThreadKind : ''] : []), ...(v >= 3 ? [flag(e.ExternalThread && e.ThreadLeftHand)] : [])]
    : e.Family === 'gear' ? [1, e.Module, e.Teeth, e.Width, num(e.OuterDiameter)] : e.Family === 'mesh' ? [2, e.Pitch, num(e.MeshWire), num(e.MeshPitchDiameter), e.Teeth, e.Width, num(e.OuterDiameter)] : [3, e.ChainCode, e.Pitch, e.RollerDiameter, e.Rows || 1, e.Teeth, e.Width, num(e.OuterDiameter)]);
  const row = [v, flag(p.DocumentType === 'shaft'), num(p.Bore), flag(p.ShaftSingleBore !== false), flag(p.Keyway), flag(p.ShaftInternalKeyway), num(p.KeyWidth), num(p.KeyDepth), es,
    of('SetScrews').map(s => [at(s), s.Thread, num(s.Angle), num(s.LocalAxial)]),
    holes.map(h => [at(h), h.Kind, String(h.Size), h.Direction, num(h.Depth), num(h.LocalAxial), num(h.Angle), num(h.Radius), h.Side || 'Ambos', ...(v === 5 ? [flag(h.ThroughWholePart), num(h.ThreadPitch), h.ThreadKind || 'Paso normal', flag(h.ThreadLeftHand), num(h.ThreadLength)] : [])]),
    of('Recesses').map(r => [r.Side, r.EntranceDiameter, r.BottomDiameter, r.Depth]), of('ShaftKeyways').map(k => [at(k), k.Width, k.Depth, k.Length, num(k.LocalAxial), num(k.Angle)]),
    ...(v === 5 ? [of('Edges').map(e => [at(e), e.Side, e.Target, e.Kind, e.Size]), of('Grooves').map(g => [at(g), g.Target, g.LocalAxial, g.Width, g.Depth])] : [])];
  const z = await squeeze(new TextEncoder().encode(JSON.stringify(row)), 'deflate'), code = `CEP${v}-${to32(z)}-${(await sha(z)).slice(0, 8).toUpperCase()}`;
  if (code.length > MAX) throw Error('La pieza es demasiado grande para un código'); return code;
}

const wrong = s => { throw Error(s); };
export async function decode(text, number) {
  const code = text.replace(/\s/g, '').toUpperCase(), m = code.length <= MAX && /^CEP([1-5])-([A-Z2-7]+)-([0-9A-F]{8})$/.exec(code); if (!m) wrong('El código está incompleto o no es de Croquizador.');
  const z = from32(m[2]); if ((await sha(z)).slice(0, 8).toUpperCase() !== m[3]) wrong('El código está dañado: falta o sobra algún carácter.');
  let a; try { a = JSON.parse(new TextDecoder().decode(await squeeze(z, '-deflate', 65536))); } catch { wrong('El código está dañado.'); }
  const v = a[0], size = v === 5 ? 15 : 13; if (v !== Number(m[1]) || !Array.isArray(a) || a.length !== size) wrong('El código es de una versión que esta aplicación no conoce.');
  const good = x => typeof x === 'string' ? x.length <= 32 : typeof x === 'number' && Number.isFinite(x) && Math.abs(x) <= 1e5; // nada raro entra en el catálogo
  const scan = x => Array.isArray(x) ? x.length <= 256 && x.every(scan) : good(x); if (!scan(a) || !Array.isArray(a[8]) || !a[8].length || a[8].length > 128) wrong('El código no contiene una pieza válida.');
  const p = create(a[1] === 1 ? 'shaft' : 'sprocket', number); Object.assign(p, { Bore: a[2], ShaftSingleBore: a[3] === 1, Keyway: a[4] === 1, ShaftInternalKeyway: a[5] === 1, KeyWidth: a[6], KeyDepth: a[7] });
  const put = (o, keys, r, from = 1) => { keys.forEach((k, i) => { o[k] = r[from + i]; }); return o; };
  p.Elements = a[8].map(r => {
    if (r[0] === 0) { const e = put(body(), ['Diameter', 'Length', 'AxialBoreDiameter'], r, 2); e.Section = r[1] === 1 ? 'square' : 'round'; if (v >= 2) { put(e, ['FlatRemaining', 'FlatAngle'], r, 6); e.FlatEnabled = r[5] === 1; e.ExternalThread = r[8] === 1; e.ThreadPitch = r[9]; e.ThreadKind = r[10]; } if (v >= 3) e.ThreadLeftHand = r[11] === 1; return e; }
    const e = crown(), keys = { 1: ['Module', 'Teeth', 'Width', 'OuterDiameter'], 2: ['Pitch', 'MeshWire', 'MeshPitchDiameter', 'Teeth', 'Width', 'OuterDiameter'], 3: ['ChainCode', 'Pitch', 'RollerDiameter', 'Rows', 'Teeth', 'Width', 'OuterDiameter'] }[r[0]]; if (!keys) wrong('El código tiene un tipo de corona que esta aplicación no conoce.');
    e.Family = { 1: 'gear', 2: 'mesh', 3: 'chain' }[r[0]]; return put(e, keys, r);
  });
  const list = (key, i, keys) => { p[key] = a[i].map(r => { const e = p.Elements[r[0]]; if (!e) wrong('El código no contiene una pieza válida.'); return put({ ElementId: e.Id }, keys, r); }); };
  list('SetScrews', 9, ['Thread', 'Angle', 'LocalAxial']); list('ExtraHoles', 10, ['Kind', 'Size', 'Direction', 'Depth', 'LocalAxial', 'Angle', 'Radius', 'Side', ...(v === 5 ? ['ThroughWholePart', 'ThreadPitch', 'ThreadKind', 'ThreadLeftHand', 'ThreadLength'] : [])]);
  for (const h of p.ExtraHoles) for (const k of ['ThroughWholePart', 'ThreadLeftHand']) if (k in h) h[k] = h[k] === 1;
  p.Recesses = a[11].map(r => put({}, ['Side', 'EntranceDiameter', 'BottomDiameter', 'Depth'], r, 0)); list('ShaftKeyways', 12, ['Width', 'Depth', 'Length', 'LocalAxial', 'Angle']);
  if (v === 5) { list('Edges', 13, ['Side', 'Target', 'Kind', 'Size']); list('Grooves', 14, ['Target', 'LocalAxial', 'Width', 'Depth']); }
  return p;
}

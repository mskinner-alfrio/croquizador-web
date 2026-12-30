// Pieza paramétrica, con el mismo formato (esquema 7) que Windows y Android. Milímetros, eje X de izquierda a derecha.
import { validate as machining } from './machining.js';
export const VERSION = '0.9';
export const id = () => [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, '0')).join('');

export const chains = [['05B-1',8,5,2.8,1],['05B-2',8,5,8.3,2],['05B-3',8,5,13.9,3],['06B-1',9.525,6.35,5.3,1],['06B-2',9.525,6.35,15.4,2],['06B-3',9.525,6.35,25.5,3],
  ['08B-1',12.7,8.51,7.2,1],['08B-2',12.7,8.51,21,2],['08B-3',12.7,8.51,34.8,3],['10B-1',15.875,10.16,9.2,1],['10B-2',15.875,10.16,25.6,2],['10B-3',15.875,10.16,42.2,3],
  ['12B-1',19.05,12.07,11.1,1],['12B-2',19.05,12.07,30.3,2],['12B-3',19.05,12.07,49.8,3],['16B-1',25.4,15.88,16.2,1],['16B-2',25.4,15.88,47.7,2],['16B-3',25.4,15.88,79.6,3],
  ['20B-1',31.75,19.05,18.5,1],['20B-2',31.75,19.05,54.6,2],['20B-3',31.75,19.05,91,3]]
  .map(([code, pitch, roller, width, rows]) => ({ code, pitch, roller, width, rows }));

export const body = (d = 40, l = 20) => ({ Id: id(), Type: 'body', Family: 'chain', Label: 'Cuerpo', Section: 'round', Diameter: d, Length: l, AxialBoreDiameter: 0, FlatEnabled: false, ExternalThread: false });
/** Paso transversal de ISO 606 y ancho de la corona simple. Las mismas cuentas que ChainRows.cs, PartModel.kt y solid-engine.js. */
const STRANDS = { '05B': [5.64, 2.8], '06B': [10.24, 5.3], '08B': [13.92, 7.2], '10B': [16.59, 9.2], '12B': [19.46, 11.1], '16B': [31.88, 16.2], '20B': [36.45, 18.5] };
/** Filas de una corona doble o triple: ancho de cada una y distancia entre centros. Nulo si es simple. */
export function strands(e) {
  const n = e.Rows || 1, s = STRANDS[(e.ChainCode || '').split('-')[0]]; if (e.Type !== 'crown' || e.Family !== 'chain' || n < 2 || !s) return null;
  let width = e.Width - (n - 1) * s[0]; if (!(width > 0 && width < s[0])) width = s[1]; return { count: n, width, step: (e.Width - width) / (n - 1) };
}
export const crown = () => ({ Id: id(), Type: 'crown', Family: 'chain', Label: 'Corona', Section: 'round', Teeth: 20, Width: 7.2, Module: 2, ChainCode: '08B-1', Pitch: 12.7, RollerDiameter: 8.51, Rows: 1, OuterDiameter: 0 });
export const create = (type = 'sprocket', code = type === 'shaft' ? 'EM-0001' : 'PM-0001') => ({ SchemaVersion: 7, DocumentId: id(), DocumentType: type, Code: code, Name: '', Machine: '', Position: '', Notes: '', Bore: type === 'shaft' ? 0 : 25, ShaftSingleBore: true, ShaftInternalKeyway: false,
  Keyway: false, KeyWidth: 8, KeyDepth: 4, Tolerance: '', Material: '', Treatment: '', Hardness: '', Finish: '', PhotoPath: '',
  Elements: type === 'shaft' ? [body(35, 40), body(50, 60), body(30, 35)] : [body(45, 20), crown(), body(45, 10)], SetScrews: [], ExtraHoles: [], Recesses: [], ShaftKeyways: [], Edges: [], Grooves: [] });

export function applyChain(e, c) { Object.assign(e, { ChainCode: c.code, Pitch: c.pitch, RollerDiameter: c.roller, Width: c.width, Rows: c.rows, OuterDiameter: 0 }); }
// Bandas metálicas: paso, hilo, Ø exterior, dientes, Ø primitivo y eje.
export const meshes = [[4.24,.89,31.75,20,27.43,'1/2"'],[4.24,.89,50.8,34,46.99,'3/4"'],[4.24,1.27,50.8,34,46.99,'1"'],[5.64,.89,50.8,25,45.72,'3/4"'],[5.64,.89,76.2,39,71.12,'3/4"'],[5.64,1.27,76.2,39,71.12,'1"'],[6.35,1.27,31.75,13,27.43,'1/2"'],[6.35,1.27,50.8,22,44.96,'3/4"'],[6.35,1.27,76.2,35,71.12,'3/4"'],[6.35,1.27,76.2,35,71.12,'1"'],
  [7.26,1.27,31.75,12,27.43,'1/2"'],[7.26,1.27,31.75,12,27.43,'5/8"'],[7.26,1.27,31.75,12,27.43,'3/4"'],[7.26,1.27,50.8,20,45.72,'3/4"'],[7.26,1.57,50.8,20,45.72,'1"'],[7.26,1.57,76.2,29,68.58,'3/4"'],[7.26,1.57,76.2,29,68.58,'1"'],[12.7,1.83,41.4,8,32.51,'3/4"'],[12.7,1.83,50.8,11,44.96,'3/4"'],[12.7,1.83,76.2,17,68.58,'3/4"'],
  [12.7,2.34,76.2,17,68.58,'1"'],[12.7,2.34,107.95,24,97.28,'1"'],[20.32,2.34,76.2,10,65.53,'3/4"'],[20.32,2.34,107.95,15,99.31,'1"']].map(([pitch, wire, outside, teeth, primitive, shaft]) => ({ pitch, wire, outside, teeth, primitive, shaft, title: `${pitch} × ${wire} · Z${teeth} · Ø${outside} · ${shaft}` }));
export function applyMesh(e, index) { const m = meshes[index]; Object.assign(e, { MeshIndex: index, Pitch: m.pitch, MeshWire: m.wire, OuterDiameter: m.outside, Teeth: m.teeth, MeshPitchDiameter: m.primitive, MeshShaft: m.shaft, Rows: 1 }); }
export const isCrown = e => e.Type === 'crown';
export const isShaft = p => p.DocumentType === 'shaft';
export const bore = (p, e) => (isShaft(p) && p.ShaftSingleBore === false ? e.AxialBoreDiameter : p.Bore) || 0;
export const keyed = p => isShaft(p) ? !!p.ShaftInternalKeyway : !!p.Keyway;
export const length = e => isCrown(e) ? e.Width : e.Length;
export const total = p => p.Elements.reduce((a, e) => a + length(e), 0);
export function outer(e) {
  if (!isCrown(e)) return e.Diameter;
  if (e.OuterDiameter > 0) return e.OuterDiameter;
  if (e.Family === 'mesh') return (e.MeshPitchDiameter || 70) + 2 * Math.max(e.MeshWire || 0, 1);
  const z = Math.max(6, e.Teeth);
  return e.Family === 'gear' ? e.Module * (z + 2) : e.Pitch / Math.sin(Math.PI / z) + e.Pitch * (2.25 - 1.6 / z) / 2 - e.RollerDiameter;
}
/** Radio del fondo del diente (o del cuerpo): el material macizo que queda seguro. */
export const root = e => !isCrown(e) ? e.Diameter / 2 : e.Family === 'gear' ? e.Module * (e.Teeth - 2.5) / 2 : e.Family === 'mesh' ? (e.MeshPitchDiameter || 70) / 2 - Math.max(e.MeshWire || 0, 1) : e.Pitch / Math.sin(Math.PI / e.Teeth) / 2 - e.RollerDiameter / 2;
export const fmt = n => String(Number(n.toFixed(3)));
export const sign = e => !isCrown(e) && e.Section === 'square' ? '□' : 'Ø';
export const family = e => e.Family === 'gear' ? `Módulo ${fmt(e.Module)}` : e.Family === 'mesh' ? `Banda ${fmt(e.Pitch)} × ${fmt(e.MeshWire || 0)}` : `Cadena ${e.ChainCode}`;
export const title = e => isCrown(e) ? `${e.Family === 'gear' ? 'M' + fmt(e.Module) : e.Family === 'mesh' ? 'Banda' : e.ChainCode} · Z${e.Teeth} · ${fmt(e.Width)} mm` : `${sign(e)}${fmt(e.Diameter)} × ${fmt(e.Length)} mm`;
export const starts = p => { let at = 0; return p.Elements.map(e => { const from = at; at += length(e); return { e, from, to: at }; }); };

/** Una pieza con elementos de una versión futura se puede ver, pero no tocar. */
export const editable = p => p.Elements.every(e => e.Type === 'body' || e.Type === 'crown' && ['chain', 'gear', 'mesh'].includes(e.Family));

/** La esquina del chavetero interior sale del material seguro (en una corona, el fondo del diente). Igual que en Windows. */
export const keyOut = (p, e, hole, limit) => !isCrown(e) && e.Section === 'square' ? hole / 2 + p.KeyDepth >= e.Diameter / 2 : Math.hypot(p.KeyWidth / 2, hole / 2 + p.KeyDepth) >= limit;
/** Hasta la 0.6 la tabla daba 8,7 y 14,6 mm para la 05B doble y triple. La pieza guardada no se cambia sola: se avisa. */
export const oldWidth = e => isCrown(e) && e.Family === 'chain' && { '05B-2': 8.7, '05B-3': 14.6 }[e.ChainCode] === e.Width ? `Este ancho venía de una tabla equivocada. Para ${e.ChainCode} pon ${e.ChainCode === '05B-2' ? '8,3' : '13,9'} mm.` : '';
export function validate(p) {
  const shaft = isShaft(p); if (!editable(p)) return 'Geometría de una versión posterior: solo se puede ver.';
  if (!(p.Bore >= 0)) return 'Revisa el diámetro del agujero.';
  for (const e of p.Elements) {
    const name = isCrown(e) ? 'la corona' : shaft ? 'el tramo' : 'el cuerpo';
    if (!(length(e) > 0)) return `Revisa la longitud de ${name}.`;
    if (isCrown(e)) {
      if (shaft) return 'Un eje no puede llevar coronas.';
      if (!Number.isInteger(e.Teeth) || e.Teeth < 6 || e.Teeth > 120) return 'Dientes: un número entero de 6 a 120.';
      if (e.Family === 'gear' && !(e.Module > 0)) return 'Revisa el módulo.';
      if (!((e.OuterDiameter ?? 0) >= 0)) return 'Revisa el diámetro exterior.';
      if (outer(e) <= root(e) * 2 + .001) return 'El diámetro exterior no puede ser menor que el fondo del dentado.';
      if (e.Family === 'chain' && e.Rows > 1) { const one = chains.find(c => c.code === e.ChainCode.split('-')[0] + '-1'); if (one && e.Width <= one.width * e.Rows) return 'La corona es demasiado estrecha para sus hileras de cadena.'; }
    } else if (!(e.Diameter > 0)) return `Revisa el diámetro de ${name.replace('el ', 'un ')}.`;
    const b = bore(p, e); if (shaft && p.ShaftSingleBore === false && Number.isNaN(e.AxialBoreDiameter)) return 'Revisa el agujero del tramo.';
    if (b >= root(e) * 2 - .001) return `El agujero de Ø${fmt(b)} no cabe en ${name} ${title(e)}.`;
  }
  if (p.Keyway && !shaft) {
    if (!(p.Bore > 0)) return 'El chavetero necesita un agujero.';
    if (!(p.KeyWidth > 0 && p.KeyWidth < p.Bore && p.KeyDepth > 0)) return 'Revisa el ancho y la profundidad del chavetero.';
    if (p.Elements.some(e => keyOut(p, e, p.Bore, root(e)))) return 'El chavetero se sale del material. Reduce su profundidad.';
  }
  const bad = machining(p); return bad && (/[.]$/.test(bad) ? bad : bad + '.');
}

/** Contorno dentado en milímetros, con el mismo perfil que el sólido. */
export function teeth(e) {
  const z = e.Teeth, gear = e.Family === 'gear', ro = outer(e) / 2, mesh = e.Family === 'mesh', r0 = gear ? Math.max(.5, root(e)) : mesh ? Math.max(1, (e.MeshPitchDiameter || ro * 1.8) / 2 - (e.MeshWire || 0) * .7) : Math.max(1, root(e)), depth = ro - r0, pts = [];
  const smooth = t => t * t * (3 - 2 * t);
  for (let i = 0; i < z * 24; i++) {
    const u = (i % 24) / 24, q = Math.min(u, 1 - u);
    const f = gear ? (q < .2 ? .02 * smooth(q / .2) : q < .37 ? .02 + .96 * smooth((q - .2) / .17) : .98 + .02 * smooth((q - .37) / .13))
      : mesh ? (q < .28 ? 0 : q < .4 ? smooth((q - .28) / .12) : 1) : (q < .16 ? .035 * smooth(q / .16) : q < .39 ? .035 + .9 * smooth((q - .16) / .23) : .935 + .065 * smooth((q - .39) / .11));
    const r = r0 + depth * f - (gear || mesh ? 0 : .012 * depth * ((q - .5) / .11) ** 2), a = 2 * Math.PI * i / (z * 24);
    pts.push([Math.sin(a) * r, -Math.cos(a) * r]);
  }
  return pts;
}

// Pieza paramétrica, con el mismo formato (esquema 7) que Windows y Android. Milímetros, eje X de izquierda a derecha.
export const VERSION = '0.3';
export const id = () => [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, '0')).join('');

export const chains = [['05B-1',8,5,2.8,1],['05B-2',8,5,8.7,2],['05B-3',8,5,14.6,3],['06B-1',9.525,6.35,5.3,1],['06B-2',9.525,6.35,15.4,2],['06B-3',9.525,6.35,25.5,3],
  ['08B-1',12.7,8.51,7.2,1],['08B-2',12.7,8.51,21,2],['08B-3',12.7,8.51,34.8,3],['10B-1',15.875,10.16,9.2,1],['10B-2',15.875,10.16,25.6,2],['10B-3',15.875,10.16,42.2,3],
  ['12B-1',19.05,12.07,11.1,1],['16B-1',25.4,15.88,16.2,1],['20B-1',31.75,19.05,18.5,1]]
  .map(([code, pitch, roller, width, rows]) => ({ code, pitch, roller, width, rows }));

export const body = (d = 40, l = 20) => ({ Id: id(), Type: 'body', Family: 'chain', Label: 'Cuerpo', Section: 'round', Diameter: d, Length: l, AxialBoreDiameter: 0, FlatEnabled: false, ExternalThread: false });
export const crown = () => ({ Id: id(), Type: 'crown', Family: 'chain', Label: 'Corona', Section: 'round', Teeth: 20, Width: 7.2, Module: 2, ChainCode: '08B-1', Pitch: 12.7, RollerDiameter: 8.51, Rows: 1, OuterDiameter: 0 });
export const create = () => ({ SchemaVersion: 7, DocumentId: id(), DocumentType: 'sprocket', Code: 'PM-0001', Name: '', Machine: '', Position: '', Notes: '', Bore: 25, ShaftSingleBore: true, ShaftInternalKeyway: false,
  Keyway: false, KeyWidth: 8, KeyDepth: 4, Tolerance: '', Material: '', Treatment: '', Hardness: '', Finish: '', PhotoPath: '',
  Elements: [body(45, 20), crown(), body(45, 10)], SetScrews: [], ExtraHoles: [], Recesses: [], ShaftKeyways: [], Edges: [], Grooves: [] });

export function applyChain(e, c) { Object.assign(e, { ChainCode: c.code, Pitch: c.pitch, RollerDiameter: c.roller, Width: c.width, Rows: c.rows, OuterDiameter: 0 }); }
export const isCrown = e => e.Type === 'crown';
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
export const root = e => !isCrown(e) ? e.Diameter / 2 : e.Family === 'gear' ? e.Module * (e.Teeth - 2.5) / 2 : e.Pitch / Math.sin(Math.PI / e.Teeth) / 2 - e.RollerDiameter / 2;
export const fmt = n => String(Number(n.toFixed(3)));
export const sign = e => !isCrown(e) && e.Section === 'square' ? '□' : 'Ø';
export const family = e => e.Family === 'gear' ? `Módulo ${fmt(e.Module)}` : e.Family === 'mesh' ? 'Banda metálica' : `Cadena ${e.ChainCode}`;
export const title = e => isCrown(e) ? `${e.Family === 'gear' ? 'M' + fmt(e.Module) : e.Family === 'mesh' ? 'Banda' : e.ChainCode} · Z${e.Teeth} · ${fmt(e.Width)} mm` : `${sign(e)}${fmt(e.Diameter)} × ${fmt(e.Length)} mm`;
export const starts = p => { let at = 0; return p.Elements.map(e => { const from = at; at += length(e); return { e, from, to: at }; }); };

/** La web edita piñones con cuerpos, coronas, agujero y chavetero. Lo demás (ejes, mecanizados, bandas) se puede ver, pero no tocar. */
export const editable = p => p.DocumentType === 'sprocket' && p.ShaftSingleBore !== false && !p.ShaftInternalKeyway && ['SetScrews', 'ExtraHoles', 'Recesses', 'ShaftKeyways', 'Edges', 'Grooves'].every(k => !p[k]?.length)
  && p.Elements.every(e => isCrown(e) ? ['chain', 'gear'].includes(e.Family) : e.Type === 'body' && ['round', 'square', undefined].includes(e.Section) && !e.FlatEnabled && !e.ExternalThread);

export function validate(p) {

  const bore = p.Bore;
  if (!(bore >= 0)) return 'Revisa el diámetro del agujero.';
  for (const e of p.Elements) {
    const name = isCrown(e) ? 'la corona' : 'el cuerpo';
    if (!(length(e) > 0)) return `Revisa la longitud de ${name}.`;
    if (isCrown(e)) {
      if (!Number.isInteger(e.Teeth) || e.Teeth < 6 || e.Teeth > 120) return 'Dientes: un número entero de 6 a 120.';
      if (e.Family === 'gear' && !(e.Module > 0)) return 'Revisa el módulo.';
      if (!(e.OuterDiameter >= 0)) return 'Revisa el diámetro exterior.';
      if (outer(e) <= root(e) * 2 + .001) return 'El diámetro exterior no puede ser menor que el fondo del dentado.';
      if (e.Family === 'chain' && e.Rows > 1) { const one = chains.find(c => c.code === e.ChainCode.split('-')[0] + '-1'); if (one && e.Width <= one.width * e.Rows) return 'La corona es demasiado estrecha para sus hileras de cadena.'; }
    } else if (!(e.Diameter > 0)) return 'Revisa el diámetro del cuerpo.';
    if (bore >= root(e) * 2 - .001) return `El agujero de Ø${fmt(bore)} no cabe en ${name} ${title(e)}.`;
  }
  if (p.Keyway) {
    if (!(bore > 0)) return 'El chavetero necesita un agujero.';
    if (!(p.KeyWidth > 0 && p.KeyWidth < bore && p.KeyDepth > 0)) return 'Revisa el ancho y la profundidad del chavetero.';
    if (p.Elements.some(e => bore / 2 + p.KeyDepth >= root(e))) return 'El chavetero se sale del material. Reduce su profundidad.';
  }
  return null;
}

/** Contorno dentado en milímetros, con el mismo perfil que el sólido. */
export function teeth(e) {
  const z = e.Teeth, gear = e.Family === 'gear', ro = outer(e) / 2, r0 = gear ? Math.max(.5, root(e)) : Math.max(1, root(e)), depth = ro - r0, pts = [];
  const smooth = t => t * t * (3 - 2 * t);
  for (let i = 0; i < z * 24; i++) {
    const u = (i % 24) / 24, q = Math.min(u, 1 - u);
    const f = gear ? (q < .2 ? .02 * smooth(q / .2) : q < .37 ? .02 + .96 * smooth((q - .2) / .17) : .98 + .02 * smooth((q - .37) / .13))
      : (q < .16 ? .035 * smooth(q / .16) : q < .39 ? .035 + .9 * smooth((q - .16) / .23) : .935 + .065 * smooth((q - .39) / .11));
    const r = r0 + depth * f - (gear ? 0 : .012 * depth * ((q - .5) / .11) ** 2), a = 2 * Math.PI * i / (z * 24);
    pts.push([Math.sin(a) * r, -Math.cos(a) * r]);
  }
  return pts;
}

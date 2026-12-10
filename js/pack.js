// Archivo .cecatalogo: el mismo que Windows y Android (CatalogArchive.kt). Un ZIP con manifest.json, catalog.json y las fotos.
import { VERSION, editable } from './model.js';
import { sha, squeeze } from './code.js';
import { identity } from './store.js';
import { clean } from './assembly.js';

const PHOTO = /^[0-9a-f]{64}\.(jpg|jpeg|png|bmp)$/, text = new TextDecoder(), enc = new TextEncoder(), wrong = s => { throw Error(s); };
const table = [...Array(256)].map((_, n) => { for (let k = 0; k < 8; k++) n = n & 1 ? 0xedb88320 ^ n >>> 1 : n >>> 1; return n >>> 0; });
const crc = b => { let c = 0xffffffff; for (const x of b) c = table[(c ^ x) & 255] ^ c >>> 8; return (c ^ 0xffffffff) >>> 0; };

function zip(files) {
  const parts = [], central = []; let at = 0; const d = new Date(), time = d.getHours() << 11 | d.getMinutes() << 5 | d.getSeconds() >> 1, day = d.getFullYear() - 1980 << 9 | d.getMonth() + 1 << 5 | d.getDate();
  for (const { name, raw, packed } of files) {
    const n = enc.encode(name), head = (sign, extra) => { const v = new DataView(new ArrayBuffer(extra ? 46 : 30)); let i = 0; const w2 = x => { v.setUint16(i, x, true); i += 2; }, w4 = x => { v.setUint32(i, x, true); i += 4; };
      w4(sign); if (extra) w2(20); w2(20); w2(0x800); w2(packed ? 8 : 0); w2(time); w2(day); w4(crc(raw)); w4((packed || raw).length); w4(raw.length); w2(n.length); w2(0); if (extra) { w2(0); w2(0); w2(0); w4(0); w4(at); } return new Uint8Array(v.buffer); };
    central.push(head(0x02014b50, true), n); const local = head(0x04034b50, false); parts.push(local, n, packed || raw); at += local.length + n.length + (packed || raw).length;
  }
  const size = central.reduce((a, b) => a + b.length, 0), end = new DataView(new ArrayBuffer(22)); end.setUint32(0, 0x06054b50, true); end.setUint16(8, files.length, true); end.setUint16(10, files.length, true); end.setUint32(12, size, true); end.setUint32(16, at, true);
  return new Blob([...parts, ...central, new Uint8Array(end.buffer)], { type: 'application/octet-stream' });
}
async function unzip(b) {
  const v = new DataView(b.buffer, b.byteOffset, b.length); let e = b.length - 22; while (e >= 0 && v.getUint32(e, true) !== 0x06054b50) e--; if (e < 0) wrong('No es un archivo .cecatalogo, o está incompleto.');
  const files = new Map(); let at = v.getUint32(e + 16, true); const count = v.getUint16(e + 10, true); if (count > 10002) wrong('El archivo tiene demasiadas entradas.');
  for (let i = 0; i < count; i++) {
    if (v.getUint32(at, true) !== 0x02014b50) wrong('El archivo está dañado.'); const method = v.getUint16(at + 10, true), packed = v.getUint32(at + 20, true), size = v.getUint32(at + 24, true), n = v.getUint16(at + 28, true), from = v.getUint32(at + 42, true), name = text.decode(b.subarray(at + 46, at + 46 + n));
    if (files.has(name.toLowerCase()) || !(name === 'manifest.json' || name === 'catalog.json' || name.startsWith('photos/') && PHOTO.test(name.slice(7)))) wrong('El archivo contiene algo inesperado.'); if (size > 32 * 1024 * 1024) wrong('El archivo contiene algo demasiado grande.');
    const start = from + 30 + v.getUint16(from + 26, true) + v.getUint16(from + 28, true), data = b.subarray(start, start + packed); files.set(name.toLowerCase(), async () => { const out = method === 0 ? data : method === 8 ? await squeeze(data, '-deflate-raw', size) : wrong('El archivo usa una compresión desconocida.'); if (out.length !== size) wrong('El archivo está dañado.'); return out; });
    at += 46 + n + v.getUint16(at + 30, true) + v.getUint16(at + 32, true);
  }
  return files;
}
const refs = (docs, sets) => [...docs.map(d => [d.Code, d.PhotoPath]), ...sets.map(a => [a.Code, a.Photo?.Path])].filter(([, r]) => r);

export async function write(cat, sets, photo) {
  const now = new Date().toISOString(), counters = { P: 0, E: 0, PM: 0, EM: 0, ...cat.counters }, photos = {}, files = [];
  for (const [code, ref] of refs(cat.docs, sets)) { const name = ref.replace(/^photo:/, ''), b = PHOTO.test(name) && await photo(name); if (!b) wrong(`Falta la foto de ${code}. Ábrela y quítala o vuelve a ponerla.`); if (!photos[name]) { photos[name] = name.slice(0, 64); files.push({ name: `photos/${name}`, raw: b }); } }
  const catalog = enc.encode(JSON.stringify({ SchemaVersion: 7, Application: 'Croquizador de Ejes y Piñones', UpdatedUtc: now, LastSprocketNumber: counters.P, LastShaftNumber: counters.E, ReservedNumbers: counters, Documents: cat.docs, ...(sets.length ? { Assemblies: sets } : {}) }, null, 2));
  // Origin admite solo Windows o Android en las versiones ya entregadas: la web comparte formato con Android.
  const manifest = enc.encode(JSON.stringify({ Format: 'CEP-CATALOG', Version: 1, DocumentSchemaVersion: 7, Units: 'mm', Origin: 'Android', ExportedUtc: now, ApplicationVersion: `Web ${VERSION}`, CatalogSha256: await sha(catalog), ReservedNumbers: counters, Photos: photos }, null, 2));
  for (const [name, raw] of [['catalog.json', catalog], ['manifest.json', manifest]]) files.unshift({ name, raw, packed: await squeeze(raw, 'deflate-raw') });
  return zip(files);
}
/** Lee y comprueba el archivo entero antes de tocar nada. */
export async function read(bytes) {
  if (bytes.length > 512 * 1024 * 1024) wrong('El archivo es demasiado grande.'); const files = await unzip(bytes), json = async name => { const f = files.get(name) || wrong('El archivo está incompleto.'); const b = await f(); try { return [JSON.parse(text.decode(b)), b]; } catch { return wrong('El archivo está dañado.'); } };
  const [m] = await json('manifest.json'), [c, raw] = await json('catalog.json'); if (m.Format !== 'CEP-CATALOG' || m.Version !== 1 || m.DocumentSchemaVersion !== 7 || m.Units !== 'mm' || c.SchemaVersion !== 7) wrong('El archivo es de una versión que esta aplicación no conoce.');
  if (await sha(raw) !== m.CatalogSha256) wrong('El catálogo del archivo está dañado.');
  const docs = c.Documents || [], sets = (c.Assemblies || []).map(clean), photos = new Map(), twice = l => new Set(l).size !== l.length; if (docs.length > 10000 || sets.length > 2000) wrong('El archivo tiene demasiadas piezas.');
  for (const d of docs) check(d); for (const l of [docs, sets]) if (twice(l.map(d => identity(d.DocumentId))) || twice(l.map(d => d.Code.toLowerCase()))) wrong('El archivo tiene códigos repetidos.');
  for (const [name, hash] of Object.entries(m.Photos || {})) { const b = files.has('photos/' + name) && await files.get('photos/' + name)(); if (!b || !PHOTO.test(name) || hash !== name.slice(0, 64) || await sha(b) !== hash) wrong('Una fotografía del archivo está dañada.'); photos.set(name, b); }
  for (const [code, ref] of refs(docs, sets)) if (!ref.startsWith('photo:') || !photos.has(ref.slice(6))) wrong(`Falta la foto de ${code}.`);
  const counters = {}; for (const k of ['P', 'E', 'PM', 'EM']) { const n = m.ReservedNumbers?.[k] ?? 0; if (!Number.isInteger(n) || n < 0) wrong('La numeración del archivo no es válida.'); counters[k] = n; }
  return { docs, sets, photos, counters };
}
/** Estructura mínima de una pieza: lo mismo que exige PortableDocument. */
export function check(d) {
  const bad = !d || d.SchemaVersion !== 7 || !['sprocket', 'shaft'].includes(d.DocumentType) || !/^[0-9a-f]{32}$/.test(identity(d.DocumentId)) || !(d.DocumentType === 'shaft' ? /^(E|EM)-\d{4,9}$/i : /^(P|PM)-\d{4,9}$/i).test(d.Code) || !Array.isArray(d.Elements) || !d.Elements.length || d.Elements.length > 128;
  if (bad || editable(d) && d.Elements.some(e => !((e.Type === 'crown' ? e.Width : e.Length) > 0))) wrong(`La pieza ${d?.Code || ''} no es válida.`); const ids = new Set(d.Elements.map(e => e.Id));
  if (ids.size !== d.Elements.length || ['SetScrews', 'ExtraHoles', 'ShaftKeyways', 'Edges', 'Grooves'].some(k => (d[k] || []).some(o => !ids.has(o.ElementId)))) wrong(`La pieza ${d.Code} tiene mecanizados sin elemento.`);
}

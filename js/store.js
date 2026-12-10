// Catálogo de este navegador (IndexedDB). Las piezas se guardan tal como llegan: los campos que la web no conoce no se tocan.
import { id } from './model.js';
import { sha } from './code.js';
import { clean, nextCode as nextSet } from './assembly.js';

let base = null;
const open = () => base ||= new Promise((ok, no) => {
  const r = indexedDB.open('croquizador', 1);
  r.onupgradeneeded = () => r.result.createObjectStore('datos'); r.onsuccess = () => ok(r.result); r.onerror = () => { base = null; no(r.error); };
});
export async function get(key) { const db = await open(); return new Promise((ok, no) => { const r = db.transaction('datos').objectStore('datos').get(key); r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error); }); }
export async function put(key, value) { const db = await open(); return new Promise((ok, no) => { const t = db.transaction('datos', 'readwrite'); t.objectStore('datos').put(value, key); t.oncomplete = () => ok(); t.onerror = t.onabort = () => no(t.error || Error('El navegador no ha podido guardar')); }); }

/** Un cambio cada vez, también entre dos pestañas abiertas. */
const queues = {};
export const locked = (name, f) => navigator.locks ? navigator.locks.request(`croquizador-${name}`, f) : queues[name] = (queues[name] || Promise.resolve()).catch(() => {}).then(f);

export const identity = s => String(s).replace(/[{}-]/g, '').toLowerCase();
const empty = () => ({ docs: [], counters: { P: 0, E: 0, PM: 0, EM: 0 } });
export const load = async () => await get('catalogo') || empty();
const number = (code, prefix) => { const m = new RegExp(`^${prefix}-(\\d+)$`, 'i').exec(code); return m ? Number(m[1]) : 0; };
/** Siguiente número libre de los que se asignan en el móvil (PM y EM). Los ya usados no se repiten. */
export function nextCode(cat, type, taken = []) {
  const prefix = type === 'shaft' ? 'EM' : 'PM', n = Math.max(cat.counters[prefix] || 0, ...cat.docs.map(d => number(d.Code, prefix)), ...taken.map(c => number(c, prefix))) + 1;
  cat.counters[prefix] = n; return `${prefix}-${String(n).padStart(4, '0')}`;
}
export async function change(f) {
  return locked('catalogo', async () => {
    const cat = await load(), result = await f(cat); if (result === false) return false;
    for (const p of ['P', 'E', 'PM', 'EM']) cat.counters[p] = Math.max(cat.counters[p] || 0, ...cat.docs.map(d => number(d.Code, p)));
    await put('catalogo', cat); return result;
  });
}
const same = (a, b) => a.toLowerCase() === b.toLowerCase(), find = (cat, key) => cat.docs.findIndex(d => identity(d.DocumentId) === identity(key));
export const save = part => change(cat => {
  const doc = structuredClone(part), at = find(cat, doc.DocumentId), clash = cat.docs.some((d, i) => i !== at && same(d.Code, doc.Code));
  if (at >= 0 && cat.docs[at].UpdatedUtc !== doc.UpdatedUtc) throw Error('La pieza ha cambiado desde que la abriste. Duplícala para conservar lo que has hecho, o vuelve a abrirla desde el catálogo.');
  if (clash) { if (at >= 0) throw Error(`Ya existe otra pieza con el código ${doc.Code}.`); doc.Code = nextCode(cat, doc.DocumentType); }
  doc.UpdatedUtc = new Date().toISOString(); if (at >= 0) cat.docs[at] = doc; else cat.docs.push(doc); return structuredClone(doc);
});
export const remove = key => change(cat => { const at = find(cat, key); if (at < 0) return false; cat.docs.splice(at, 1); return true; });
export const duplicate = part => change(cat => { const doc = { ...structuredClone(part), DocumentId: id(), Code: nextCode(cat, part.DocumentType), UpdatedUtc: new Date().toISOString() }; cat.docs.push(doc); return structuredClone(doc); });
export const reserve = type => change(cat => nextCode(cat, type));

// ---- Conjuntos ----
export const loadSets = async () => (await get('conjuntos') || []).map(clean);
export const changeSets = f => locked('conjuntos', async () => { const all = await loadSets(), result = await f(all); if (result === false) return false; await put('conjuntos', Array.isArray(result) ? result : all); return result; });
export const reserveSet = async () => nextSet((await loadSets()).map(a => a.Code));
export async function saveSet(set) {
  let saved = null; await changeSets(all => {
    const at = find({ docs: all }, set.DocumentId), clash = all.some((a, i) => i !== at && same(a.Code, set.Code)); if (at >= 0 && all[at].UpdatedUtc !== set.UpdatedUtc) throw Error('El conjunto ha cambiado desde que lo abriste. Duplícalo para conservar lo que has hecho, o vuelve a abrirlo.');
    if (clash && at >= 0) throw Error(`Ya existe otro conjunto con el código ${set.Code}.`); saved = clean({ ...set, Code: clash ? nextSet(all.map(a => a.Code)) : set.Code, UpdatedUtc: new Date().toISOString() }); if (at >= 0) all[at] = saved; else all.push(saved);
  }); return structuredClone(saved);
}
export const removeSet = key => changeSets(all => { const at = find({ docs: all }, key); if (at < 0) return false; all.splice(at, 1); });

// ---- Fotos: se guardan enteras, con el nombre de su contenido, como en Windows y Android ----
export const PHOTO = /^[0-9a-f]{64}\.(jpg|jpeg|png|bmp)$/;
export const photo = name => get('foto:' + name);
export const addPhoto = async (name, bytes) => { if (!await photo(name)) await put('foto:' + name, bytes); };
const links = new Map();
/** Dirección para enseñar una foto guardada, o '' si no está en este dispositivo. */
export async function photoUrl(ref) { const name = String(ref || '').replace(/^photo:/, ''); if (!PHOTO.test(name)) return ''; if (!links.has(name)) { const b = await photo(name); if (!b) return ''; links.set(name, URL.createObjectURL(new Blob([b], { type: name.endsWith('png') ? 'image/png' : name.endsWith('bmp') ? 'image/bmp' : 'image/jpeg' }))); } return links.get(name); }
/** Guarda la foto elegida. Las que no son JPG, PNG o BMP (como las HEIC) se convierten a JPG. */
export async function keepPhoto(file) {
  if (file.size > 32 * 1024 * 1024) throw Error('La foto ocupa demasiado (máximo 32 MB).'); let ext = { 'image/jpeg': 'jpg', 'image/png': 'png', 'image/bmp': 'bmp' }[file.type], blob = file;
  const img = new Image(), url = URL.createObjectURL(file); img.src = url; try { await img.decode(); } catch { URL.revokeObjectURL(url); throw Error('No se puede abrir esa imagen. Elige una foto JPG o PNG.'); } URL.revokeObjectURL(url); const w = img.naturalWidth, h = img.naturalHeight;
  if (w * h > 40e6 || Math.max(w, h) > 20000 || !ext) { const k = Math.min(1, 4000 / Math.max(w, h)), c = document.createElement('canvas'); c.width = Math.round(w * k); c.height = Math.round(h * k); c.getContext('2d').drawImage(img, 0, 0, c.width, c.height); blob = await new Promise(ok => c.toBlob(ok, 'image/jpeg', .9)); ext = 'jpg'; }
  const bytes = new Uint8Array(await blob.arrayBuffer()), name = `${await sha(bytes)}.${ext}`; await addPhoto(name, bytes); return { ref: 'photo:' + name, aspect: h / w };
}
/** Retira las fotos que ya no usa nadie. keep: referencias que se están editando. */
export async function tidyPhotos(keep = []) {
  const cat = await load(), used = new Set([...cat.docs.map(d => d.PhotoPath), ...(await loadSets()).map(a => a.Photo?.Path), ...keep].filter(Boolean).map(r => r.replace(/^photo:/, ''))), db = await open();
  await new Promise((ok, no) => { const t = db.transaction('datos', 'readwrite'), s = t.objectStore('datos'), r = s.getAllKeys(); r.onsuccess = () => { for (const k of r.result) if (String(k).startsWith('foto:') && !used.has(k.slice(5))) s.delete(k); }; t.oncomplete = ok; t.onerror = () => no(t.error); });
}

// ---- Importar ----
const plainJson = v => JSON.stringify(v, (k, x) => x && typeof x === 'object' && !Array.isArray(x) ? Object.fromEntries(Object.keys(x).filter(i => x[i] !== null).sort().map(i => [i, x[i]])) : x);
export const importOne = doc => change(cat => { doc.Code = nextCode(cat, doc.DocumentType); doc.UpdatedUtc = new Date().toISOString(); cat.docs.push(doc); return structuredClone(doc); });
/** Añade un .cecatalogo ya comprobado. Nada se sustituye: lo que choca entra como copia con número nuevo, y los conjuntos siguen a sus piezas. */
export async function importPack(pack) {
  const placed = new Map(); let docs = 0, sets = 0, renamed = 0; for (const [name, bytes] of pack.photos) await addPhoto(name, bytes);
  await change(cat => {
    for (const k of Object.keys(pack.counters)) cat.counters[k] = Math.max(cat.counters[k] || 0, pack.counters[k]);
    for (const d of pack.docs) {
      const at = find(cat, d.DocumentId); let doc = d; if (at >= 0 && plainJson(cat.docs[at]) === plainJson(d)) { placed.set(identity(d.DocumentId), cat.docs[at]); continue; }
      if (at >= 0 || cat.docs.some(x => same(x.Code, d.Code))) { doc = { ...structuredClone(d), DocumentId: id(), Code: nextCode(cat, d.DocumentType, pack.docs.map(x => x.Code)), UpdatedUtc: new Date().toISOString() }; renamed++; }
      placed.set(identity(d.DocumentId), doc); cat.docs.push(doc); docs++;
    }
  });
  if (pack.sets.length) await changeSets(all => {
    const taken = [...all, ...pack.sets].map(a => a.Code), content = a => plainJson({ ...a, UpdatedUtc: '' });
    for (const raw of pack.sets) {
      let a = { ...raw, Nodes: raw.Nodes.map(n => { const p = n.Kind === 'part' && placed.get(identity(n.PartId)); return p ? { ...n, PartId: p.DocumentId, PartCode: p.Code } : n; }) }; const at = find({ docs: all }, a.DocumentId); if (at >= 0 && content(all[at]) === content(a)) continue;
      if (at >= 0 || all.some(x => same(x.Code, a.Code))) { a = { ...a, DocumentId: id(), Code: nextSet(taken) }; taken.push(a.Code); renamed++; } all.push({ ...a, UpdatedUtc: new Date().toISOString() }); sets++;
    }
  });
  return { docs, sets, renamed };
}

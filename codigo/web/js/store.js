// Catálogo de este navegador (IndexedDB). Las piezas se guardan tal como llegan: los campos que la web no conoce no se tocan.
import { id } from './model.js';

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

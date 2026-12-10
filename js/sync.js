// Sincronización de piezas con la carpeta de Google Drive: mismo formato y mismas reglas que Windows (DriveSync.cs) y Android
// (DriveSync.kt). Un archivo por pieza; los borrados viajan como marca. Conjuntos y fotos no se tocan: la web todavía no los edita.
import { id as newId } from './model.js';
import { identity, load, change, nextCode } from './store.js';

const DELETED = 'BORRADA', MARK = 'CroquizadorPiezaBorrada';
const order = v => Array.isArray(v) ? v.map(order) : v && typeof v === 'object' ? Object.fromEntries(Object.keys(v).filter(k => v[k] !== null).sort().map(k => [k, order(v[k])])) : v;
/** Huella que no depende del orden de los campos. Solo se compara con huellas de este mismo navegador. */
export async function fingerprint(doc) { const b = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(JSON.stringify(order(doc)))); return [...new Uint8Array(b)].map(n => n.toString(16).padStart(2, '0')).join(''); }
const time = s => { s = String(s || '').replace(/(\.\d{3})\d+/, '$1'); const t = Date.parse(/([zZ]|[+-]\d\d:?\d\d)$/.test(s) ? s : s + 'Z'); return Number.isNaN(t) ? 0 : t; };

/** Falla si el documento está dañado o es de una versión posterior: no se toca ni aquí ni en Drive. */
async function item(json) {
  if (!json || typeof json !== 'object' || !json.Code || !json.DocumentId || !['sprocket', 'shaft'].includes(json.DocumentType) || !Array.isArray(json.Elements) || !json.Elements.length) throw Error('Documento no válido');
  if ((json.SchemaVersion ?? 1) > 7) throw Error('Versión posterior'); if (json.SchemaVersion !== 7) json = { ...json, SchemaVersion: 7 };
  return { json, hash: await fingerprint(json), id: identity(json.DocumentId), code: json.Code, title: json.Name || 'Sin nombre', updated: time(json.UpdatedUtc) };
}
const alter = (it, fields) => item({ ...structuredClone(it.json), ...fields });

/** busy: identidades con cambios sin guardar; lo que las cambiaría espera a otra pasada. */
export async function sync(remote, state, busy = () => new Set()) {
  const report = { uploaded: 0, downloaded: 0, deletedHere: 0, deletedThere: 0, waiting: new Set(), unreadable: new Set(), notices: [] };
  for (let i = 0; i < 4; i++) if (!await pass(remote, state.pieces, report, busy)) break; // una pasada puede dejar trabajo para la siguiente
  state.lastSync = new Date().toISOString(); return report;
}
export const summary = r => [r.downloaded && `${r.downloaded} recibida(s)`, r.uploaded && `${r.uploaded} enviada(s)`, (r.deletedHere + r.deletedThere) && `${r.deletedHere + r.deletedThere} borrado(s)`, r.waiting.size && `${r.waiting.size} en espera`, r.unreadable.size && `${r.unreadable.size} sin poder leer`].filter(Boolean).join(', ') || 'sin cambios';

async function pass(remote, entries, report, busy) {
  const local = new Map(); for (const d of (await load()).docs) { const it = await item(d); local.set(it.id, it); }
  const there = new Map(); for (const f of await remote.list()) if (f.kind === 'pieza' && !there.has(identity(f.key))) there.set(identity(f.key), f);
  const pulls = [], copies = [], first = new Set(); let again = false;

  async function push(id, mine, hash, existing) {
    const entry = entries[id]; if (!mine && !existing) { delete entries[id]; return; }
    const code = mine?.code ?? entry?.code ?? '', body = mine ? mine.json : { [MARK]: true, DocumentId: id, Code: code, DeletedUtc: new Date().toISOString() };
    if (!existing && !entry) first.add(id);
    const file = await remote.upload(existing?.id, mine ? `${code}.json` : `${code} (borrada).json`, 'pieza', existing?.key ?? mine.json.DocumentId, JSON.stringify(body));
    entries[id] = { base: hash, md5: file.md5, code }; if (mine) report.uploaded++; else report.deletedThere++;
  }

  for (const id of new Set([...local.keys(), ...there.keys(), ...Object.keys(entries)])) {
    const entry = entries[id], b = entry?.base ?? null, mine = local.get(id), l = mine ? mine.hash : b === null ? null : DELETED, file = there.get(id);
    let r = null, theirs = null, md5 = null;
    if (file) {
      md5 = file.md5;
      if (entry && md5 && md5 === entry.md5) r = b;
      else {
        const text = await remote.download(file.id);
        try { const o = JSON.parse(text); if (MARK in o) r = DELETED; else { o.DocumentId = file.key; theirs = await item(o); r = theirs.hash; } } catch { report.unreadable.add(file.name.replace(/\.json$/, '')); continue; }
      }
    }
    if (l === r) { if (l === null) delete entries[id]; else entries[id] = { base: l, md5: md5 ?? entry?.md5, code: mine?.code ?? theirs?.code ?? entry?.code ?? '' }; continue; }
    // Remoto sin cambios (o desaparecido de la carpeta): manda lo de aquí.
    if (r === b || !file) { await push(id, mine, l, file); continue; }
    const pull = { id, expected: l, item: theirs, hash: r, md5 };
    if (l === b) { pulls.push(pull); continue; }
    // Cambiada en los dos lados.
    if (l === DELETED) { pulls.push(pull); report.notices.push(`${theirs.code} se borró aquí pero se modificó en otro dispositivo: se ha conservado la versión modificada.`); continue; }
    if (r === DELETED) { await push(id, mine, l, file); report.notices.push(`${mine.code} se borró en otro dispositivo pero se modificó aquí: se ha conservado la versión modificada.`); continue; }
    // Primera vez y guardada en el mismo instante: es la misma. No hay nada que duplicar.
    if (b === null && mine.updated === theirs.updated) { pulls.push(pull); continue; }
    const remoteNewer = theirs.updated >= mine.updated; if (remoteNewer && busy().has(id)) { report.waiting.add(id); continue; }
    const older = remoteNewer ? mine : theirs; if (remoteNewer) pulls.push(pull); else await push(id, mine, l, file);
    const when = new Date(older.updated).toLocaleString('es-ES', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }).replace(',', '');
    copies.push(await alter(older, { DocumentId: newId(), Name: `${older.title} (conflicto ${when})` }));
    report.notices.push(`${mine.code} se modificó aquí y en otro dispositivo. Se ha mantenido la versión más reciente y la otra queda como copia con «(conflicto …)» en el nombre.`);
  }
  if (!pulls.length && !copies.length) return again;

  const settled = {}; let news = [], down = 0, gone = 0;
  await change(async cat => {
    const items = []; for (const d of cat.docs) items.push(await item(d));
    const open = busy(), taken = [...Object.values(entries).map(e => e.code), ...pulls.filter(p => p.item).map(p => p.item.code)]; let changed = false;
    const fresh = it => { cat.docs = items.map(i => i.json); const c = nextCode(cat, it.json.DocumentType, taken); taken.push(c); return c; };
    const ready = pulls.filter(p => {
      const now = items.find(i => i.id === p.id)?.hash ?? (entries[p.id] ? DELETED : null);
      if (open.has(p.id)) { report.waiting.add(p.id); return false; } if (now !== p.expected) { again = true; return false; } return true; // se guardó mientras se sincronizaba: en la siguiente pasada
    });
    // Primero se retiran todas las que cambian, para que un intercambio de códigos no parezca una repetición.
    const replaced = new Set(items.filter(i => ready.some(p => p.id === i.id)).map(i => i.id)); for (let i = items.length; i--;) if (replaced.has(items[i].id)) { items.splice(i, 1); changed = true; }
    for (const p of ready) {
      let incoming = p.item;
      if (!incoming) { if (replaced.has(p.id)) gone++; }
      else {
        const at = items.findIndex(i => i.code.toLowerCase() === incoming.code.toLowerCase());
        if (at >= 0) { // Mismo código creado en dos dispositivos sin conexión: se renumera la que aún no estaba en Drive.
          const clash = items[at];
          if ((!entries[clash.id] || first.has(clash.id)) && !settled[clash.id] && !open.has(clash.id)) { items[at] = await alter(clash, { Code: fresh(clash) }); news.push(`${clash.code} ya existía en otro dispositivo con otra pieza: la tuya (${clash.title}) pasa a ser ${items[at].code}.`); }
          else { const old = incoming.code; incoming = await alter(incoming, { Code: fresh(incoming) }); news.push(`${old} estaba repetido: la pieza recibida (${incoming.title}) pasa a ser ${incoming.code}.`); }
          again = true;
        }
        items.push(incoming); changed = true; down++;
      }
      settled[p.id] = { base: p.hash, md5: p.md5, code: p.item?.code ?? entries[p.id]?.code ?? '' };
    }
    for (const c of copies) { items.push(await alter(c, { Code: fresh(c) })); changed = again = true; }
    cat.docs = items.map(i => i.json); return changed ? true : false;
  });
  Object.assign(entries, settled); report.notices.push(...news); report.downloaded += down; report.deletedHere += gone;
  return again;
}

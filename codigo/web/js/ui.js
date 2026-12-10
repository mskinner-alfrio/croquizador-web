// Piezas comunes de la pantalla: avisos, pantalla completa, elegir y entregar archivos, iconos.
export const $ = s => document.querySelector(s), esc = s => String(s ?? '').replace(/[&<>"]/g, c => `&#${c.charCodeAt(0)};`);
/** Número con coma o punto; NaN si no lo es. */
export const number = (s, signed) => { const t = String(s).trim().replace(',', '.'); return /^-?(\d+\.?\d*|\.\d+)$/.test(t) && (signed || t[0] !== '-') ? Number(t) : NaN; };
export const plain = s => String(s || '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
/** Busca todas las palabras, en cualquier orden y sin tildes. */
export const matcher = text => { const words = plain(text).split(' ').filter(Boolean); return fields => { const t = plain(fields.join(' ')); return words.every(w => t.includes(w)); }; };

const G = { plus: 'M12 5V19M5 12H19', idler: 'M12 4.5A7.5 7.5 0 1 1 11.99 4.5ZM12 10A2 2 0 1 1 11.99 10Z', chain: 'M9.5 14.5 14.5 9.5M11 7.5 13.2 5.3A3.9 3.9 0 0 1 18.7 10.8L16.5 13M13 16.5 10.8 18.7A3.9 3.9 0 0 1 5.3 13.2L7.5 11', undo: 'M9 5.5 4.5 10 9 14.5M5 10H14A5 5 0 0 1 14 20H10',
  photo: 'M4 6.5H8L9.5 4.5H14.5L16 6.5H20V19H4ZM12 9A3.5 3.5 0 1 1 11.99 9Z', fit: 'M4 9V4H9M15 4H20V9M20 15V20H15M9 20H4V15', pdf: 'M7 3.5H14L19 8.5V20.5H7ZM14 3.5V8.5H19M13 11.5V17M10.5 14.7 13 17.2 15.5 14.7', check: 'M5 12.5 10 17.5 19 7.5', close: 'M6 6 18 18M18 6 6 18', trash: 'M5 7H19M10 7V4.5H14V7M7 7 8 20H16L17 7M10.5 10.5V16.5M13.5 10.5V16.5',
  edit: 'M5 19 6 15 15.5 5.5 18.5 8.5 9 18ZM13.5 7.5 16.5 10.5', flip: 'M12 4V20M9 8 4.5 12 9 16ZM15 8 19.5 12 15 16Z', turn: 'M18.5 8A7.5 7.5 0 1 0 19.5 13M19 3.5V8.5H14', power: 'M12 3.5V11M7.5 6.5A7.5 7.5 0 1 0 16.5 6.5', ruler: 'M4 15 15 4 20 9 9 20ZM8 11 10 13M11 8 13 10M14 5 16 7', crop: 'M7 3V17H21M3 7H17V21', eye: 'M2.5 12C6 6.5 18 6.5 21.5 12 18 17.5 6 17.5 2.5 12ZM12 9.5A2.5 2.5 0 1 1 11.99 9.5Z', back: 'M14.5 5 7.5 12 14.5 19' };
export const icon = name => `<i><svg viewBox="0 0 24 24"><path d="${G[name]}"/></svg></i>`;
export const button = (text, act, name, look = '', off = false) => `<button class="btn ${look}" data-do="${act}" ${off ? 'disabled' : ''}>${name ? icon(name) : ''}${esc(text)}</button>`;
/** Sentido de giro: tres cuartos de vuelta con la punta al final. */
export const turnIcon = cw => `<svg class="way" viewBox="0 0 24 24" role="img" aria-label="${cw ? 'a derechas' : 'a izquierdas'}" ${cw ? '' : 'style="transform:scaleX(-1)"'}><path d="M12 19A7 7 0 1 1 18.6 14.4" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round"/><path d="M14.6 13.2 22.4 14.8 17 20Z" fill="currentColor"/></svg>`;

// ---- Preguntas y avisos ----
let answer = null;
/** Devuelve el número del botón pulsado, o el data-pick de lo que se toque dentro; fuera o Escape cuentan como el primero. */
export function ask(title, text, buttons, extra = '') {
  answer?.(0); $('#ask h2').textContent = title; $('#ask p').textContent = text; $('#askextra').innerHTML = extra; $('#ask .row').innerHTML = buttons.map(([t, look], i) => `<button class="btn ${look || ''}" data-i="${i}">${esc(t)}</button>`).join('');
  $('#askbox').inert = false; document.body.classList.add('ask'); $('#ask').scrollTop = 0;
  return new Promise(ok => { answer = n => { answer = null; document.activeElement?.blur(); document.body.classList.remove('ask'); $('#askbox').inert = true; ok(n); }; });
}
$('#askbox').onclick = ev => { const b = ev.target.closest('button'); if (b?.dataset.pick) answer?.(b.dataset.pick); else if (b?.dataset.i) answer?.(Number(b.dataset.i)); else if (ev.target === $('#askbox')) answer?.(0); };
export const asking = () => !!answer, dismiss = () => answer?.(0);
export const say = (title, text) => ask(title, text, [['Entendido', 'main']]);

// ---- Pantalla completa ----
export const screen = { name: '' };
export function open(name, title, html) { screen.name = name; $('#fulltitle').textContent = title; $('#fullbody').innerHTML = html; $('#share').hidden = true; $('#full').inert = false; document.body.classList.add('full'); }
export function shut() { document.activeElement?.blur(); screen.name = ''; document.body.classList.remove('full'); $('#full').inert = true; setTimeout(() => { if (!screen.name) $('#fullbody').innerHTML = ''; }, 360); }
$('#closefull').onclick = shut;
export const wait = s => `<p class="wait" id="waiting">${s}</p>`;
export const broke = e => { const w = $('#waiting'); if (w) w.textContent = e.message || 'No se ha podido preparar. Vuelve a intentarlo.'; };

// ---- Archivos ----
const shares = f => navigator.canShare?.({ files: [f] }) && matchMedia('(pointer:coarse)').matches;
export const safe = s => String(s).replace(/[\\/:*?"<>|]/g, '-').trim();
export const verb = f => shares(f) ? 'Compartir' : 'Descargar';
/** Hoja de compartir en el móvil; descarga en el ordenador. Debe llamarse desde un toque. */
export async function deliver(f) {
  if (shares(f)) { try { await navigator.share({ files: [f] }); return; } catch (e) { if (e.name === 'AbortError') return; } }
  const a = document.createElement('a'), url = URL.createObjectURL(f); a.href = url; a.download = f.name; a.click(); setTimeout(() => URL.revokeObjectURL(url), 60000);
}
let file = null; $('#share').onclick = () => deliver(file);
/** Plano en pantalla, con su PDF listo para compartir. */
export function paper(svg, f) { file = f; $('#fullbody').innerHTML = `<div class="paper">${svg}</div>`; $('.paper').onclick = ev => ev.currentTarget.classList.toggle('big'); $('#share').textContent = verb(f); $('#share').hidden = false; }
/** Pide un archivo. Resuelve null si se cancela. */
export function choose(accept) {
  $('#pick')?.remove(); const i = document.createElement('input'); i.type = 'file'; i.id = 'pick'; i.hidden = true; if (accept) i.accept = accept; document.body.append(i);
  return new Promise(ok => { i.onchange = () => ok(i.files[0] || null); i.oncancel = () => ok(null); i.click(); });
}

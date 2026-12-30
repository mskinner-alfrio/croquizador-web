// Conexión opcional con Google Drive. La contraseña se escribe en la página de Google; aquí solo llega un permiso de una hora para
// drive.file (los archivos que crea Croquizador). Se va a Google y se vuelve en la misma pestaña: así funciona también en el iPhone.
import { GOOGLE_CLIENT } from './config.js';
import { get, put, locked } from './store.js';
import { sync as run, summary } from './sync.js';

const SCOPE = 'https://www.googleapis.com/auth/drive.file', FILES = 'https://www.googleapis.com/drive/v3/files', UP = 'https://www.googleapis.com/upload/drive/v3/files';
const FOLDER = 'Croquizador de Ejes y Piñones', TAG = 'catalogo', KEY = 'croquizador.google';
export const available = !!GOOGLE_CLIENT;
let account = (() => { try { return JSON.parse(localStorage.getItem(KEY)) || {}; } catch { return {}; } })(), timer = 0, late = false;
export const state = { text: '', syncing: false, pending: !!account.pending, unreadable: [] };
const keep = () => { account.pending = state.pending; try { localStorage.setItem(KEY, JSON.stringify(account)); } catch { /* navegación privada */ } };
let listen = () => {}, busy = () => new Set(); export const onChange = (f, open) => { listen = f; busy = open; };
export const email = () => account.email || '';
export const live = () => !!account.token && Date.now() < account.until;

export function connect() {
  const ticket = [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, '0')).join('');
  account.state = ticket; account.asked = Date.now(); keep();
  const q = new URLSearchParams({ client_id: GOOGLE_CLIENT, redirect_uri: location.origin + location.pathname.replace(/index\.html$/, ''), response_type: 'token', scope: SCOPE, state: ticket });
  if (account.email) q.set('login_hint', account.email); else q.set('prompt', 'select_account');
  location.assign(`https://accounts.google.com/o/oauth2/v2/auth?${q}`);
}
/** Al volver de Google. Devuelve un aviso si no se ha podido conectar. */
async function back() {
  const q = new URLSearchParams(location.hash.slice(1)); if (!q.has('state') || !(q.has('access_token') || q.has('error'))) return '';
  history.replaceState(null, '', location.pathname + location.search);
  const good = account.state && q.get('state') === account.state && Date.now() - account.asked < 15 * 60000; delete account.state; delete account.asked; keep();
  if (!good) return 'La respuesta de Google no corresponde a esta petición. Vuelve a intentarlo.';
  if (q.has('error')) return q.get('error') === 'access_denied' ? 'Has cancelado el inicio de sesión.' : 'Google no ha concedido el acceso.';
  if (!(q.get('scope') || '').split(' ').includes(SCOPE)) return 'No has marcado el permiso para guardar archivos en Drive. Vuelve a conectar y acéptalo.';
  account.token = q.get('access_token'); account.until = Date.now() + (Number(q.get('expires_in')) || 3600) * 1000 - 120000; keep();
  const about = await (await call('https://www.googleapis.com/drive/v3/about?fields=user(emailAddress)')).json(); account.email = about.user.emailAddress; keep(); return '';
}
export async function start() {
  if (!available) return ''; let problem = '';
  try { problem = await back(); } catch (e) { problem = e.message; }
  if (live() && account.email) sync(); listen(); return problem;
}
/** Solo se olvida aquí: no se retira el permiso en Google, para no desconectar también los ordenadores. */
export async function disconnect() { clearTimeout(timer); account = {}; state.pending = false; state.text = ''; state.unreadable = []; try { localStorage.removeItem(KEY); } catch { /* nada */ } await locked('drive', () => put('drive', null)); listen(); }

async function call(url, options = {}) {
  for (let n = 0; ; n++) {
    let r; try { r = await fetch(url, { ...options, headers: { ...options.headers, Authorization: `Bearer ${account.token}` } }); } catch { throw Error('sin conexión'); }
    if (r.ok) return r;
    if (r.status === 401) { delete account.token; keep(); throw Error('la sesión ha caducado'); }
    if ((r.status === 429 || r.status >= 500) && n < 3) { await new Promise(ok => setTimeout(ok, 1000 * (n + 1))); continue; }
    throw Error(`Google Drive ha respondido con un error (${r.status})`);
  }
}
function remote() {
  let folder = null; const json = async (url, o) => (await call(url, o)).json(), file = (f, kind, key) => ({ id: f.id, name: f.name || '', kind, key, md5: f.md5Checksum });
  const home = async () => folder ||= (await json(`${FILES}?q=${encodeURIComponent(`mimeType='application/vnd.google-apps.folder' and trashed=false and appProperties has { key='croquizador' and value='${TAG}' }`)}&orderBy=createdTime&fields=files(id)&spaces=drive`)).files[0]?.id
    || (await json(`${FILES}?fields=id`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name: FOLDER, mimeType: 'application/vnd.google-apps.folder', appProperties: { croquizador: TAG } }) })).id;
  return {
    async list() {
      const all = []; let page = '';
      do {
        const r = await json(`${FILES}?q=${encodeURIComponent(`'${await home()}' in parents and trashed=false`)}&pageSize=1000&fields=${encodeURIComponent('nextPageToken,files(id,name,md5Checksum,appProperties)')}${page && '&pageToken=' + encodeURIComponent(page)}`);
        for (const f of r.files || []) { const p = f.appProperties || {}; if (p.croquizadorTipo && p.croquizadorClave) all.push(file(f, p.croquizadorTipo, p.croquizadorClave)); } page = r.nextPageToken || '';
      } while (page); return all;
    },
    download: async id => new Uint8Array(await (await call(`${FILES}/${encodeURIComponent(id)}?alt=media`)).arrayBuffer()),
    async upload(id, name, kind, key, data, type = 'application/json') {
      const meta = { name, appProperties: { croquizadorTipo: kind, croquizadorClave: key }, ...(id ? {} : { parents: [await home()] }) }, cut = 'croquizador-' + Math.random().toString(36).slice(2);
      const body = new Blob([`--${cut}\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n${JSON.stringify(meta)}\r\n--${cut}\r\nContent-Type: ${type}\r\n\r\n`, data, `\r\n--${cut}--`]);
      return file(await json(`${UP}${id ? '/' + encodeURIComponent(id) : ''}?uploadType=multipart&fields=id,name,md5Checksum`, { method: id ? 'PATCH' : 'POST', headers: { 'Content-Type': `multipart/related; boundary=${cut}` }, body }), kind, key);
    },
  };
}
/** Unos segundos después del último cambio, para juntar varios seguidos. */
export function changed() { if (!account.email) return; state.pending = true; keep(); clearTimeout(timer); if (live()) timer = setTimeout(sync, 3000); listen(); }
export async function sync() {
  if (!account.email || state.syncing) { if (state.syncing) state.pending = late = true; return; } if (!live()) return connect();
  clearTimeout(timer); state.syncing = true; state.pending = late = false; state.text = 'sincronizando…'; listen(); const who = account.email; let report = null;
  try {
    report = await locked('drive', async () => {
      let s = await get('drive'); if (s?.account !== who) s = { account: who, lastSync: null, pieces: {}, sets: {} }; // otra cuenta: se compara todo de nuevo en vez de suponer borrados
      try { return await run(remote(), s, busy); } finally { if (account.email === who) await put('drive', s); }
    });
    state.unreadable = [...report.unreadable]; if (report.waiting.size) state.pending = true;
    state.text = `sincronizado ${new Date().toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit' })} · ${summary(report)}`;
  } catch (e) { state.pending = true; state.text = `sin sincronizar: ${e.message}`; }
  state.syncing = false; keep(); listen(report); if (late) { late = false; changed(); } // lo guardado mientras se enviaba sale en otra pasada
}
addEventListener('visibilitychange', () => { if (!document.hidden && live() && account.email && state.pending) sync(); });

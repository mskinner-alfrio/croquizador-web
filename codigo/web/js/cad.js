// Motor exacto en segundo plano. Se queda cargado; solo se sustituye para cancelar, tras un error o cada cierto número de piezas.
const RECYCLE = 12;
let worker = null, busy = null, runs = 0, compiled = null;
export const stats = { load: 0, last: 0, error: '' };
export let progress = () => {};
export const onProgress = f => { progress = f; };

function spawn() {
  const w = worker = new Worker('cad/worker.js'); runs = 0;
  w.onmessage = ({ data: m }) => {
    if (worker !== w) return; if (m.warm) { if (!stats.load) stats.load = performance.now(); progress(''); return; }
    if (!busy || m.key !== busy.key) return; if (m.progress) { progress('Calculando la pieza…'); return; }
    const job = busy; busy = null; runs++; if (m.error || runs >= RECYCLE) { w.terminate(); spawn(); }
    if (m.error) { stats.error = m.error; job.fail(Error(m.error)); } else { stats.last = performance.now() - job.at; stats.load ||= performance.now(); job.done(m.result); }
  };
  w.onerror = e => { if (worker !== w) return; const job = busy, text = e.message || 'No se pudo cargar el motor 3D'; stats.error = text; busy = null; w.terminate(); worker = null; job?.fail(Error(text)); };
  w.postMessage({ init: true, wasm: compiled });
}
export const ready = (async () => {
  const r = await fetch('cad/vendor/occt.wasm'); if (!r.ok) throw Error('No se pudo descargar el motor 3D');
  const size = 22980267, reader = r.body.getReader(), all = new Uint8Array(size); let got = 0;
  for (;;) { const { done, value } = await reader.read(); if (done) break; if (got + value.length > size) throw Error('El motor 3D descargado no es el esperado'); all.set(value, got); got += value.length; progress(`Descargando el motor 3D… ${Math.round(got / size * 100)} %`); }
  if (got !== size) throw Error('La descarga del motor 3D quedó a medias. Vuelve a abrir la aplicación.');
  progress('Preparando el motor 3D…'); compiled = await WebAssembly.compile(all); spawn();
})();
ready.catch(e => { stats.error = e.message; });

export function cancel() { if (!busy) return; const job = busy; busy = null; worker.terminate(); spawn(); job.fail(new DOMException('', 'AbortError')); }
export async function generate(document, mode) {
  await ready; cancel(); if (!worker) spawn();
  return new Promise((done, fail) => { busy = { key: Math.random().toString(36), done, fail, at: performance.now() }; worker.postMessage({ key: busy.key, document, mode }); });
}

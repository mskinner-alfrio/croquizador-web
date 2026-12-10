// Código QR (ISO/IEC 18004) en modo alfanumérico y corrección L, lo que necesita el código CEP. Devuelve una matriz de unos y ceros.
const CHARS = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:';
// Corrección L por versión: bytes de corrección por bloque y número de bloques.
const ECC = [7,10,15,20,26,18,20,24,30,18,20,24,26,30,22,24,28,30,28,28,28,28,30,30,26,28,30,30,30,30,30,30,30,30,30,30,30,30,30,30], BLOCKS = [1,1,1,1,1,2,2,2,2,4,4,4,4,4,6,6,6,6,7,8,8,9,9,10,12,12,12,13,14,15,16,17,18,19,19,20,21,22,24,25];
const modules = v => { let n = (16 * v + 128) * v + 64; if (v > 1) { const a = Math.floor(v / 7) + 2; n -= (25 * a - 10) * a - 55; if (v > 6) n -= 36; } return n; };
const capacity = v => (modules(v) >> 3) - ECC[v - 1] * BLOCKS[v - 1];
const mul = (a, b) => { let z = 0; for (let i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11d; z ^= (b >> i & 1) * a; } return z; };
function remainder(data, n) {
  const poly = Array(n).fill(0); poly[n - 1] = 1; let r = 1; for (let i = 0; i < n; i++) { for (let j = 0; j < n; j++) { poly[j] = mul(poly[j], r); if (j + 1 < n) poly[j] ^= poly[j + 1]; } r = mul(r, 2); }
  const out = Array(n).fill(0); for (const b of data) { const f = b ^ out.shift(); out.push(0); poly.forEach((c, i) => { out[i] ^= mul(c, f); }); } return out;
}
export function qr(text) {
  let v = 1; const count = () => v < 10 ? 9 : v < 27 ? 11 : 13, need = () => 4 + count() + Math.floor(text.length / 2) * 11 + text.length % 2 * 6; while (v <= 40 && need() > capacity(v) * 8) v++; if (v > 40) return null;
  const bits = [], push = (n, l) => { for (let i = l - 1; i >= 0; i--) bits.push(n >> i & 1); }; push(2, 4); push(text.length, count());
  for (let i = 0; i < text.length; i += 2) { const a = CHARS.indexOf(text[i]), b = CHARS.indexOf(text[i + 1] ?? ''); if (a < 0) return null; if (i + 1 < text.length) push(a * 45 + b, 11); else push(a, 6); }
  const cap = capacity(v) * 8; push(0, Math.min(4, cap - bits.length)); push(0, (8 - bits.length % 8) % 8); for (let pad = 0xec; bits.length < cap; pad ^= 0xec ^ 0x11) push(pad, 8);
  const data = []; for (let i = 0; i < bits.length; i += 8) data.push(parseInt(bits.slice(i, i + 8).join(''), 2));
  const nb = BLOCKS[v - 1], ecc = ECC[v - 1], raw = modules(v) >> 3, short = nb - raw % nb, len = Math.floor(raw / nb) - ecc, blocks = []; let at = 0;
  for (let i = 0; i < nb; i++) { const d = data.slice(at, at += len + (i < short ? 0 : 1)); blocks.push({ d, e: remainder(d, ecc) }); }
  const all = []; for (let i = 0; i <= len; i++) for (const b of blocks) if (i < b.d.length) all.push(b.d[i]); for (let i = 0; i < ecc; i++) for (const b of blocks) all.push(b.e[i]);
  const n = v * 4 + 17, m = [...Array(n)].map(() => Array(n).fill(0)), fixed = [...Array(n)].map(() => Array(n).fill(false)), set = (x, y, on) => { if (x >= 0 && y >= 0 && x < n && y < n) { m[y][x] = on ? 1 : 0; fixed[y][x] = true; } };
  for (let i = 0; i < n; i++) { set(6, i, i % 2 === 0); set(i, 6, i % 2 === 0); }
  for (const [cx, cy] of [[3, 3], [n - 4, 3], [3, n - 4]]) for (let y = -4; y <= 4; y++) for (let x = -4; x <= 4; x++) { const d = Math.max(Math.abs(x), Math.abs(y)); set(cx + x, cy + y, d !== 2 && d !== 4); }
  const places = []; if (v > 1) { const c = Math.floor(v / 7) + 2, step = v === 32 ? 26 : Math.ceil((v * 4 + 4) / (c * 2 - 2)) * 2; places.push(6); for (let i = 0, p = n - 7; i < c - 1; i++, p -= step) places.splice(1, 0, p); }
  places.forEach((y, i) => places.forEach((x, j) => { const last = places.length - 1; if (i === 0 && j === 0 || i === 0 && j === last || i === last && j === 0) return; for (let b = -2; b <= 2; b++) for (let a = -2; a <= 2; a++) set(x + a, y + b, Math.max(Math.abs(a), Math.abs(b)) !== 1); }));
  const format = mask => {
    const d = 1 << 3 | mask; let r = d; for (let i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; const f = (d << 10 | r) ^ 0x5412, bit = i => f >> i & 1;
    for (let i = 0; i <= 5; i++) set(8, i, bit(i)); set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8)); for (let i = 9; i < 15; i++) set(14 - i, 8, bit(i));
    for (let i = 0; i < 8; i++) set(n - 1 - i, 8, bit(i)); for (let i = 8; i < 15; i++) set(8, n - 15 + i, bit(i)); set(8, n - 8, 1);
  };
  format(0); if (v > 6) { let r = v; for (let i = 0; i < 12; i++) r = r << 1 ^ (r >> 11) * 0x1f25; const b = v << 12 | r; for (let i = 0; i < 18; i++) { const on = b >> i & 1, a = n - 11 + i % 3, c = Math.floor(i / 3); set(a, c, on); set(c, a, on); } }
  let k = 0; for (let right = n - 1; right >= 1; right -= 2) { if (right === 6) right = 5; for (let i = 0; i < n; i++) for (let j = 0; j < 2; j++) { const x = right - j, y = (right + 1 & 2) === 0 ? n - 1 - i : i; if (!fixed[y][x] && k < all.length * 8) { m[y][x] = all[k >> 3] >> 7 - (k & 7) & 1; k++; } } }
  const masks = [(x, y) => (x + y) % 2, (x, y) => y % 2, x => x % 3, (x, y) => (x + y) % 3, (x, y) => (Math.floor(x / 3) + Math.floor(y / 2)) % 2, (x, y) => x * y % 2 + x * y % 3, (x, y) => (x * y % 2 + x * y % 3) % 2, (x, y) => ((x + y) % 2 + x * y % 3) % 2];
  const apply = i => { for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) if (!fixed[y][x] && masks[i](x, y) === 0) m[y][x] ^= 1; };
  const score = () => {
    let s = 0, dark = 0; const lines = [...m, ...m[0].map((_, x) => m.map(r => r[x]))];
    for (const l of lines) { const t = l.join(''); for (const r of t.match(/0+|1+/g)) if (r.length > 4) s += r.length - 2; for (const q of ['00001011101', '10111010000']) for (let i = t.indexOf(q); i >= 0; i = t.indexOf(q, i + 1)) s += 40; }
    for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) { dark += m[y][x]; if (x + 1 < n && y + 1 < n && m[y][x] === m[y][x + 1] && m[y][x] === m[y + 1][x] && m[y][x] === m[y + 1][x + 1]) s += 3; }
    return s + Math.floor(Math.abs(dark * 20 - n * n * 10) / (n * n)) * 10;
  };
  let best = 0, low = Infinity; for (let i = 0; i < 8; i++) { apply(i); format(i); const s = score(); if (s < low) { low = s; best = i; } apply(i); } apply(best); format(best); return m;
}

// Conjuntos de piñones: el mismo formato y las mismas cuentas que Windows y Android (Assembly.kt). Milímetros del croquis, con la Y hacia abajo.
// Las piezas son referencias al catálogo, nunca copias. El giro se lleva con fracciones enteras para que no haya redondeos.
import { id, isCrown, isShaft, outer as size, fmt } from './model.js';

const str = v => v == null ? '' : String(v), num = (v, d = 0) => Number.isFinite(v) ? v : d, clamp = (v, a, b) => Math.min(Math.max(v, a), b), TAU = Math.PI * 2;
export const isPart = n => n.Kind === 'part';
export const create = code => ({ SchemaVersion: 1, DocumentId: id(), DocumentType: 'assembly', Code: code, Name: '', Machine: '', Notes: '', UpdatedUtc: '0001-01-01T00:00:00', Nodes: [], Chains: [], Photo: null, Drive: null });
/** Deja un conjunto en la forma común. Falla si está dañado o es de una versión posterior. */
export function clean(o) {
  if (num(o?.SchemaVersion, 1) > 1) throw Error('El conjunto pertenece a una versión posterior.'); const code = str(o.Code), list = v => Array.isArray(v) ? v : [], key = str(o.DocumentId).replace(/[{}-]/g, '').toLowerCase();
  const Nodes = list(o.Nodes).map(n => ({ Id: str(n.Id), Kind: str(n.Kind) || 'part', PartId: str(n.PartId), PartCode: str(n.PartCode), Label: str(n.Label), Diameter: num(n.Diameter, 60), Material: str(n.Material), X: num(n.X), Y: num(n.Y), MarkDx: num(n.MarkDx, -40), MarkDy: num(n.MarkDy, -40), Mark: Math.trunc(num(n.Mark)), ...(n.Flipped === true ? { Flipped: true } : {}) }));
  if (!/^[Cc]-\d{4,9}$/.test(code) || !/^[0-9a-f]{32}$/.test(key) || Nodes.length > 2000 || new Set(Nodes.map(n => n.Id)).size !== Nodes.length || !Nodes.every(n => n.Id && ['part', 'idler'].includes(n.Kind) && Math.abs(n.X) <= 1e6 && Math.abs(n.Y) <= 1e6 && n.Diameter >= 0 && n.Diameter <= 1e5)) throw Error(`El conjunto ${code} no es válido.`);
  const p = o.Photo?.Path ? o.Photo : null, cx = clamp(num(p?.CropX), 0, .97), cy = clamp(num(p?.CropY), 0, .97), d = o.Drive?.NodeId ? o.Drive : null;
  return { SchemaVersion: 1, DocumentId: key, DocumentType: 'assembly', Code: code, Name: str(o.Name), Machine: str(o.Machine), Notes: str(o.Notes), UpdatedUtc: str(o.UpdatedUtc) || '0001-01-01T00:00:00', Nodes,
    Chains: list(o.Chains).map(c => ({ Id: str(c.Id), Name: str(c.Name), ColorIndex: Math.max(0, Math.trunc(num(c.ColorIndex))), Stops: list(c.Stops).map(s => ({ NodeId: str(s.NodeId), CrownId: str(s.CrownId), Side: str(s.Side) })) })),
    Photo: p && { Path: p.Path, X: num(p.X), Y: num(p.Y), Width: clamp(num(p.Width, 400), 5, 50000), BaseWidth: num(p.BaseWidth), Opacity: clamp(num(p.Opacity, .5), .05, 1), Visible: p.Visible !== false, CropX: cx, CropY: cy, CropW: clamp(num(p.CropW, 1), .03, 1 - cx), CropH: clamp(num(p.CropH, 1), .03, 1 - cy) },
    Drive: d && { NodeId: d.NodeId, Clockwise: d.Clockwise !== false } };
}
export const nextCode = codes => 'C-' + String(Math.max(0, ...codes.map(c => Number(/^C-(\d+)$/i.exec(c)?.[1] || 0))) + 1).padStart(4, '0');
export const node = (a, key) => a.Nodes.find(n => n.Id === key);
export function without(a, key) {
  const order = a.Nodes.filter(n => n.Id !== key).sort((x, y) => (x.Mark || 1e9) - (y.Mark || 1e9)).map(n => n.Id);
  return { ...a, Nodes: a.Nodes.filter(n => n.Id !== key).map(n => ({ ...n, Mark: order.indexOf(n.Id) + 1 })), Drive: a.Drive?.NodeId === key ? null : a.Drive, Chains: a.Chains.map(c => ({ ...c, Stops: c.Stops.filter(s => s.NodeId !== key) })).filter(c => c.Stops.length > 1) };
}

// ---- Coronas ----
export const crowns = p => p ? p.Elements.filter(isCrown) : [];
export const crown = (p, key) => { const c = crowns(p); return c.find(e => e.Id === key) || c[0]; };
const chainPitch = e => e.Pitch / Math.sin(Math.PI / Math.max(6, e.Teeth));
export const pitchDiameter = e => e.Family === 'gear' ? e.Module * e.Teeth : e.Family === 'mesh' && e.MeshPitchDiameter > 0 ? e.MeshPitchDiameter : chainPitch(e);
export const outer = p => { const c = crowns(p); return Math.max(...(c.length ? c.map(size) : p.Elements.map(e => e.Diameter || 0)), 0) || 40; };
export const radius = (n, resolve) => { if (!isPart(n)) return n.Diameter / 2; const p = resolve(n); return p ? outer(p) / 2 : 50; };
const crownName = e => e.Family === 'gear' ? `M${fmt(e.Module)} Z${e.Teeth}` : e.Family === 'mesh' ? 'Banda' : `${e.ChainCode} Z${e.Teeth}`;
export function describe(p, flipped) {
  const c = crowns(p), names = (flipped ? [...c].reverse() : c).map(crownName); if (!c.length) return isShaft(p) ? 'Eje' : 'Sin corona';
  if (flipped === undefined || c.length < 2) return names.join(' + ') + (flipped ? ' · dado la vuelta' : ''); return c.length === 2 ? `Delante ${names[0]} · detrás ${names[1]}` : `De delante a atrás: ${names.join(', ')}`;
}
export const crownPlace = (i, count, flipped) => { if (flipped) i = count - 1 - i; return i === 0 ? 'Delante' : i === count - 1 ? 'Detrás' : `${i + 1}.ª desde delante`; };
/** Lo que se ve de frente, de atrás hacia delante; las coronas tapadas van al final. */
export function layers(p, flipped) {
  const limit = outer(p), seen = [], hidden = []; let front = 0;
  for (const e of flipped ? [...p.Elements].reverse() : p.Elements) { const d = size(e), c = isCrown(e); if (d > front + 1e-6 && d <= limit + 1e-6) { seen.unshift({ e, d, crown: c }); front = d; } else if (c) hidden.push({ e, d, crown: true, hidden: true }); }
  return [...seen, ...hidden];
}

// ---- Cadenas ----
/** Cadena cerrada por tangentes; cada rueda se abraza por dentro o por fuera según el giro del recorrido. */
export function layout(chain, a, resolve) {
  const stops = chain.Stops.map(s => ({ s, n: node(a, s.NodeId) })).filter(q => q.n), k = stops.length; if (k < 2) return null; const parts = stops.map(q => isPart(q.n) ? resolve(q.n) : null);
  const c = stops.map(q => [q.n.X, q.n.Y]), r = stops.map((q, i) => { if (!isPart(q.n) || !parts[i]) return q.n.Diameter / 2; const e = crown(parts[i], q.s.CrownId); return e ? pitchDiameter(e) / 2 : outer(parts[i]) / 2; });
  let area = 0; for (let i = 0; i < k; i++) { const p = c[i], q = c[(i + 1) % k]; area += p[0] * q[1] - q[0] * p[1]; } const cw = area >= 0;
  const side = stops.map((q, i) => { if (q.s.Side === 'out') return 1; if (q.s.Side === 'in') return -1; if (k < 3) return 1; const p = c[(i + k - 1) % k], m = c[i], s = c[(i + 1) % k], cross = (m[0] - p[0]) * (s[1] - m[1]) - (m[1] - p[1]) * (s[0] - m[0]); return Math.abs(cross) < 1e-9 || cross > 0 === cw ? 1 : -1; });
  const lines = [], exit = [], entry = []; let length = 0;
  for (let i = 0; i < k; i++) {
    const j = (i + 1) % k, dx = c[j][0] - c[i][0], dy = c[j][1] - c[i][1], l = Math.hypot(dx, dy); if (l < 1e-6) return null;
    const ra = side[i] * r[i], rb = side[j] * r[j], ph = Math.acos(clamp((ra - rb) / l, -1, 1)), al = Math.atan2(dy, dx) + (cw ? -ph : ph), u = [Math.cos(al), Math.sin(al)];
    exit[i] = [c[i][0] + u[0] * ra, c[i][1] + u[1] * ra]; entry[j] = [c[j][0] + u[0] * rb, c[j][1] + u[1] * rb]; lines.push([exit[i], entry[j]]); length += Math.hypot(entry[j][0] - exit[i][0], entry[j][1] - exit[i][1]);
  }
  const arcs = c.map((q, i) => { const clockwise = cw === side[i] > 0, a0 = Math.atan2(entry[i][1] - q[1], entry[i][0] - q[0]), a1 = Math.atan2(exit[i][1] - q[1], exit[i][0] - q[0]); let sweep = (clockwise ? a1 - a0 : a0 - a1) % TAU; if (sweep < 0) sweep += TAU; length += r[i] * sweep; return { center: q, radius: r[i], from: entry[i], start: a0, clockwise, sweep }; });
  const e = stops.map((q, i) => crown(parts[i], q.s.CrownId)).find(Boolean), chainy = e?.Family === 'chain', pitch = chainy ? e.Pitch : 0;
  return { lines, arcs, stops, length, pitch, standard: chainy ? e.ChainCode : '', links: pitch > 0 ? Math.ceil(length / pitch / 2) * 2 : 0 };
}

const gears = p => crowns(p).filter(e => e.Family === 'gear').sort((a, b) => b.Teeth - a.Teeth);
export function meshDistance(a, b) { for (const x of gears(a)) for (const y of gears(b)) if (Math.abs(x.Module - y.Module) < 1e-6) return x.Module * (x.Teeth + y.Teeth) / 2; return null; }
/** Posición permitida más cercana: sin montarse y encajando los engranajes del mismo módulo. */
export function place(moving, x, y, a, resolve) {
  const mine = isPart(moving) ? resolve(moving) : null, r = radius(moving, resolve);
  for (let i = 0; i < 4; i++) {
    let changed = false;
    for (const o of a.Nodes) {
      if (o.Id === moving.Id) continue; let vx = x - o.X, vy = y - o.Y; const d = Math.hypot(vx, vy); if (d < 1e-6) { vx = 1; vy = 0; } else { vx /= d; vy /= d; }
      const mesh = meshDistance(mine, isPart(o) ? resolve(o) : null), min = r + radius(o, resolve) + 1, to = mesh !== null ? d < mesh + 8 && Math.abs(d - mesh) > 1e-6 && mesh : d < min - 1e-6 && min;
      if (to) { x = o.X + vx * to; y = o.Y + vy * to; changed = true; }
    }
    if (!changed) break;
  }
  return [Math.round(x * 100) / 100, Math.round(y * 100) / 100];
}

// ---- Giro y velocidades ----
const gcd = (a, b) => { while (b) [a, b] = [b, a % b]; return a; };
const motion = (num, den, clockwise, approx = 0) => {
  const exact = !approx, value = exact ? Number(num * 10n ** 18n / den) / 1e18 : approx, whole = den === 1n, fraction = whole ? `${num}` : `${num}/${den}`, t = value.toFixed(value < .1 ? 4 : 3), decimal = (exact ? '×' : '≈×') + (t.includes('.') ? t.replace(/0+$/, '').replace(/\.$/, '') : t).replace('.', ',');
  return { num, den, clockwise, exact, value, label: exact && !whole && den < 100n ? fraction : decimal, full: !exact || whole || den >= 10000n ? decimal : `${fraction} · ${decimal}` };
};
export function solve(a, resolve) {
  const first = a.Drive && node(a, a.Drive.NodeId); if (!first || !isPart(first) || !resolve(first)) return null;
  const known = new Map([[first.Id, motion(1n, 1n, a.Drive.Clockwise)]]), via = {}, forward = {}, broken = new Set(), queue = [first], chains = a.Chains.map(c => ({ c, l: layout(c, a, resolve) })).filter(q => q.l); let problem = null;
  const ratio = (m, mine, theirs, cw) => { const p = m.num * BigInt(mine), q = m.den * BigInt(theirs), g = gcd(p, q); return motion(p / g, q / g, cw); };
  const reach = (n, m, link) => {
    const old = known.get(n.Id); if (!old) { known.set(n.Id, m); via[n.Id] = link; if (m.exact) queue.push(n); return; } const same = old.num === m.num && old.den === m.den;
    if (!old.exact || !m.exact || same && old.clockwise === m.clockwise || broken.has(n.Id)) return; broken.add(n.Id); if (problem) return; const by = via[n.Id] || 'ser la tracción';
    problem = same ? `La marca ${n.Mark} tendría que girar hacia los dos lados a la vez: en un sentido por ${by} y en el contrario por ${link}. Así se bloquea.` : `La marca ${n.Mark} no puede ir a dos velocidades: ${old.full} por ${by} y ${m.full} por ${link}. Así se bloquea.`;
  };
  while (queue.length) {
    const n = queue.shift(), m = known.get(n.Id), part = resolve(n); if (!part) continue;
    for (const { c, l } of chains) {
      const at = l.stops.findIndex(q => q.n.Id === n.Id), mine = at >= 0 && crown(part, l.stops[at].s.CrownId); if (!mine || !(mine.Teeth > 0)) continue; forward[c.Id] ??= l.arcs[at].clockwise === m.clockwise;
      l.stops.forEach(({ s, n: o }, i) => {
        if (o.Id === n.Id) return; const cw = l.arcs[i].clockwise === l.arcs[at].clockwise ? m.clockwise : !m.clockwise;
        if (!isPart(o)) { const pitch = l.pitch || mine.Pitch; if (o.Diameter > 0 && pitch > 0) reach(o, motion(1n, 1n, cw, m.value * mine.Teeth * pitch / (Math.PI * o.Diameter)), c.Name); } else { const e = crown(resolve(o), s.CrownId); if (e?.Teeth > 0) reach(o, ratio(m, mine.Teeth, e.Teeth, cw), c.Name); }
      });
    }
    for (const o of a.Nodes) {
      const op = o.Id !== n.Id && isPart(o) && resolve(o); if (!op) continue; const d = Math.hypot(n.X - o.X, n.Y - o.Y); let hit = null;
      for (const x of crowns(part)) for (const y of crowns(op)) hit ||= x.Family === 'gear' && y.Family === 'gear' && Math.abs(x.Module - y.Module) < 1e-6 && Math.abs(d - x.Module * (x.Teeth + y.Teeth) / 2) <= .05 && [x.Teeth, y.Teeth];
      if (hit) reach(o, ratio(m, ...hit, !m.clockwise), `el engrane con la marca ${n.Mark}`);
    }
  }
  return { driveId: first.Id, nodes: known, forward, broken, problem };
}

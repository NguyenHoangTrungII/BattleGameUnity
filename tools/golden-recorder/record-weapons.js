// Ghi vết mẫu của WeaponEngine chạy MỘT MÌNH trên thế giới bộ nhớ của WorldCore: rèn, rơi, ném, cầm vung vào tường, vào người, vào nhau,
// mòn, gãy, vỡ. Bản C# phát lại: Packages/com.battlegame.tests/Tests/WeaponLab.cs.
//
//   node tools/golden-recorder/record-weapons.js           ghi mọi vết weapon-* vào dotnet/golden
//   SEEDS=20 OUT=/tmp/v node …/record-weapons.js swing     mỗi kịch bản 20 hạt giống, để dò lỗi
//   OUT=/tmp/v DUMP=weapon-swing-1@300 node …              ghi trạng thái dạng chữ ở khung 300 để so với "Battle.Tests dump"
'use strict';
const fs = require('fs'),
  path = require('path'),
  zlib = require('zlib');
const { standalone } = require('./load-weapons.js'),
  { Writer, hashBytes } = require('./state.js'),
  { pow } = require('./pow.js'),
  state = require('./weapon-state.js');
const OUT = process.env.OUT || path.join(__dirname, '..', '..', 'dotnet', 'golden'),
  SEEDS = +process.env.SEEDS || 1,
  DUMP = process.env.DUMP || '';
fs.mkdirSync(OUT, { recursive: true });
const { WE, C } = standalone({ pow }),
  M = C.Materials,
  DT = 1 / 60,
  GW = 200,
  GH = 100,
  FLOOR = 80;
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
const PRESETS = Object.keys(WE.PRESETS);
function mulberry(seed) {
  const f = () => {
    f.s = (f.s + 0x6d2b79f5) | 0;
    let t = Math.imul(f.s ^ (f.s >>> 15), 1 | f.s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  f.s = seed | 0;
  return f;
}

// ---------------------------------------------------------------- thế giới: sàn đất, vài khối chất, bốn người đứng yên
let W, people;
function newWorld(seed) {
  WE.clear();
  WE.frame = 0;
  C.Ledger.reset();
  W = C.World.memory({ GW, GH, floor: FLOOR });
  W.rnd = mulberry(seed);
  WE.bind(W);
  people = [0, 1, 2, 3].map(k => {
    const hand = { k },
      p = {
        id: 'p' + k,
        team: k % 2,
        ref: hand,
        x: 30 + k * 45,
        y: FLOOR - 18,
        w: 9,
        h: 18,
        n: 0,
        hard: [1.3, 2.8, 3, 1.3][k],
        last: null,
      };
    return Object.assign(p, {
      name: p.id,
      box: () => ({ x: p.x, y: p.y, w: p.w, h: p.h }),
      alive: () => p.team >= 0,
      hit(h) {
        p.n++;
        p.last = h;
        return { hit: p.n % 5 !== 3, damage: h.damage, hard: p.hard };
      },
    });
  });
  for (const id of C.Entities.sources()) C.Entities.unprovide(id);
  C.Entities.provide('lab', () => people);
}
const KIND = { cut: 0, pierce: 1, blunt: 2 };
function writeLab(w) {
  state.write(w, {
    WE,
    C,
    actor: ref => (ref ? ref.k + 1 : 0),
    byId: id => +id.slice(1) + 1,
  });
  people.forEach((p, k) =>
    w.in('person' + k, () => {
      w.i32(p.n, 'hits');
      const h = p.last;
      w.bool(!!h, 'last');
      if (!h) return;
      w.i32(KIND[h.kind], 'kind');
      w.i32(h.weaponId, 'weapon');
      w.i32(h.by ? +h.by.id.slice(1) + 1 : 0, 'by');
      for (const f of ['x', 'y', 'x0', 'y0', 'x1', 'y1', 'vx', 'vy', 'force', 'damage', 'stun']) w.f64(h[f], f);
      w.bool(h.flying, 'flying');
    }),
  );
  w.i32(W.rnd.s, 'rng');
  for (let i = 0; i < W.grid.length; i++) w.u8(W.grid[i], 'grid[' + i + ']');
  w.i32(W.debris.length, 'debris#');
  for (const d of W.debris) {
    w.u8(M.index(d.key), 'debris.mat');
    for (const f of ['x', 'y', 'vx', 'vy']) w.f64(d[f], 'debris.' + f);
  }
}

// ---------------------------------------------------------------- các việc có thể làm (cùng thứ tự với WeaponLab.Apply bên C#)
const recipe = k => {
  const p = WE.PRESETS[PRESETS[k]];
  return [p.bp, p.recipe];
};
const OPS = {
  forge(o, [k, x, y, ang]) {
    WE.forge(...recipe(k), { x, y, ang });
  },
  throw(o, [vx, vy, vang, by]) {
    WE.throw(o, vx, vy, vang, by < 0 ? null : people[by].ref);
  },
  hold(o, [who, gx, gy, ang, mPow, two, face]) {
    // như BodyEngine.Grasp: đặt điểm cầm, lật theo mặt, chạm tường, rồi vận tốc từ chênh lệch tư thế
    const hand = people[who].ref,
      flip = face < 0 ? -1 : 1,
      g = { lx: o.gripFront.lx, ly: o.gripFront.ly };
    if (!o.holder) {
      o.holder = hand;
      o.flip = flip;
      o.state = 'held';
      o.restN = 0;
      o.flying = false;
      Object.assign(o, { vx: 0, vy: 0, vang: 0, thrower: null, throwIgnore: 0, prev: WE.pose(o), heldFrame: -9 });
    }
    if (o.lodged) return;
    const ctx = { holder: hand, dt: DT, mPow, twoHand: !!two },
      p0 = WE.pose(o);
    WE.pin(o, g.lx, g.ly, gx, gy, ang);
    if (o.flip !== flip) {
      o.flip = flip;
      WE.pin(o, g.lx, g.ly, gx, gy, o.ang);
      o.prev = WE.pose(o);
      o.heldFrame = -9;
    }
    WE.heldPin(o, ctx);
    o.vx = (o.wx - p0.wx) / DT;
    o.vy = (o.wy - p0.wy) / DT;
    o.vang = C.wrapAngle(o.ang - p0.ang) / DT;
    WE.heldStep(o, ctx);
  },
  release(o, [thrown]) {
    WE.release(o, o.holder, !!thrown);
    if (o.lodged) o.state = 'lodged';
  },
  fill(o, [x0, y0, x1, y1, m]) {
    W.fill(x0, y0, x1, y1, M.keyOf(m));
  },
  wear(o, [lx, ly, force, hard]) {
    const p = WE.toWorld(o, lx, ly);
    WE.wear(o, p.x, p.y, force, hard);
  },
  bend(o, [lx, ly, force, hard]) {
    const p = WE.toWorld(o, lx, ly);
    WE.fracture(o, p.x, p.y, force, hard);
  },
  destroy(o) {
    WE.destroy(o);
  },
  harvest(o, [k, x, y, r]) {
    try {
      WE.forgeFromWorld(...recipe(k), { x, y, r });
    } catch (e) {
      if (!/Không đủ vật liệu/.test(e.message)) throw e;
    }
  },
  move(o, [who, x, y]) {
    people[who].x = x;
    people[who].y = y;
  },
  leave(o, [who, team]) {
    people[who].team = team;
  },
};
const NAMES = Object.keys(OPS),
  ON_WEAPON = ['throw', 'hold', 'release', 'wear', 'bend', 'destroy'];

// ---------------------------------------------------------------- người chơi giả
const PLANS = {
  drop: { arms: 12, rate: 0.12, hands: 0, walls: 4, frames: 400 },
  throw: { arms: 10, rate: 0.25, hands: 0, walls: 6, frames: 500 },
  swing: { arms: 6, rate: 0.03, hands: 3, walls: 3, frames: 600 },
  chop: { arms: 4, rate: 0.02, hands: 3, walls: 9, frames: 600, low: true },
  break: { arms: 12, rate: 0.35, hands: 1, walls: 2, frames: 400, rough: true },
};
function driver(plan, seed) {
  const r = mulberry(seed * 7919 + 17),
    pick = a => a[Math.floor(r() * a.length)],
    hands = [0, 1, 2].slice(0, plan.hands).map(k => ({ k, w: 0, left: 0 }));
  const aim = h => {
    // chỗ đặt tay: cạnh một người, sát một bức tường, sát sàn, hoặc cạnh vũ khí trên tay người khác
    const other = hands.find(o => o !== h && o.gx),
      q = r();
    h.bx = q < 0.35 ? pick(people).x + (r() - 0.5) * 34 : q < 0.55 && other ? other.gx + (r() - 0.5) * 16 : 10 + r() * (GW - 20);
    h.by = plan.low || q > 0.8 ? FLOOR - 1 - r() * 8 : FLOOR - 4 - r() * 24;
    h.style = pick(['arc', 'arc', 'thrust', 'shake', 'sweep']);
    h.left = h.span = 14 + Math.floor(r() * 50);
    h.a0 = (r() - 0.5) * 6.28;
    h.turn = (r() < 0.5 ? -1 : 1) * (2 + r() * 5);
    h.reach = 6 + r() * 20;
    h.face = r() < 0.5 ? -1 : 1;
    h.muscle = 0.6 + r();
    h.two = r() < 0.4 ? 1 : 0;
  };
  return f => {
    const ops = [];
    if (f === 0)
      for (let k = 0; k < plan.walls; k++) {
        const m = pick(['WOOD', 'WOOD', 'STONE', 'DIRT', 'GRAVEL', 'MUD', 'IRON', 'VINE', 'WATER', 'BED']),
          x = 8 + Math.floor(r() * 180),
          w = 1 + Math.floor(r() * 12),
          top = FLOOR - 4 - Math.floor(r() * 50),
          h = r() < 0.6 ? FLOOR - top : 2 + Math.floor(r() * 10);
        ops.push(['fill', 0, [x, top, x + w, Math.min(FLOOR, top + h), M.index(m)]]);
      }
    if (f % 12 === 1 && f < plan.arms * 12)
      ops.push(['forge', 0, [Math.floor(r() * PRESETS.length), 10 + r() * 180, 10 + r() * 50, (r() - 0.5) * 6.28]]);
    const free = WE.list.filter(w => !w.holder && !w.dead);
    if (r() < plan.rate && free.length) {
      const w = pick(free),
        q = r(),
        a = (r() - 0.5) * 6.28,
        v = 40 + r() * 260;
      if (plan.rough && q < 0.3) ops.push(['wear', w.id, [r() * w.w, r() * w.h, 60 + r() * 600, pick([0.5, 1.3, 3, 6])]]);
      else if (plan.rough && q < 0.55) ops.push(['bend', w.id, [r() * w.w, r() * w.h, 100 + r() * 900, pick([0.5, 1.5, 3, 6])]]);
      else if (plan.rough && q < 0.6) ops.push(['destroy', w.id, []]);
      else if (q < 0.97)
        ops.push([
          'throw',
          w.id,
          [Math.cos(a) * v, Math.sin(a) * v - 40, (r() - 0.5) * 24, r() < 0.3 ? -1 : Math.floor(r() * 4)],
        ]);
      else ops.push(['harvest', 0, [Math.floor(r() * PRESETS.length), 10 + r() * 180, 60 + r() * 25, 6 + Math.floor(r() * 10)]]);
    }
    if (r() < 0.01) ops.push(['move', 0, [Math.floor(r() * 4), 10 + r() * 170, FLOOR - 18 - (r() < 0.3 ? r() * 20 : 0)]]);
    if (r() < 0.003) ops.push(['leave', 0, [3, people[3].team < 0 ? 1 : -1]]);
    for (const h of hands) {
      let w = h.w && WE.find(h.w);
      if (h.w && (!w || w.dead || w.live < 2)) {
        h.w = 0;
        w = null;
      }
      if (!w) {
        const choice = free.filter(x => !hands.some(o => o.w === x.id) && !ops.some(o => o[1] === x.id));
        if (!choice.length || r() > 0.2) continue;
        w = pick(choice);
        h.w = w.id;
        h.left = 0;
      }
      if (h.left-- <= 0) {
        if (h.span && r() < 0.35) {
          ops.push(['release', w.id, [r() < 0.6 ? 1 : 0]]);
          h.w = 0;
          h.span = 0;
          continue;
        }
        aim(h);
      }
      const t = 1 - h.left / h.span;
      let a = h.a0,
        x = h.bx,
        y = h.by;
      if (h.style === 'arc') a += h.turn * t;
      if (h.style === 'thrust') {
        x += Math.cos(a) * h.reach * Math.sin(t * 6.28);
        y += Math.sin(a) * h.reach * Math.sin(t * 6.28);
      }
      if (h.style === 'shake') {
        x += (r() - 0.5) * 3;
        y += (r() - 0.5) * 3;
        a += (r() - 0.5) * 0.4;
      }
      if (h.style === 'sweep') {
        a += h.turn * Math.sin(t * 9) * 0.4;
        x += h.reach * (t - 0.5) * 2;
      }
      h.gx = clamp(x, 4, GW - 4);
      h.gy = clamp(y, 4, FLOOR - 0.5);
      // tay không nhảy cóc: mỗi khung đi tối đa 5 ô
      const px = h.px === undefined ? h.gx : h.px,
        py = h.py === undefined ? h.gy : h.py,
        d = Math.hypot(h.gx - px, h.gy - py),
        k = d > 5 ? 5 / d : 1;
      h.px = px + (h.gx - px) * k;
      h.py = py + (h.gy - py) * k;
      ops.push(['hold', w.id, [h.k, h.px, h.py, C.wrapAngle(a), h.muscle, h.two, h.face]]);
    }
    return ops;
  };
}

// ---------------------------------------------------------------- ghi
function record(name, plan, seed) {
  newWorld(seed);
  const drive = driver(plan, seed),
    w = new Writer(),
    st = new Writer(),
    seen = {};
  for (const c of 'BGW1') w.u8(c.charCodeAt(0));
  w.str(name);
  w.i32(seed);
  w.i32(plan.frames);
  for (let f = 0; f < plan.frames; f++) {
    const ops = drive(f);
    w.u8(ops.length);
    for (const [op, id, v] of ops) {
      w.u8(NAMES.indexOf(op));
      w.i32(id);
      w.u8(v.length);
      for (const x of v) w.f64(x);
      const o = ON_WEAPON.includes(op) ? WE.find(id) : null;
      if (ON_WEAPON.includes(op) && !o) continue; // vừa vỡ trong chính khung này
      OPS[op](o, v);
    }
    WE.step(DT);
    W.step(DT);
    st.n = 0;
    writeLab(st);
    w.i32(hashBytes(st.bytes()) | 0);
    for (const o of WE.list) seen[o.state] = (seen[o.state] || 0) + 1;
    if (DUMP === name + '@' + f) {
      st.n = 0;
      st.log = [];
      writeLab(st);
      fs.writeFileSync(path.join(OUT, name + '.js.txt'), st.log.join('\n') + '\n');
      st.log = null;
    }
  }
  const gz = zlib.gzipSync(Buffer.from(w.bytes()), { level: 6 });
  fs.writeFileSync(path.join(OUT, name + '.trace.gz'), gz);
  const s = WE.stats;
  console.log(
    `${name.padEnd(18)} ${plan.frames} khung · ${(gz.length / 1024).toFixed(0)} KB · rèn ${s.forged} đòn ${s.strikes} trúng ${s.hits} cắm ${s.lodges}` +
      ` đỡ ${s.clashes} chặt ${s.terrainCut} mẻ ${s.chips} gãy ${s.breaks} · ${Object.entries(seen)
        .map(([k, v]) => k + ' ' + v)
        .join(', ')}`,
  );
}
const only = new RegExp(process.argv[2] || '.');
for (const k in PLANS)
  for (let s = 1; s <= SEEDS; s++) {
    const name = `weapon-${k}-${s}`;
    if (only.test(name)) record(name, PLANS[k], s);
  }

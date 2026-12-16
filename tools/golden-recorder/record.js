// Ghi vết mẫu từ bản JS. Mỗi khung ghi: phần trạng thái bị sửa từ ngoài, phím và chuột, mã băm của từng phần trạng thái.
// Bản C# phát lại đúng đầu vào đó và so mã băm sau từng khung (Packages/com.battlegame.tests/Tests/GoldenTests.cs).
//
//   node tools/golden-recorder/record.js                 ghi lại toàn bộ vào dotnet/golden
//   node tools/golden-recorder/record.js bots            chỉ các vết có tên khớp biểu thức
//   OUT=/tmp/v DUMP=bots-elem-1@600 node …/record.js bots-elem-1
//                                                        ghi thêm trạng thái dạng chữ ở khung 600 để so với "Battle.Tests dump"
//                                                        (trận boss: khung -1 là trạng thái lúc vừa dựng)
//   DETAIL=1 … record.js boss-nhen                        vết boss ghi mã băm từng phần, để biết lệch ở đâu
'use strict';
const fs = require('fs'),
  path = require('path'),
  zlib = require('zlib');
const { load } = require('./load.js'),
  { Writer, hashBytes, makeState, ARRAYS, SECTIONS, BOSSES } = require('./state.js'),
  { pow } = require('./pow.js');
const OUT = process.env.OUT || path.join(__dirname, '..', '..', 'dotnet', 'golden');
fs.mkdirSync(OUT, { recursive: true });
const CHAR = ['viem', 'lam', 'thach', 'phong', 'diep', 'bia'];

const E = load({ math: { pow }, bosses: true });
const { PX, FT, SK, GM, BE, BP } = E,
  DT = PX.DT,
  St = makeState(E);
GM.testing = true;
const rng = seed => {
  let a = seed | 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
};
const same = (a, b) => a.length === b.length && Buffer.compare(a, b) === 0;

class Recorder {
  constructor(name) {
    this.name = name;
    this.w = new Writer();
    this.frames = 0;
    this.prevObj = null;
    this.prevArr = St.arrays().map(a => new a.constructor(a.length));
    this.ptr = new Map();
    this.body = [];
    this.patches = 0;
    this.dump = null;
    this.boss = false;
    this.setup = null;
  }
  // trận boss: bản C# tự dựng lại từ đầu (seed, boss, độ khó, nhân vật) rồi so ngay trạng thái ban đầu
  fromScratch(setup) {
    const w = new Writer(),
      str = s => {
        const b = Buffer.from(s, 'utf8');
        w.i32(b.length);
        for (const c of b) w.u8(c);
      };
    str(setup.boss);
    str(setup.diff);
    str(setup.me);
    w.i32(setup.seed);
    w.u8((setup.pilot ? 1 : 0) | (setup.bot ? 2 : 0) | (setup.immortal ? 4 : 0) | (DETAIL ? 8 : 0));
    this.boss = true;
    this.prevObj = this.hashes(w);
    St.arrays().forEach((a, k) => this.prevArr[k].set(a));
    this.ptr = new Map(PX.players.filter(p => p.hand).map(p => [p, [p.hand.mx, p.hand.my]]));
    this.setup = Buffer.from(w.bytes());
    if (this.dumpAt === -1) this.writeDump(-1);
  }
  writeDump(frame) {
    for (const s of this.boss ? [...SECTIONS, 'boss'] : SECTIONS)
      fs.writeFileSync(path.join(OUT, this.name + '.' + frame + '.' + s + '.js.txt'), St.writeSection(s, true).join('\n') + '\n');
    St.arrays().forEach((a, k) => {
      const w = a.length === PX.GW * PX.GH ? PX.GW : 1,
        lines = [];
      for (let i = 0; i < a.length; i++) if (a[i]) lines.push((w > 1 ? (i % w) + ',' + Math.floor(i / w) : i) + '=' + a[i]);
      fs.writeFileSync(path.join(OUT, this.name + '.' + frame + '.' + ARRAYS[k] + '.js.txt'), lines.join('\n') + '\n');
    });
  }
  // mã băm từng phần; trận boss thêm phần của boss, và gộp tất cả thành một số cho gọn (DETAIL=1 thì ghi riêng từng phần để dò lỗi)
  hashes(w) {
    const obj = St.objects(),
      all = [...obj.map(hashBytes), ...St.arrayHashes()];
    if (this.boss) all.push(hashBytes(St.writeSection('boss')));
    if (this.boss && !DETAIL) w.i32(all.reduce((h, v) => Math.imul(h ^ v, 0x01000193), 0x811c9dc5 | 0));
    else for (const h of all) w.i32(h | 0);
    return obj;
  }
  // gọi sau khi mọi sự kiện ngoài đã chạy, trước step
  before(commands) {
    const w = new Writer(),
      hands = PX.players.filter(p => p.hand),
      now = hands.map(p => [p.hand.mx, p.hand.my]);
    hands.forEach(p => {
      const o = this.ptr.get(p);
      if (o) {
        p.hand.mx = o[0];
        p.hand.my = o[1];
      }
    });
    const obj = St.objects();
    hands.forEach((p, k) => {
      p.hand.mx = now[k][0];
      p.hand.my = now[k][1];
    });
    const objPatch = !this.prevObj || obj.some((b, k) => !same(b, this.prevObj[k]));
    const arrs = St.arrays(),
      diff = [];
    arrs.forEach((a, k) => {
      const o = this.prevArr[k];
      if (same(St.bytesOf(a), St.bytesOf(o))) return;
      const ch = [];
      for (let i = 0; i < a.length; i++) if (a[i] !== o[i]) ch.push(i);
      diff.push([k, ch, a]);
    });
    w.u8((objPatch ? 1 : 0) | (diff.length ? 2 : 0) | (commands && commands.length ? 4 : 0));
    if (objPatch) {
      this.patches++;
      const full = St.objects();
      for (const b of full) {
        w.i32(b.length);
        w.need(b.length);
        new Uint8Array(w.buf, w.n, b.length).set(b);
        w.n += b.length;
      }
    }
    if (diff.length) {
      w.u8(diff.length);
      for (const [k, ch, a] of diff) {
        w.u8(k);
        w.i32(ch.length);
        const sz = a.BYTES_PER_ELEMENT;
        for (const i of ch) {
          w.i32(i);
          if (sz === 1) w.u8(a[i]);
          else if (sz === 2) {
            w.need(2);
            w.dv.setUint16(w.n, a[i], true);
            w.n += 2;
          } else w.f32(a[i]);
        }
      }
    }
    this.cur = w;
    this.commands = commands || [];
  }
  // sau step: ghi ý định đã dùng, lệnh tay và mã băm (trận boss: thêm lệnh thử nghiệm và ý định của người lái)
  after(keys, ops, pilot) {
    const w = this.cur,
      act = PX.players.map((p, n) => [p, n + 1]).filter(([p]) => !p.isBot);
    w.u8(act.length);
    for (const [p, n] of act) {
      const i = p.inp || {},
        H = p.hand;
      w.u8(n);
      w.u8((i.left ? 1 : 0) | (i.right ? 2 : 0) | (i.jump ? 4 : 0) | (i.up ? 8 : 0));
      w.f64(H ? H.mx : 0);
      w.f64(H ? H.my : 0);
      w.f64(H ? H.r : 0);
      const k = keys && keys.player === p ? keys : {};
      w.u8((k.melee ? 1 : 0) | (k.mobility ? 2 : 0) | (k.fastMana ? 4 : 0));
      w.u8(k.swap ? CHAR.indexOf(k.swap) + 1 : 0);
    }
    if (this.commands.length) {
      w.u8(this.commands.length);
      for (const c of this.commands) {
        w.u8(PX.players.indexOf(c.p) + 1);
        w.u8(c.op);
        w.f64(c.x);
        w.f64(c.y);
      }
    }
    if (this.boss) {
      w.u8(ops.length);
      for (const [op, v] of ops) {
        w.u8(op);
        w.f64(v);
      }
      w.bool(!!pilot);
      if (pilot) {
        for (const k of ['dirX', 'dirY', 'aimX', 'aimY', 'handR']) w.f64(pilot[k]);
        w.u8((pilot.lmb ? 1 : 0) | (pilot.rmb ? 2 : 0) | (pilot.f ? 4 : 0) | (pilot.shift ? 8 : 0) | (pilot.cancelled ? 16 : 0));
      }
    }
    this.prevObj = this.hashes(w);
    St.arrays().forEach((a, k) => this.prevArr[k].set(a));
    this.ptr = new Map(PX.players.filter(p => p.hand).map(p => [p, [p.hand.mx, p.hand.my]]));
    this.body.push(Buffer.from(w.bytes()));
    this.frames++;
    if (this.dumpAt === this.frames - 1) this.writeDump(this.frames - 1);
  }
  save() {
    const h = new Writer();
    for (const c of this.boss ? 'BGB1' : 'BGT1') h.u8(c.charCodeAt(0));
    const nm = Buffer.from(this.name, 'utf8');
    h.i32(nm.length);
    for (const b of nm) h.u8(b);
    h.i32(this.frames);
    const raw = Buffer.concat([Buffer.from(h.bytes()), ...(this.setup ? [this.setup] : []), ...this.body]),
      gz = zlib.gzipSync(raw, { level: 6 });
    fs.writeFileSync(path.join(OUT, this.name + '.trace.gz'), gz);
    return { raw: raw.length, gz: gz.length };
  }
}
function resetWorld(seed) {
  PX.seedRng(seed);
  Object.assign(PX.SIM, { gravity: true, heat: true, structure: true, speed: 1, paused: false });
  PX.frame = 0;
  PX.upd.fill(0);
  PX.nextChunkId = 1;
  PX.lastStructFrame = 0;
  PX.urgent = false;
  PX.loadDirty = false;
  GM.state = 'fight';
  PX.load.fill(0);
  PX.hang.fill(0);
  PX.gnd.fill(0);
  PX.hitstop = 0;
  SK.slowmo = 0;
  GM.sbDummy = null;
  SK.free.player = null;
  SK.free.r = 11;
  SK.free.inside = true;
  SK.fxRings = [];
  SK.fxStreaks = [];
  GM.pressed.clear();
  SK.hooks.held.clear();
}
const DETAIL = !!process.env.DETAIL; // vết boss: ghi mã băm riêng từng phần
const DUMP = process.env.DUMP ? process.env.DUMP.split('@') : null; // DUMP=tên@khung → ghi chữ từng phần để so
const finish = (R, extra) => {
  const s = R.save();
  console.log(
    R.name.padEnd(28),
    String(R.frames).padStart(5),
    'khung ·',
    String(R.patches).padStart(3),
    'lần sửa ngoài ·',
    (s.gz / 1024).toFixed(0).padStart(5),
    'KB',
    extra || '',
  );
};
const open = name => {
  const R = new Recorder(name);
  if (DUMP && DUMP[0] === name) R.dumpAt = +DUMP[1];
  return R;
};

function traceTest(def, k) {
  GM.mode = 'sandbox';
  resetWorld(1001 + k);
  GM.loadPreset(def.scene || 'empty');
  PX.players = [];
  const c = {};
  def.setup(c);
  const R = open('test-' + def.id);
  for (let f = 0; f < def.duration; f++) {
    GM.fireTestEvents(def, c, f);
    const fp = SK.free.player;
    if (fp && fp.hand) {
      fp.hand.mx = SK.free.mx;
      fp.hand.my = SK.free.my;
      fp.hand.r = SK.free.r;
    }
    R.before();
    GM.step(DT);
    R.after();
    if (def.sample) def.sample(c, f);
  }
  for (const p of PX.players) if (p.hand) SK.letGo(p, true);
  for (let f = 0; f < 120; f++) {
    R.before();
    GM.step(DT);
    R.after();
  } // để cảnh lắng xuống
  let phys = null;
  try {
    phys = def.verify(c);
  } catch (e) {
    phys = { pass: false, detail: String(e) };
  }
  finish(R, phys.pass ? '' : '(bài gốc không đạt)');
}
// trận bot: chars, map; mọi võ sĩ "bất tử" (dummy) để trận kéo dài nếu immortal
function traceBots(name, { seed, map, chars, frames, immortal, teams }) {
  GM.mode = 'auto4';
  resetWorld(seed);
  GM.buildFreeArena(map);
  PX.clearDynamic();
  const xs = chars.length === 4 ? [36, 156, 315, 435] : chars.length === 2 ? [120, 360] : [40, 120, 200, 280, 360, 440];
  PX.players = chars.map((id, k) => GM.freeBot(id, xs[k], k < chars.length / 2 ? 1 : -1, teams ? k % 2 : k, k, '#fff'));
  if (immortal) for (const p of PX.players) p.dummy = true;
  PX.players.forEach(FT.pickBotTarget);
  const R = open(name);
  for (let f = 0; f < frames; f++) {
    R.before();
    GM.step(DT);
    R.after();
  }
  finish(R, 'sát thương ' + PX.players.map(p => p.taken.toFixed(0)).join('/'));
}
// người chơi bấm loạn: chuột trái/phải, F, Shift, đổi hệ, cỡ tay; đối thủ là bot
function traceHuman(name, { seed, map, me, foes, frames, immortal = true, swap = false, fastMana = true }) {
  const free = SK.free,
    r = rng(seed * 7919 + 17);
  GM.mode = 'free';
  resetWorld(seed);
  Object.assign(free, { charId: me, map, fastMana });
  GM.buildFreeArena(map);
  PX.clearDynamic();
  const p = GM.standOnGround(FT.makeFighter(me, 150, 1, { team: 0, slotIdx: 0, dummy: immortal }));
  SK.makeHand(p, { r: free.r });
  free.player = p;
  const bots = foes.map((id, k) => {
    if (id === 'bia') {
      const d = GM.standOnGround(FT.makeFighter('bia', 250 + k * 60, -1, { team: 1, dummy: true, script: GM.idle }));
      return d;
    }
    const b = GM.freeBot(id, 260 + k * 70, -1, k + 1, k + 1, '#fff');
    b.dummy = immortal;
    return b;
  });
  PX.players = [p, ...bots];
  bots.forEach(b => b.isBot && FT.pickBotTarget(b));
  p.opponent = bots[0];
  const R = open(name);
  let tx = 200,
    ty = 200,
    spd = 4,
    retarget = 0,
    btn = [0, 0],
    moveT = 0,
    held = SK.hooks.held;
  free.mx = 180;
  free.my = 205;
  for (let f = 0; f < frames; f++) {
    if (--retarget <= 0) {
      // điểm chuột muốn tới: đất dưới chân, đối thủ, khối đang bay, hoặc ngẫu nhiên
      const q = r(),
        o = bots[Math.floor(r() * bots.length)],
        ch = PX.chunks.find(c => !c.dead);
      if (q < 0.3) {
        tx = p.x + (r() - 0.5) * 120;
        ty = PX.surfaceBelow(Math.max(5, Math.min(474, Math.round(tx))), Math.round(p.y) - 30) + r() * 8;
      } else if (q < 0.6) {
        tx = o.x + 4 + (r() - 0.5) * 20;
        ty = o.y + 9 + (r() - 0.5) * 14;
      } else if (q < 0.75 && ch) {
        const c = PX.chunkCenter(ch);
        tx = c.x;
        ty = c.y;
      } else {
        tx = p.x + (r() - 0.5) * 360;
        ty = p.y + (r() - 0.6) * 200;
      }
      spd = r() < 0.3 ? 30 : 2 + r() * 10;
      retarget = 6 + Math.floor(r() * 40);
    }
    const dx = tx - free.mx,
      dy = ty - free.my,
      d = Math.hypot(dx, dy);
    if (d > 0) {
      const k = Math.min(1, spd / d);
      free.mx = Math.floor(free.mx + dx * k);
      free.my = Math.floor(free.my + dy * k);
    }
    if (--moveT <= 0) {
      held.clear();
      const q = r();
      if (q < 0.3) held.add('KeyA');
      else if (q < 0.6) held.add('KeyD');
      if (r() < 0.15) held.add('KeyW');
      moveT = 10 + Math.floor(r() * 50);
    }
    if (r() < 0.02) GM.pressed.add('KeyW');
    const keys = { player: p, fastMana },
      cmds = [];
    if (r() < 0.03) {
      GM.pressed.add('KeyF');
      keys.melee = true;
    }
    if (r() < 0.012) {
      GM.pressed.add('ShiftLeft');
      keys.mobility = true;
    }
    if (r() < 0.02) SK.setHandRadius(free.r + (r() < 0.5 ? 1 : -1) * (1 + Math.floor(r() * 3)));
    if (swap && r() < 0.006) {
      const n = Math.floor(r() * 5);
      GM.pressed.add('Digit' + (n + 1));
      keys.swap = CHAR[n];
    }
    for (const b of [0, 1]) {
      if (btn[b] > 0) {
        if (--btn[b] === 0) cmds.push({ p, op: b ? 4 : 3, x: free.mx, y: free.my });
      } else if (r() < 0.035) {
        btn[b] = 3 + Math.floor(r() * (r() < 0.5 ? 12 : 90));
        cmds.push({ p, op: b ? 2 : 1, x: free.mx, y: free.my });
      }
    }
    R.before(cmds);
    for (const c of cmds) (c.op <= 2 ? SK.pressHand : SK.releaseHand)(c.p, c.op === 1 || c.op === 3 ? 0 : 2);
    GM.step(DT);
    R.after(keys);
  }
  finish(R, 'mình nhận ' + p.taken.toFixed(0) + ' · địch ' + bots.map(b => b.taken.toFixed(0)).join('/'));
}

// trận đánh boss. style: 'human' bấm loạn · 'show' bấm loạn và ép boss ra đủ mọi đòn · 'grab' như show nhưng tay cứ chụp vào khối
// boss đang cầm để giằng co · 'knock' ép đủ mọi đòn, xen đòn nặng đủ năm hệ và đá chắn trước mặt · 'idle' đứng yên · 'bot' bot đánh
// boss · 'pilot' người lái boss bấm loạn · 'drive' người lái giữ nút, vẩy tay, nhắm vào gỗ đá quanh boss · 'tap' như drive nhưng hay
// bấm thêm nút phải giữa đòn
const BTN = ['lmb', 'rmb', 'f', 'shift'],
  POUR = ['WATER', 'LAVA', 'FIRE', 'GRAVEL'],
  BLOW = ['earth', 'wind', 'water', 'fire', 'neutral'];
const OPS = [
  (b, v) => (b.hp = b.maxHp * v),
  b => BE.debug.cutLimb(b),
  b => BE.debug.cutToDrop(b),
  b => BE.debug.regrowAll(b),
  (b, v) => BE.trigger(b, Object.keys(b.boss.def.moves)[v]),
  // đổ một thứ (POUR) vào khối boss đang giữ, không giữ gì thì vào giữa thân
  (b, v) => {
    const held = PX.chunks.filter(c => !c.dead && c.heldBy === b),
      at = held.length ? PX.chunkCenter(held[PX.frame % held.length]) : { x: b.x + b.w / 2, y: b.y + b.h / 2 };
    SK.runVerbs({ spawn: { m: POUR[v], count: 70, r: 12, place: true, life: [60, 90] } }, at.x, at.y, { silent: true });
  },
  // đặt người chơi sát boss (v = lệch ngang tính từ tâm boss)
  (b, v) => {
    const p = PX.players[0];
    p.x = Math.max(8, Math.min(PX.GW - 8 - p.w, b.x + b.w / 2 + v - p.w / 2));
    p.y = Math.max(8, b.y + b.h / 2 - p.h / 2);
    p.vx = p.vy = 0;
  },
  // đá hiện ra ngay trước mặt boss theo chiều nó đang chạy, cách tâm v ô
  (b, v) => {
    const x = b.x + b.w / 2 + (b.vx >= 0 ? v : -v);
    SK.runVerbs({ spawn: { m: 'STONE', count: 400, r: 13, place: true } }, x, b.y + b.h / 2, { silent: true });
  },
  // một đòn nặng hệ BLOW[v]
  (b, v) => FT.hitFighter(b, { damage: 16, element: BLOW[v], kx: 150, ky: -60, stun: 0.3 }),
  // bụng Cóc: v = loại × 1000 + lượng (0 nước, 1 lửa, 2 đá)
  (b, v) => (b.boss.toad[['water', 'fire', 'stone'][Math.floor(v / 1000)]] = v % 1000),
  // nung mọi khối boss đang cầm lên v độ
  (b, v) =>
    PX.chunks.forEach(c => {
      if (c.dead || c.heldBy !== b) return;
      c.hot = v;
      c.hz.fill(v);
    }),
  // lửa bám vào sườn boss, cách tâm v ô
  (b, v) =>
    SK.runVerbs(
      { heat: { r: 13, amount: 230 }, spawn: { m: 'FIRE', count: 120, r: 13, place: true, life: [60, 90] } },
      b.x + b.w / 2 + v,
      b.y + b.h / 2 + 37,
      { silent: true },
    ),
  // nung gối của chân đầu tiên còn sống (v = 0) hay gốc các chân quanh Lõi (v = 1)
  (b, v) => {
    const l = b.boss.support.flatMap(G => G.limbs).find(q => q.alive);
    if (v) SK.runVerbs({ heat: { r: 16, amount: 130 } }, b.x + b.w / 2, b.y + b.h / 2, { silent: true });
    else if (l) SK.runVerbs({ heat: { r: 9, amount: 130 }, spawn: { m: 'FIRE', count: 60, r: 9, place: true, life: [60, 90] } }, l.kneeX, l.kneeY, { silent: true });
  },
  // đốt người chơi v giây
  (b, v) => FT.applyStatus(PX.players[0], 'burning', v),
];
// vết "quirk": dựng đúng những tình huống hiếm mà bấm loạn không gặp
const every = (from, to, step, f) => {
  const s = [];
  for (let k = from; k < to; k += step) s.push(...f(k));
  return s;
};
// nhện do kịch bản lái, mỗi 200 khung một lượt: trói rồi quật, trói rồi bọc kén, trói rồi thả ngay, giữ tới hết giờ; nắm trụ gỗ rồi ném
const spiderPilot = (f, b, p, pilot) => {
  const t = f % 200,
    n = Math.floor(f / 200) % 5,
    until = [112, 146, 96, 190, 90][n],
    cx = b.x + b.w / 2,
    cy = b.y + b.h / 2;
  pilot.handR = 14;
  pilot.f = n < 4 && t >= 30 && t < until;
  pilot.lmb = n === 4 && t >= 8 && t < until;
  if (n === 4) {
    if (t === 1) {
      // trụ gỗ gần nhất trong tầm tay
      let best = 1e9;
      for (let y = 20; y < PX.GH - 20; y += 2)
        for (let x = 20; x < PX.GW - 20; x += 2) {
          const d = Math.hypot(x - cx, y - cy);
          if (d < 30 || d > 140 || d > best || PX.grid[y * PX.GW + x] !== PX.MAT.WOOD) continue;
          best = d;
          pilot.aimX = x;
          pilot.aimY = y;
        }
    }
    if (t >= 50) pilot.aimX += 1;
    if (t >= until - 5 && t <= until) pilot.aimX += 22;
  } else if (t < 78) {
    pilot.aimX = p.x + p.w / 2;
    pilot.aimY = p.y + p.h / 2;
  } else if (n === 0 && t >= until - 6 && t <= until) pilot.aimX += 24;
  else if (t < until - 6) {
    pilot.aimX = cx + 40;
    pilot.aimY = cy + 40;
  }
};
const QUIRKS = {
  'nhen-re-co-thu': [
    {
      me: 'thach',
      style: 'knock',
      frames: 2400,
      script: [
        [40, 4, 2], // khiên đá, để yên: giữ đủ lâu rồi ném
        ...[[400, 4, 2], [445, 10, 255], [455, 10, 255], [465, 10, 255]], // khiên đá bị nung: đánh rơi
        ...[[700, 12, 0], [703, 12, 0], [706, 12, 0], [760, 12, 1], [764, 12, 1]], // chân cháy: nhựa dập lửa; gốc chân không nóng lên
        ...every(900, 2300, 220, f => [[f + 1, 4, 4], ...[0, 10, 20, 28, 34].map(d => [f + d, 6, 22]), [f + 96, 13, 2]]), // trói, bọc kén, rồi lửa đốt kén
      ],
    },
    { me: 'phong', style: 'scripted', frames: 2400, steer: spiderPilot, script: every(0, 2400, 200, f => [4, 16, 28, 40, 52, 60, 66].map(d => [f + d, 6, 24])) },
    { me: 'thach', style: 'grab', frames: 1500, script: every(40, 1480, 180, f => [[f, 4, 2], ...[30, 42, 54, 66, 78, 90].map(d => [f + d, 6, 30])]) },
  ],
  'coc-hut-khi-ap': {
    me: 'phong',
    style: 'knock',
    frames: 3400,
    script: [
      ...[[40, 4, 0], [64, 6, -14]], // hút, người sát mồm: ngậm đủ giờ rồi nhổ
      ...[[260, 9, 40], [260, 9, 1040]], // nước gặp lửa trong bụng: nổ hơi
      ...[[1000, 4, 0], [1024, 6, -14], [1050, 9, 40], [1050, 9, 1040]], // nổ hơi lúc đang ngậm người
      ...[[1800, 9, 2100], [1804, 8, 0]], // bụng đầy đá mà ăn đòn nặng: lật
      ...[[2440, 0, 0.28], [2462, 4, 4]], // bão khí áp lúc bụng đầy lửa (đá hút vào thì đổ bớt ra)
      ...every(2436, 2530, 2, f => [[f, 9, 1060], [f, 9, 2000], [f, 9, 0]]),
      ...every(2900, 3380, 90, f => [[f, 9, 0], [f, 9, 1000], [f, 9, 2000], [f + 1, 4, 2], ...[30, 34, 38, 42, 46, 50, 56].map(d => [f + d, 10, 200])]), // gắp đá nung đỏ
    ],
  },
  'cu-thu-co-thanh': {
    me: 'viem',
    style: 'show',
    focus: [56, 37], // tay cứ nhắm vào hai mạn sườn phủ rêu
    frames: 1800,
    script: [[700, 0, 0.6], [1200, 0, 0.25], ...every(40, 1780, 70, f => [[f, 11, -56], [f + 1, 11, 56], [f + 8, 6, (f % 140 ? 1 : -1) * 50]])], // rêu cháy, leo sườn cháy
  },
};
// vết "show": lần lượt ép ra mọi đòn, xen giữa là đổ hai thứ a, b vào boss và kéo người chơi tới sát nó
const showScript = (moves, frames, gap, a, b) => {
  const s = [];
  for (let k = 0; 40 + k * gap < frames; k++) {
    const f = 40 + k * gap;
    s.push([f, 4, k % moves], [f + 12, 6, (k % 5) * 12 - 24]);
    if (k % 3 === 1) s.push([f + 30, 5, a], [f + 64, 5, b]);
    if (k % 3 === 2) s.push([f + 34, 5, b], [f + 38, 5, a]);
  }
  return s;
};
// vết "knock". Mở màn lúc boss còn lành: ba đòn Lửa rồi một đòn Gió (charge = false), hoặc đòn thứ hai của nó đâm vào đá (true).
// Sau đó mỗi giây ép ra một đòn, có đá chắn trước mặt, xen đòn nặng đủ hệ; pha cuối là một đòn Lửa rồi một đòn Đất
const knockScript = (moves, frames, charge) => {
  const s = charge
    ? [[40, 4, 1], ...[79, 81, 83, 85, 87, 89, 91].map(f => [f, 7, 24])]
    : [[40, 8, 3], [56, 8, 3], [72, 8, 3], [86, 8, 1]];
  for (let k = 0; 140 + k * 60 < frames; k++) {
    const f = 140 + k * 60,
      late = f > frames * 0.64;
    s.push([f, 4, k % moves]);
    if (k % moves === 1) s.push([f + 47, 7, 22], [f + 49, 7, 22]);
    else if (late) s.push([f + 10, 8, 3], [f + 24, 8, 0]);
    else if (k % 2) s.push([f + 20, 8, (k >> 1) % 5], [f + 47, 8, ((k >> 1) + 2) % 5]);
    s.push([f + 41, 7, 24], [f + 43, 7, 24], [f + 45, 7, 24]);
  }
  return s;
};
function traceBoss(name, { seed, boss, diff = 'normal', me, style, frames, immortal = true, patient = false, focus = null, steer = null, script = [] }) {
  const free = SK.free,
    held = SK.hooks.held,
    r = rng(seed * 7919 + 17),
    drive = style === 'drive' || style === 'tap',
    bot = style === 'bot' || style === 'pilot' || drive || !!steer;
  GM.mode = 'boss';
  resetWorld(seed);
  Object.assign(free, { charId: me, fastMana: true });
  BP.bind();
  GM.buildFreeArena('bossCave');
  PX.clearDynamic();
  PX.players = [];
  const def = BE.get(boss),
    p = bot ? GM.freeBot(me, 48, 1, 0, 0, '#fff') : GM.standOnGround(FT.makeFighter(me, 48, 1, { team: 0, slotIdx: 0 }));
  if (!bot) {
    SK.makeHand(p, { r: free.r });
    free.player = p;
  }
  const y = def.body.mode === 'hang' ? 40 : PX.surfaceBelow(260, 120) - def.size.h,
    b = BE.spawn(boss, 260 - def.size.w / 2, y, { difficulty: diff });
  FT.link(p, b);
  PX.players = [p, b];
  p.dummy = immortal;
  let pilot = null;
  if (style === 'pilot' || drive || steer) {
    pilot = BE.makeIntent();
    pilot.aimX = b.x + b.w / 2;
    pilot.aimY = b.y + b.h / 2;
    BE.setPilot(b, pilot);
  }
  const R = open(name);
  R.fromScratch({ boss, diff, me, seed, pilot: !!pilot, bot, immortal });
  let tx = 200,
    ty = 180,
    spd = 4,
    retarget = 0,
    moveT = 0,
    mx = 100,
    my = 200;
  const btn = [0, 0, 0, 0],
    grab = style === 'grab',
    hands = style === 'human' || style === 'show' || grab,
    melee = style === 'show' ? 0.12 : 0.03,
    lim = (v, a, b) => Math.max(a, Math.min(b, v)),
    // con trỏ chạy dần tới điểm muốn tới
    point = () => {
      const d = Math.hypot(tx - mx, ty - my);
      if (d > 0) {
        const k = Math.min(1, spd / d);
        mx = Math.floor(mx + (tx - mx) * k);
        my = Math.floor(my + (ty - my) * k);
      }
    },
    aim = () => {
      // thân boss, gối của một chân, khối đang bay, đất dưới chân, hay chỗ bất kỳ
      const q = r(),
        B = b.boss,
        legs = B.support.flatMap(G => G.limbs).filter(l => l.alive),
        ch = PX.chunks.find(c => !c.dead);
      if (focus && q < 0.8) {
        tx = b.x + b.w / 2 + (q < 0.4 ? 1 : -1) * focus[0];
        ty = b.y + b.h / 2 + focus[1];
      } else if (q < 0.35) {
        tx = b.x + b.w / 2 + (r() - 0.5) * 16;
        ty = b.y + b.h / 2 + (r() - 0.5) * 16;
      } else if (q < 0.65 && legs.length) {
        const l = legs[Math.floor(r() * legs.length)];
        tx = l.kneeX + (r() - 0.5) * 8;
        ty = l.kneeY + (r() - 0.5) * 8;
      } else if (q < 0.8 && ch) {
        const c = PX.chunkCenter(ch);
        tx = c.x;
        ty = c.y;
      } else if (q < 0.9) {
        tx = p.x + (r() - 0.5) * 120;
        ty = PX.surfaceBelow(lim(Math.round(tx), 5, 474), Math.round(p.y) - 30) + r() * 8;
      } else {
        tx = p.x + (r() - 0.5) * 360;
        ty = p.y + (r() - 0.6) * 200;
      }
    },
    // người lái boss: con mồi, trụ/đá quanh boss, hay chỗ bất kỳ trong tầm tay
    pilotAim = () => {
      const q = r();
      if (drive && q > (style === 'tap' ? 0.1 : 0.45) && q < 0.8) {
        // một ô gỗ hay đá trong tầm tay
        for (let n = 0; n < 60; n++) {
          const x = Math.round(b.x + (r() - 0.5) * 300),
            y = Math.round(b.y + (r() - 0.35) * 300);
          if (x < 12 || x > PX.GW - 12 || y < 12 || y > PX.GH - 18) continue;
          if (![PX.MAT.WOOD, PX.MAT.STONE].includes(PX.grid[y * PX.GW + x])) continue;
          tx = x;
          ty = y;
          return;
        }
      }
      if (q < 0.5) {
        tx = p.x + p.w / 2 + (r() - 0.5) * 12;
        ty = p.y + p.h / 2 + (r() - 0.5) * 12;
      } else {
        tx = b.x + b.w / 2 + (r() - 0.5) * 300;
        ty = b.y + b.h / 2 + (r() - 0.35) * 220;
      }
    };
  let press = -1,
    left = 0,
    flick = false; // "drive": nút đang giữ, còn giữ mấy khung, có vẩy tay lúc thả không
  for (let f = 0; f < frames; f++) {
    const ops = script.filter(o => o[0] === f).map(o => [o[1], o[2] || 0]),
      cmds = [],
      keys = { player: p, fastMana: true };
    if (hands || (pilot && !steer)) {
      if (--retarget <= 0) {
        if (pilot) pilotAim();
        else aim();
        spd = r() < 0.3 ? 30 : 2 + r() * 10;
        retarget = 6 + Math.floor(r() * 40);
      }
      if (drive && flick && left === 6) {
        // vẩy tay ngay trước lúc thả
        tx = mx + (r() < 0.5 ? -170 : 170);
        ty = my - 60 + r() * 120;
        spd = 24;
        retarget = 9;
      }
      const prize = grab && PX.chunks.find(c => !c.dead && (c.heldBy === b || (c.tug && (c.tug.a === b || c.tug.b === b))));
      if (prize) {
        const c = PX.chunkCenter(prize);
        tx = c.x;
        ty = c.y;
        spd = 30;
      }
      point();
      if (prize && btn[0] === 0 && Math.hypot(tx - mx, ty - my) < 8) {
        // tới nơi thì chụp và giữ lâu
        btn[0] = 40 + Math.floor(r() * 90);
        cmds.push({ p, op: 1, x: mx, y: my });
      }
    }
    if (hands) {
      free.mx = mx;
      free.my = my;
      if (--moveT <= 0) {
        // chạy về phía boss hoặc lang thang; bị trói thì đổi phím liên tục
        held.clear();
        const q = r(),
          near = b.x > p.x ? 'KeyD' : 'KeyA';
        if (q < 0.45) held.add(near);
        else if (q < 0.6) held.add('KeyA');
        else if (q < 0.75) held.add('KeyD');
        if (r() < 0.2) held.add('KeyW');
        moveT = !patient && Object.keys(p.status).some(k => /Ken|Nuot/.test(k)) ? 3 : 10 + Math.floor(r() * 40);
      }
      if (r() < 0.03) GM.pressed.add('KeyW');
      if (r() < melee) {
        GM.pressed.add('KeyF');
        keys.melee = true;
      }
      if (r() < 0.015) {
        GM.pressed.add('ShiftLeft');
        keys.mobility = true;
      }
      if (r() < 0.02) SK.setHandRadius(free.r + (r() < 0.5 ? 1 : -1) * (1 + Math.floor(r() * 3)));
      for (const k of [0, 1]) {
        if (btn[k] > 0) {
          if (--btn[k] === 0) cmds.push({ p, op: k ? 4 : 3, x: free.mx, y: free.my });
        } else if (r() < 0.045) {
          btn[k] = 3 + Math.floor(r() * (r() < 0.5 ? 12 : 80));
          cmds.push({ p, op: k ? 2 : 1, x: free.mx, y: free.my });
        }
      }
    }
    R.before(cmds);
    for (const [op, v] of ops) OPS[op](b, v);
    if (steer) steer(f, b, p, pilot);
    else if (pilot) {
      if (--moveT <= 0) {
        pilot.dirX = Math.floor(r() * 3) - 1;
        pilot.dirY = Math.floor(r() * 3) - 1;
        moveT = 10 + Math.floor(r() * 60);
      }
      pilot.aimX = mx;
      pilot.aimY = my;
      if (r() < 0.02) pilot.handR = 6 + Math.floor(r() * 15);
      if (drive) {
        if (press < 0 && r() < 0.15) {
          press = style === 'tap' && r() < 0.6 ? 0 : Math.floor(r() * 4);
          left = 3 + Math.floor(r() * (r() < 0.4 ? 20 : 120));
          flick = r() < 0.5;
        }
        if (press >= 0) pilot[BTN[press]] = --left > 0;
        if (press >= 0 && left <= 0) press = -1;
        if (press !== 1) pilot.rmb = press >= 0 && r() < (style === 'tap' ? 0.08 : 0.02); // bấm thêm nút phải trong lúc đang giữ nút khác
      } else BTN.forEach((n, k) => {
        if (btn[k] > 0) pilot[n] = --btn[k] > 0;
        else if (r() < 0.02) {
          btn[k] = 2 + Math.floor(r() * (r() < 0.4 ? 10 : 100));
          pilot[n] = true;
        }
      });
      pilot.cancel = pilot.cancelled = r() < 0.004;
    }
    for (const c of cmds) (c.op <= 2 ? SK.pressHand : SK.releaseHand)(c.p, c.op === 1 || c.op === 3 ? 0 : 2);
    GM.step(DT);
    R.after(keys, ops, pilot);
  }
  finish(R, 'mình nhận ' + p.taken.toFixed(0) + ' · boss ' + b.taken.toFixed(0) + ' · pha ' + (b.boss.phase ? b.boss.phase.id : 'đầu'));
}

const only = process.argv[2] ? new RegExp(process.argv[2]) : null,
  run = (n, fn) => {
    if (!only || only.test(n)) fn();
  };
GM.TESTS.forEach((t, k) => {
  if (t.group !== 'S') run('test-' + t.id, () => traceTest(t, k));
}); // S = boss nhúng đời cũ, không chuyển
const B = [
  ['bots-elem-1', { seed: 11, map: 'elem', chars: ['viem', 'lam', 'thach', 'phong'], frames: 2400 }],
  ['bots-lab-2', { seed: 22, map: 'lab', chars: ['diep', 'viem', 'lam', 'thach'], frames: 2400 }],
  ['bots-arena-3', { seed: 33, map: 'arena', chars: ['diep', 'phong', 'thach', 'lam'], frames: 2400, immortal: true }],
  [
    'bots-cave-4',
    { seed: 44, map: 'bossCave', chars: ['thach', 'thach', 'diep', 'diep'], frames: 2400, immortal: true, teams: true },
  ],
  [
    'bots-6-5',
    { seed: 55, map: 'elem', chars: ['viem', 'lam', 'thach', 'phong', 'diep', 'thach'], frames: 3600, immortal: true },
  ],
  ['bots-duel-6', { seed: 66, map: 'arena', chars: ['thach', 'phong'], frames: 1800, immortal: true }],
];
for (const [n, o] of B) run(n, () => traceBots(n, o));
const maps = ['elem', 'arena', 'lab', 'bossCave'];
let s = 100;
for (const me of ['thach', 'lam', 'viem', 'phong', 'diep'])
  for (let v = 0; v < (me === 'diep' ? 8 : 4); v++) {
    const n = 'human-' + me + '-' + v,
      o = {
        seed: ++s,
        map: maps[v % 4],
        me,
        foes: v % 4 === 0 ? ['bia'] : v % 4 === 1 ? ['thach'] : v % 4 === 2 ? ['viem', 'phong'] : ['thach', 'lam', 'diep'],
        frames: 1500,
      };
    run(n, () => traceHuman(n, o));
  }
for (let v = 0; v < 4; v++) {
  const n = 'human-swap-' + v,
    o = { seed: ++s, map: maps[v], me: 'thach', foes: ['thach', 'diep'], frames: 2400, swap: true, fastMana: v % 2 === 0 };
  run(n, () => traceHuman(n, o));
}
// boss: mỗi con hai mươi trận (ba con có thêm vết "quirk"), qua đủ ba pha (ép máu xuống 62 % rồi 28 %), có cả chặt chân cho rơi, ép ra đủ mọi đòn và giằng co
const HEROES = ['thach', 'lam', 'viem', 'phong', 'diep'];
BOSSES.forEach((boss, n) => {
  if (!BE.get(boss)) return;
  const short = boss.split('-').slice(0, 2).join('-'),
    phases = F => [
      [Math.floor(F * 0.3), 0, 0.62],
      [Math.floor(F * 0.62), 0, 0.28],
    ],
    go = (k, o) => run('boss-' + short + '-' + o.style + '-' + k, () => traceBoss('boss-' + short + '-' + o.style + '-' + k, { seed: 5000 + n * 100 + k, boss, ...o }));
  go(0, { me: 'thach', style: 'idle', frames: 1500, script: [...phases(1500), [300, 2], [900, 2]] });
  for (let k = 0; k < 5; k++)
    go(1 + k, { me: HEROES[(k + n) % 5], style: 'human', frames: 1800, diff: k % 2 ? 'hard' : 'normal', script: [...phases(1800), [700, 1], [1300, 2]] });
  for (let k = 0; k < 2; k++)
    go(6 + k, { me: HEROES[(k * 2 + n + 1) % 5], style: 'bot', frames: 1800, diff: k ? 'hard' : 'normal', script: phases(1800) });
  for (let k = 0; k < 2; k++)
    go(8 + k, { me: HEROES[(k * 3 + n + 2) % 5], style: 'pilot', frames: 1800, script: [...phases(1800), [1000, 1]] });
  const moves = Object.keys(BE.get(boss).moves).length,
    F = moves * 3 * 120;
  ['phong', 'lam', 'viem'].forEach((me, k) =>
    go(10 + k, {
      me,
      style: 'show',
      frames: F,
      diff: k % 2 ? 'hard' : 'normal',
      patient: k === 0,
      script: [...phases(F), ...showScript(moves, F, 120, 1 + k, k === 2 ? 1 : 0)],
    }),
  );
  for (let k = 0; k < 2; k++)
    go(15 + k, { me: k ? 'diep' : 'thach', style: 'grab', frames: moves * 240, diff: k ? 'hard' : 'normal', script: [...phases(moves * 240), ...showScript(moves, moves * 240, 120, 3, 3)] });
  for (let k = 0; k < 2; k++)
    go(17 + k, { me: 'phong', style: 'knock', frames: moves * 300, diff: k ? 'hard' : 'normal', script: [...phases(moves * 300), ...knockScript(moves, moves * 300, k === 1)] });
  go(19, { me: 'lam', style: 'tap', frames: 2400, script: phases(2400) });
  [QUIRKS[boss] || []].flat().forEach((q, k) => {
    const name = 'boss-' + short + '-quirk-' + (20 + k);
    run(name, () => traceBoss(name, { seed: 5020 + n * 100 + k, boss, ...q }));
  });
  for (let k = 0; k < 2; k++)
    go(13 + k, { me: HEROES[(k * 2 + n + 4) % 5], style: 'drive', frames: 2400, diff: k ? 'hard' : 'normal', script: [...phases(2400), [1300, 1]] });
});

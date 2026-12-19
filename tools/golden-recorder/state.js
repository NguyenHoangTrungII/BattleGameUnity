// Ghi trạng thái mô phỏng JS theo đúng định dạng mà các module C# tự ghi (StateWriter). Mọi số: little-endian, -0 → 0, NaN chuẩn hoá.
'use strict';
class Writer {
  constructor() {
    this.buf = new ArrayBuffer(1 << 20);
    this.dv = new DataView(this.buf);
    this.n = 0;
    this.log = null;
    this.path = [];
  }
  need(k) {
    if (this.n + k <= this.buf.byteLength) return;
    const b = new ArrayBuffer(Math.max(this.buf.byteLength * 2, this.n + k));
    new Uint8Array(b).set(new Uint8Array(this.buf, 0, this.n));
    this.buf = b;
    this.dv = new DataView(b);
  }
  note(l, v) {
    if (this.log) this.log.push(this.path.join('.') + '.' + l + '=' + v);
  }
  u8(v, l) {
    this.need(1);
    this.dv.setUint8(this.n, v);
    this.n += 1;
    this.note(l, v);
  }
  bool(v, l) {
    this.u8(v ? 1 : 0, l);
  }
  i32(v, l) {
    if (v === undefined || v === null || v !== (v | 0)) throw new Error('i32 ' + l + ' = ' + v);
    this.need(4);
    this.dv.setInt32(this.n, v, true);
    this.n += 4;
    this.note(l, v);
  }
  f64(v, l) {
    if (v === undefined) v = NaN;
    if (typeof v !== 'number') throw new Error('f64 ' + l + ' = ' + v);
    if (v === 0) v = 0;
    this.need(8);
    this.dv.setFloat64(this.n, v, true);
    this.n += 8;
    this.note(l, v);
  }
  f32(v, l) {
    if (v === 0) v = 0;
    this.need(4);
    this.dv.setFloat32(this.n, v, true);
    this.n += 4;
    this.note(l, v);
  }
  str(s) {
    const a = Buffer.from(s, 'utf8');
    this.i32(a.length, 'str "' + s + '"');
    for (const b of a) this.u8(b, 'str');
  }
  bytes() {
    return new Uint8Array(this.buf.slice(0, this.n));
  }
  in(p, fn) {
    if (this.log) this.path.push(p);
    fn();
    if (this.log) this.path.pop();
  }
}
function hashBytes(u8) {
  // FNV-1a theo từ 32 bit
  let h = 0x811c9dc5 | 0;
  const n = u8.byteLength,
    w = n >> 2;
  const words =
    (u8.byteOffset & 3) === 0 ? new Int32Array(u8.buffer, u8.byteOffset, w) : new Int32Array(u8.slice(0, w * 4).buffer);
  for (let k = 0; k < w; k++) h = Math.imul(h ^ words[k], 0x01000193);
  for (let k = w * 4; k < n; k++) h = Math.imul(h ^ u8[k], 0x01000193);
  return (h ^ n) >>> 0;
}
const ELEMENT = { neutral: 0, earth: 1, water: 2, fire: 3, wind: 4, wood: 5, lightning: 6 };
const STATUS = { burning: 0, wet: 1, submerged: 2, slowed: 3, armored: 4, entangled: 5 };
const CHAR = { viem: 0, lam: 1, thach: 2, phong: 3, diep: 4, bia: 5 };
// Boss và trạng thái riêng của boss: mã nối tiếp theo thứ tự trong Bosses/index.json
const BOSSES = [
  'nhen-re-co-thu',
  'bach-tuc-co-xuong',
  'coc-hut-khi-ap',
  'cu-hanh-co-co',
  'cu-thu-co-thanh',
  'dan-dao-trung',
  'dan-giac-phong',
  'lo-co-nham-tuong',
];
BOSSES.forEach((id, k) => (CHAR['boss:' + id] = 6 + k));
Object.assign(STATUS, { nhenKen: 6, cocNuot: 7 });
const SHOT = { fireball: 0, windBlade: 1, seedPod: 2 };
const ACT = {
  idle: 0,
  throw: 1,
  extrude: 2,
  whip: 3,
  prison: 4,
  jet: 5,
  serpent: 6,
  melt: 7,
  reflect: 8,
  blade: 9,
  vortex: 10,
  swingBound: 11,
  follow: 12,
  launch: 13,
  seed: 14,
};
const VMODE = { grow: 0, idle: 1, follow: 2, launch: 3, retract: 4, bound: 5 };
const SCOPE = { none: 0, single: 1, group: 2, all: 3 };
const must = (t, k) => {
  if (!(k in t)) throw new Error('không có mã cho "' + k + '"');
  return t[k];
};
const ARRAYS = ['grid', 'life', 'heat', 'upd', 'dyn', 'pocc', 'load', 'stress', 'fatigue', 'hang', 'gnd', 'awake'];
const SECTIONS = ['clock', 'actors', 'chunks', 'force', 'grains', 'grips', 'hands', 'shots'];

function makeState(E) {
  const { PX, SK } = E;
  const actor = p => (p ? PX.players.indexOf(p) + 1 : 0);
  const chunk = c => (c && !c.dead ? c.id : 0);
  const set = (w, s, l) => {
    const a = [...s].map(actor);
    w.i32(a.length, l + '#');
    a.forEach((v, k) => w.i32(v, l + k));
  };
  const key = (w, s, l) => {
    // khoá mục tiêu → (loại, a, b, c)
    let m;
    if (!s) {
      w.u8(0, l);
      return;
    }
    if ((m = /^F:(-?\d+)$/.exec(s))) {
      w.u8(1, l);
      w.i32(+m[1] + 1, l + '.a');
      return;
    }
    if ((m = /^C:(\d+)$/.exec(s))) {
      w.u8(2, l);
      w.i32(+m[1], l + '.a');
      return;
    }
    if ((m = /^T:(\d+):(\d+)$/.exec(s))) {
      w.u8(3, l);
      w.i32(+m[1], l + '.m');
      w.i32(+m[2], l + '.cell');
      return;
    }
    if ((m = /^T:(\d+):(-?\d+),(-?\d+)$/.exec(s))) {
      w.u8(4, l);
      w.i32(+m[1], l + '.m');
      w.i32(+m[2], l + '.x');
      w.i32(+m[3], l + '.y');
      return;
    }
    throw new Error('khoá lạ ' + s);
  };
  const effect = (w, fx) => {
    w.bool(!!fx, 'fx');
    if (!fx) return;
    w.f64(fx.damage || 0, 'fx.damage');
    w.f64(fx.thrownMul ?? 1, 'fx.thrownMul');
    w.f64(fx.push || 0, 'fx.push');
    w.f64(fx.stun || 0, 'fx.stun');
    w.bool(fx.cool, 'fx.cool');
    const st = fx.status ? Object.keys(fx.status) : [];
    w.i32(st.length, 'fx.status#');
    for (const id of st) {
      w.u8(must(STATUS, id), 'fx.status');
      w.f64(fx.status[id], 'fx.sec');
    }
  };
  const info = (w, t) => {
    w.bool(!!t, 'info');
    if (!t) return;
    w.u8(t.m, 'm');
    key(w, t.bodyKey, 'key');
    w.f64(t.exactMass, 'exact');
    w.f64(t.totalMass, 'total');
    w.bool(t.immovable, 'immovable');
    w.f64(t.cx, 'cx');
    w.f64(t.cy, 'cy');
    w.i32(t.x0, 'x0');
    w.i32(t.x1, 'x1');
    w.i32(t.y0, 'y0');
    w.i32(t.y1, 'y1');
    w.i32(t.cells.length, 'cells#');
    for (const c of t.cells) w.i32(c, 'cell');
  };
  const KIND = { fighter: 1, chunk: 2, terrain: 3 };
  const sections = {
    clock(w) {
      w.i32(PX.frame, 'frame');
      w.i32(PX.__rng.get() | 0, 'rng');
      w.bool(PX.dirty, 'dirty');
      w.bool(PX.urgent, 'urgent');
      w.bool(PX.loadDirty, 'loadDirty');
      w.i32(PX.lastStructFrame, 'lastStruct');
      w.i32(PX.overloaded, 'overloaded');
      w.i32(PX.nextChunkId, 'nextChunkId');
    },
    actors(w) {
      w.i32(PX.players.length, '#');
      PX.players.forEach((p, n) =>
        w.in('actor' + n, () => {
          w.u8(must(CHAR, p.charId), 'char');
          w.i32(p.team === undefined ? -1 : p.team, 'team');
          w.i32(p.slotIdx || 0, 'slot');
          w.bool(p.isBot, 'bot');
          w.bool(p.dummy, 'dummy');
          w.f64(p.x, 'x');
          w.f64(p.y, 'y');
          w.f64(p.w, 'w');
          w.f64(p.h, 'h');
          w.f64(p.vx, 'vx');
          w.f64(p.vy, 'vy');
          w.i32(p.face, 'face');
          w.bool(p.ground, 'ground');
          w.i32(p.jumps, 'jumps');
          w.bool(p.propping, 'propping');
          w.i32(p.propX || 0, 'propX');
          w.i32(p.propY || 0, 'propY');
          w.f64(p.hp, 'hp');
          w.f64(p.maxHp, 'maxHp');
          w.f64(p.mana, 'mana');
          w.f64(p.maxMana, 'maxMana');
          w.f64(p.taken, 'taken');
          w.f64(p.invul, 'invul');
          w.f64(p.stun, 'stun');
          w.f64(p.wallCd, 'wallCd');
          w.f64(p.envMove, 'envMove');
          w.f64(p.envJump, 'envJump');
          w.bool(p.onVine, 'onVine');
          w.i32(actor(p.opponent), 'opponent');
          w.f64(p.reserve ? p.reserve.amount : 0, 'reserve');
          const st = Object.keys(p.status);
          w.i32(st.length, 'status#');
          for (const id of st) {
            w.u8(must(STATUS, id), 'status');
            w.f64(p.status[id], 'sec');
          }
          const a = p.stoneArmor;
          w.bool(!!a, 'armor');
          if (a) {
            w.i32(a.cells.length, 'armor#');
            for (const c of a.cells) w.u8(c.h || 0, 'armor.h');
            w.i32(a.tier, 'tier');
            w.f64(a.ramT, 'ramT');
            w.bool(a.diveSlam, 'diveSlam');
            set(w, a.hitSet, 'ramHit');
          }
        }),
      );
    },
    chunks(w) {
      w.i32(PX.chunks.length, '#');
      PX.chunks.forEach((c, n) =>
        w.in('chunk' + n, () => {
          w.i32(c.id, 'id');
          w.i32(c.n, 'n');
          w.i32(c.live, 'live');
          w.i32(c.ox, 'ox');
          w.i32(c.oy, 'oy');
          w.f64(c.vx, 'vx');
          w.f64(c.vy, 'vy');
          w.f64(c.accX, 'accX');
          w.f64(c.acc, 'accY');
          if (c.hot === (c.hot | 0)) w.i32(c.hot, 'hot');
          else {
            // khối đang được nung dần: nhiệt lẻ
            w.i32(-1, 'hot');
            w.f64(c.hot, 'hot.exact');
          }
          w.i32(actor(c.heldBy), 'heldBy');
          w.i32(actor(c.owner), 'owner');
          w.bool(c.needBF, 'needFaces');
          w.i32(c.x0, 'x0');
          w.i32(c.x1, 'x1');
          w.i32(c.y0, 'y0');
          w.i32(c.y1, 'y1');
          w.bool(c.dead, 'dead');
          set(w, c.hit, 'hit');
          set(w, c.crush, 'crush');
          for (let k = 0; k < c.n; k++) {
            w.i32(c.xs[k], 'xs');
            w.i32(c.ys[k], 'ys');
            w.u8(c.ms[k], 'ms');
            w.u8(c.hz[k], 'hz');
          }
          w.i32(c.bfList.length, 'faces#');
          for (const k of c.bfList) {
            w.i32(k, 'face');
            w.i32(c.segTop[k], 'segTop');
          }
        }),
      );
    },
    force(w) {
      w.i32(PX.forceList.length, '#');
      for (const k of PX.forceList) {
        w.i32(k, 'k');
        w.f32(PX.forceX[k], 'fx');
        w.f32(PX.forceY[k], 'fy');
      }
    },
    grains(w) {
      w.i32(PX.parts.length, '#');
      PX.parts.forEach((g, n) =>
        w.in('grain' + n, () => {
          w.f64(g.x, 'x');
          w.f64(g.y, 'y');
          w.f64(g.vx, 'vx');
          w.f64(g.vy, 'vy');
          w.u8(g.m, 'm');
          w.i32(actor(g.owner), 'owner');
          w.bool(g.thrown, 'thrown');
          effect(w, g.fx);
          w.u8(g.el ? must(ELEMENT, g.el) : 255, 'el');
          w.i32(Math.floor(g.h || 0), 'heat');
          w.i32(g.lance || 0, 'lance');
          w.i32(g.hitCd || 0, 'hitCd');
          w.i32(actor(g.bendBy), 'bendBy');
          if (g.bendBy) {
            w.f64(g.bendAng, 'ang');
            w.f64(g.bendSeg, 'seg');
            w.f64(g.bendRad, 'rad');
            w.i32(g.bendLife === undefined ? -1 : g.bendLife, 'life');
          }
        }),
      );
    },
    grips(w) {
      PX.chunks.forEach((c, n) =>
        w.in('grip' + n, () => {
          w.i32(actor(c.orbitBy), 'orbitBy');
          w.f64(c.grip, 'grip');
          w.bool(!!c.tug, 'tug');
          if (c.tug) {
            const T = c.tug;
            w.i32(actor(T.a), 'a');
            w.i32(actor(T.b), 'b');
            for (const f of ['fa', 'fb']) {
              w.f64(T[f].x, f + '.x');
              w.f64(T[f].y, f + '.y');
              w.f64(T[f].str, f + '.str');
            }
            w.f64(T.bal, 'bal');
            w.f64(T.t, 't');
          }
          w.bool(!!c.caught, 'caught');
          if (c.caught) {
            w.i32(actor(c.caught.by), 'by');
            w.i32(c.caught.f, 'f');
            w.f64(c.caught.v, 'v');
          }
        }),
      );
    },
    hands(w) {
      PX.players.forEach((p, n) =>
        w.in('hand' + n, () => {
          const H = p.hand;
          w.bool(!!H, 'hand');
          if (!H) return;
          w.f64(H.cx, 'cx');
          w.f64(H.cy, 'cy');
          w.f64(H.px, 'px');
          w.f64(H.py, 'py');
          w.f64(H.mx, 'mx');
          w.f64(H.my, 'my');
          w.f64(H.r, 'r');
          w.bool(H.lmb, 'lmb');
          w.bool(H.rmb, 'rmb');
          w.i32(chunk(H.chunk), 'chunk');
          w.i32(H.trail.length, 'trail#');
          for (const t of H.trail) {
            w.f64(t.x, 'trail.x');
            w.f64(t.y, 'trail.y');
            w.i32(t.f, 'trail.f');
          }
          w.i32(H.ribbon.length, 'ribbon#');
          for (const t of H.ribbon) {
            w.f64(t.x, 'ribbon.x');
            w.f64(t.y, 'ribbon.y');
          }
          w.f64(H.meleeCd, 'meleeCd');
          w.f64(H.shiftCd, 'shiftCd');
          w.f64(H.tugCd, 'tugCd');
          w.bool(!!H.ai, 'ai');
          if (H.ai) {
            const A = H.ai;
            w.u8(must(ACT, A.act), 'act');
            w.f64(A.t, 'ai.t');
            w.f64(A.maxT, 'ai.maxT');
            w.f64(A.tx, 'ai.tx');
            w.f64(A.ty, 'ai.ty');
            w.f64(A.wait, 'ai.wait');
            w.i32(A.sub, 'ai.sub');
            w.i32(A.fin, 'ai.fin');
          }
          const el = p.char.element;
          if (el === 'earth') {
            const o = (H.orbit || []).filter(c => !c.dead);
            w.i32(o.length, 'orbit#');
            for (const c of o) w.i32(c.id, 'orbit');
            const a = H.sculptAnchor;
            w.bool(!!a, 'sculpt');
            if (a) {
              w.f64(a.x, 'sculpt.x');
              w.f64(a.y, 'sculpt.y');
              w.i32(chunk(a.chunk), 'sculpt.chunk');
            }
          }
          if (el === 'water') {
            w.i32(actor(H.prison), 'prison');
            w.f64(H.flow || 0, 'flow');
          }
          if (el === 'fire') {
            w.f64(H.charge || 0, 'charge');
            w.f64(H.heat || 0, 'heat');
            w.f64(H.overheat || 0, 'overheat');
          }
          if (el === 'wind') {
            w.f64(H.vortex || 0, 'vortex');
            w.i32(H.vortexCaught || 0, 'vortexCaught');
            w.f64(H.counterFlash || 0, 'counterFlash');
          }
          if (el === 'wood') {
            w.bool(H.lmbSprouted, 'sprouted');
            w.bool(!!H.grapple, 'grapple');
            if (H.grapple) {
              w.f64(H.grapple.x, 'grapple.x');
              w.f64(H.grapple.y, 'grapple.y');
              w.f64(H.grapple.t, 'grapple.t');
            }
            w.u8(must(SCOPE, H.controlMode || 'none'), 'scope');
            w.u8(must(SCOPE, H.lastScopeMode || 'none'), 'lastScope');
            w.i32(H.nextClusterId || 0, 'nextCluster');
            const rt = H.rawTrail || [];
            w.i32(rt.length, 'raw#');
            for (const t of rt) {
              w.f64(t.x, 'raw.x');
              w.f64(t.y, 'raw.y');
              w.i32(t.f, 'raw.f');
            }
            const S = H.strands || [];
            w.i32(S.length, 'strands#');
            S.forEach((s, k) =>
              w.in('strand' + k, () => {
                w.i32(s.clusterId, 'cluster');
                w.bool(s.single, 'single');
                w.i32(s.area, 'area');
                w.bool(s.fertile, 'fertile');
                w.i32(s.soilX, 'soilX');
                w.i32(s.soilY, 'soilY');
                w.f64(s.baseX, 'baseX');
                w.f64(s.baseY, 'baseY');
                w.f64(s.width, 'width');
                w.f64(s.restLen, 'restLen');
                w.f64(s.maxArcLen, 'maxArc');
                w.f64(s.maxLaunchLen, 'maxLaunch');
                w.f64(s.curLen, 'curLen');
                w.i32(s.pts.length, 'pts#');
                s.pts.forEach((q, j) => {
                  w.f64(q.x, 'pt' + j + '.x');
                  w.f64(q.y, 'pt' + j + '.y');
                  w.f64(q.vx, 'pt' + j + '.vx');
                  w.f64(q.vy, 'pt' + j + '.vy');
                });
                for (const l of ['cells', 'pathCells', 'endCells']) {
                  const a = s[l] || [];
                  w.i32(a.length, l + '#');
                  for (const c of a) w.i32(c, l);
                }
                w.u8(must(VMODE, s.mode), 'mode');
                w.bool(s.settled, 'settled');
                w.bool(s.controlled, 'controlled');
                w.f64(s.launchVx, 'launchVx');
                w.f64(s.launchVy, 'launchVy');
                w.f64(s.launchGoalLen, 'launchGoal');
                w.f64(s.launchT, 'launchT');
                w.f64(s.holdPeakT, 'holdPeak');
                w.f64(s.windup, 'windup');
                const cd = PX.players.filter(f => s.hitCd.has(f));
                w.i32(cd.length, 'hitCd#');
                for (const f of cd) {
                  w.i32(actor(f), 'hitCd');
                  w.f64(s.hitCd.get(f), 'hitCd.t');
                }
                w.f64(s.heat, 'heat');
                const b = s.blockedHit;
                w.bool(!!b, 'blocked');
                if (b) {
                  w.i32(b.x, 'blocked.x');
                  w.i32(b.y, 'blocked.y');
                  w.i32(b.dynId || 0, 'blocked.chunk');
                }
                w.i32(s.contacts.length, 'contacts#');
                s.contacts.forEach((c, j) =>
                  w.in('contact' + j, () => {
                    w.u8(KIND[c.kind], 'kind');
                    w.i32(c.kind === 'fighter' ? actor(c.fighter) : c.kind === 'chunk' ? c.chunk.id : c.m, 'ref');
                    w.f64(c.x, 'x');
                    w.f64(c.y, 'y');
                    key(w, c.key, 'key');
                    if (c.kind === 'terrain') info(w, c.info);
                  }),
                );
                w.i32(s.bounds.length, 'bounds#');
                s.bounds.forEach((b, j) =>
                  w.in('bound' + j, () => {
                    w.u8(KIND[b.kind], 'kind');
                    w.i32(b.kind === 'fighter' ? actor(b.fighter) : b.kind === 'chunk' ? chunk(b.chunk) : b.m, 'ref');
                    w.f64(b.mass ?? 0, 'mass'); // mối nối vừa sinh ra khi khối gãy đôi: bản JS chưa tính, khung sau mới có
                    w.f64(b.cap ?? 0, 'cap');
                    w.bool(b.canControl, 'ctrl');
                    w.f64(b.snapProg || 0, 'snap');
                    if (b.kind === 'terrain') {
                      w.i32(b.anchorX, 'ax');
                      w.i32(b.anchorY, 'ay');
                      key(w, b.bodyKey, 'key');
                      w.f64(b.totalMass, 'total');
                      w.f64(b.exactMass, 'exact');
                      w.bool(b.immovable, 'immovable');
                      w.i32(b.x0, 'x0');
                      w.i32(b.x1, 'x1');
                      w.i32(b.y0, 'y0');
                      w.i32(b.y1, 'y1');
                    } else {
                      w.f64(b.holdX, 'holdX');
                      w.f64(b.holdY, 'holdY');
                      w.f64(b.localX, 'localX');
                      w.f64(b.localY, 'localY');
                    }
                  }),
                );
                w.f64(s.boundMass, 'boundMass');
                w.f64(s.boundCap, 'boundCap');
                w.bool(s.boundCanControl, 'boundCtrl');
              }),
            );
          }
        }),
      );
    },
    shots(w) {
      w.i32(SK.shots.length, '#');
      SK.shots.forEach((s, n) =>
        w.in('shot' + n, () => {
          w.u8(must(SHOT, s.kind), 'kind');
          w.i32(actor(s.owner), 'owner');
          w.f64(s.x, 'x');
          w.f64(s.y, 'y');
          w.f64(s.vx, 'vx');
          w.f64(s.vy, 'vy');
          w.f64(s.r, 'r');
          w.f64(s.life, 'life');
          w.f64(s.t, 't');
          w.i32(s.dir, 'dir');
          w.f64(s.charge === undefined ? -1 : s.charge, 'charge');
          w.f64(s.power || 0, 'power');
          w.bool(s.amplified, 'amplified');
          w.bool(s.dead, 'dead');
          set(w, s.hit || [], 'hit');
        }),
      );
    },
  };
  // phần chung của mọi boss: thế, đòn, mắt, chi (trí nhớ riêng của từng boss lộ ra qua thế giới nó tác động)
  sections.boss = w => {
    const p = PX.players.find(q => q.boss);
    w.bool(!!p, 'boss');
    if (!p) return;
    const B = p.boss,
      c = B.c,
      m = B.move,
      nums = (l, o, ks) => ks.forEach(k => w.f64(o[k] || 0, l + k)),
      cells = a => {
        w.i32(a.length, 'cells#');
        for (const i of a) w.i32(i, 'cell');
      };
    w.bool(B.suspended, 'suspended');
    nums('', B, ['stagger', 'threat', 'lift', 'landImmune', 'cd']);
    w.f64(B.goal.x, 'goalX');
    w.f64(B.goal.y, 'goalY');
    w.i32(B.phase ? B.def.phases.indexOf(B.phase) : -1, 'phase');
    // câu thông báo (font của bản Unity không có mũi tên nên dữ liệu đổi "→" thành dấu hai chấm)
    const tell = Buffer.from((B.tell || '').replace(/\s*→\s*/g, ': '), 'utf8');
    w.i32(tell.length, 'tell "' + tell + '"');
    for (const b of tell) w.u8(b, 'tell');
    w.bool(!!m, 'move');
    if (m) {
      w.i32(Object.keys(B.def.moves).indexOf(m.id), 'move.id');
      w.i32(m.sub, 'move.sub');
      nums('move.', m, ['t', 'x', 'y', 'ring']);
      w.i32(m.btn ? ['lmb', 'rmb', 'f', 'shift'].indexOf(m.btn) : -1, 'move.btn');
    }
    w.i32(actor(c.foe), 'foe');
    nums('', c, ['fx', 'fy', 'ax', 'ay', 'cx', 'cy', 'foeDist', 'tempo', 'handR']);
    for (const G of B.groups)
      G.limbs.forEach((v, k) =>
        w.in(G.id + k, () => {
          if (G.role === 'support') {
            w.bool(v.alive, 'alive');
            w.bool(v.fertile, 'fertile');
            nums('', v, ['footX', 'footY', 'startX', 'startY', 'kneeX', 'kneeY', 'regrowT', 'rootHoldT', 'stretchT']);
          } else {
            w.bool(v.active, 'active');
            nums('', v, ['rootX', 'rootY']);
            w.i32(chunk(v.chunk), 'chunk');
            w.i32(actor(v.bound), 'bound');
          }
          nums('', v, ['tipX', 'tipY', 'heat', 'width']);
          cells(v.cells);
        }),
      );
  };
  const arrays = () => ARRAYS.map(n => PX[n]);
  const bytesOf = a => new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  return {
    sections,
    arrays,
    writeSection(name, log) {
      const w = new Writer();
      if (log) w.log = [];
      sections[name](w);
      return log ? w.log : w.bytes();
    },
    objects() {
      return SECTIONS.map(n => {
        const w = new Writer();
        sections[n](w);
        return w.bytes();
      });
    },
    arrayHashes() {
      return arrays().map(a => hashBytes(bytesOf(a)));
    },
    bytesOf,
  };
}
module.exports = { Writer, hashBytes, makeState, ARRAYS, SECTIONS, BOSSES };

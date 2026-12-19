// Ghi vết mẫu của TRẬN ĐẤU CÓ THÂN GIẢI PHẪU: engine pixel + BodyEngine + cầu nối + lớp điều khiển (trọng tài hai tay) của bản JS,
// và của trận có VŨ KHÍ (thêm WeaponEngine, tay cơ thể nhặt, vung, ném, rút vũ khí).
// Bản C# dựng lại trận từ đầu rồi so từng khung: Packages/com.battlegame.tests/Tests/EmbodyGoldenTests.cs.
//
//   node tools/golden-recorder/record-embody.js            ghi mọi vết embody-* và wield-* vào dotnet/golden
//   node tools/golden-recorder/record-embody.js climb      chỉ các vết có tên khớp biểu thức
//   SEEDS=10 OUT=/tmp/v DETAIL=1 node …/record-embody.js   mỗi kịch bản 10 hạt giống, ghi mã băm riêng từng phần để dò lỗi
//   OUT=/tmp/v DUMP=embody-duel-1@600 node …               ghi trạng thái dạng chữ ở khung 600 (−1 = lúc vừa dựng)
'use strict';
const fs = require('fs'),
  path = require('path'),
  zlib = require('zlib');
const { load } = require('./load.js'),
  { Writer, hashBytes, makeState, ARRAYS, SECTIONS } = require('./state.js'),
  { pow } = require('./pow.js'),
  bodyState = require('./body-state.js'),
  weaponState = require('./weapon-state.js');
const OUT = process.env.OUT || path.join(__dirname, '..', '..', 'dotnet', 'golden'),
  SEEDS = +process.env.SEEDS || 1,
  DETAIL = !!process.env.DETAIL,
  DUMP = process.env.DUMP ? process.env.DUMP.split('@') : null;
fs.mkdirSync(OUT, { recursive: true });

const E = load({ math: { pow }, bosses: true, bodies: true, weapons: true }),
  { PX, FT, SK, GM, BE, BP, BB, Body, WE, WP, Core, CP } = E,
  ARMS = Object.keys(WE.PRESETS),
  DT = PX.DT,
  St = makeState(E),
  dev = BB.input.device,
  clumps = Body.Grasp.matter.list;
GM.testing = true;
BB.input.testMode = true;
const rng = seed => {
  let a = seed | 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
};
const CHAR = ['viem', 'lam', 'thach', 'phong', 'diep', 'bia'],
  MAT = k => (k ? PX.MAT[k === 'LOOSE_DIRT' ? 'DIRT' : k] : 0);
// khung mà các vật rời của cơ thể đã bước gần nhất
let worldFrame = 0;
const stepWorld = BB.stepWorld;
BB.stepWorld = dt => {
  worldFrame = PX.frame;
  stepWorld(dt);
};

// ---------------------------------------------------------------- trạng thái của cầu nối (cùng thứ tự với EmbodyGoldenTests.Write)
const OWNER = { body: 1, skill: 2, none: 3 },
  REASON = ['', 'holding', 'object', 'enemy', 'climb', 'crawl', 'cast', 'mode', 'arm', 'stun'],
  point = (w, p, l) => {
    w.bool(!!p, l);
    if (!p) return;
    w.f64(p.x, l + '.x');
    w.f64(p.y, l + '.y');
  };
function writeBridge(w) {
  for (const k of ['GRAVEL', 'DIRT', 'MUD']) w.i32(BB.ledger[k] || 0, 'held.' + k);
  PX.players.forEach((p, n) =>
    w.in('fighter' + n, () => {
      w.bool(!!p.be, 'body');
      if (!p.be) return;
      for (const k of ['_bx', '_by', '_bvx', '_bvy']) w.f64(p[k], k);
      for (const k of ['hand:front', 'hand:back', 'foot:front', 'foot:back']) w.f64((p._strikeCd && p._strikeCd[k]) || 0, k);
      for (const s of ['front', 'back']) point(w, p._castAim && p._castAim[s], 'cast.' + s);
    }),
  );
  const I = BB.input,
    A = I.arbiter;
  w.bool(I.on, 'on');
  w.i32(BB.Arbiter.MODES.indexOf(A.mode), 'mode');
  for (const h of ['lmb', 'rmb']) {
    const s = A.hands[h];
    w.i32(s.owner ? OWNER[s.owner] : 0, h + '.owner');
    w.i32(REASON.indexOf(s.reason || ''), h + '.reason');
    w.f64(s.castT || 0, h + '.castT');
  }
  point(w, I.holdCur, 'holdCur');
  point(w, I.lastCur, 'lastCur');
  w.f64(SK.free.r, 'radius');
}
const writeBodies = w =>
    bodyState.write(w, { bodies: BB.bodies(), pieces: BB.rigidBodies, clumps, weapons: WE.list, worldFrame, mat: MAT }),
  // người cầm là thân BodyEngine, người ném là thân hay chính võ sĩ
  writeWeapons = w =>
    weaponState.write(w, {
      WE,
      C: Core,
      actor: ref => (ref ? PX.players.indexOf(ref.pixelFighter || ref) + 1 : 0),
      byId: id => PX.players.findIndex(p => CP.entityOf(p).id === id) + 1,
    });

class Recorder {
  constructor(name, setup) {
    this.name = name;
    this.armed = name.startsWith('wield-');
    this.w = new Writer();
    this.frames = 0;
    this.dumpAt = DUMP && DUMP[0] === name ? +DUMP[1] : null;
    const w = this.w;
    for (const c of 'BGE1') w.u8(c.charCodeAt(0));
    this.str(name);
    w.i32(setup.seed);
    this.str(setup.map);
    this.str(setup.boss || '');
    w.u8(DETAIL ? 1 : 0);
    w.u8(setup.fighters.length);
    for (const f of setup.fighters) {
      w.u8(CHAR.indexOf(f.id));
      w.f64(f.x);
      w.i32(f.face);
      w.i32(f.team);
      w.i32(f.slot);
      w.u8((f.human ? 1 : 0) | (f.bot ? 2 : 0) | (f.immortal ? 4 : 0) | (f.body ? 8 : 0));
    }
    this.countAt = w.n;
    w.i32(0);
    this.hashes(-1);
  }
  str(s) {
    const a = Buffer.from(s, 'utf8');
    this.w.i32(a.length);
    for (const b of a) this.w.u8(b);
  }
  section(fn, log) {
    const w = new Writer();
    if (log) w.log = [];
    fn(w);
    return log ? w.log : hashBytes(w.bytes());
  }
  hashes(frame) {
    const parts = { bodies: writeBodies, embody: writeBridge };
    if (this.armed) Object.assign(parts, { weapons: writeWeapons, carry: bodyState.writeCarries });
    if (PX.players.some(p => p.isBoss)) parts.boss = St.sections.boss;
    const all = [...St.objects().map(hashBytes), ...St.arrayHashes(), ...Object.values(parts).map(f => this.section(f))];
    if (DETAIL) for (const h of all) this.w.i32(h | 0);
    else this.w.i32(all.reduce((h, v) => Math.imul(h ^ v, 0x01000193), 0x811c9dc5 | 0));
    if (this.dumpAt !== frame) return;
    const file = s => path.join(OUT, this.name + '.' + frame + '.' + s + '.js.txt');
    for (const s of SECTIONS) fs.writeFileSync(file(s), St.writeSection(s, true).join('\n') + '\n');
    for (const s in parts) fs.writeFileSync(file(s), this.section(parts[s], true).join('\n') + '\n');
    St.arrays().forEach((a, k) => {
      const w = a.length === PX.GW * PX.GH ? PX.GW : 1,
        lines = [];
      for (let i = 0; i < a.length; i++) if (a[i]) lines.push((w > 1 ? (i % w) + ',' + Math.floor(i / w) : i) + '=' + a[i]);
      fs.writeFileSync(file(ARRAYS[k]), lines.join('\n') + '\n');
    });
  }
  after(p, ops) {
    const w = this.w,
      it = dev.intent,
      inp = (p && p.inp) || {},
      mask = s => KEYS.reduce((m, [, act], k) => m | (act && s[act] ? 1 << k : 0), 0);
    w.u8(ops.length);
    for (const [op, n, v] of ops) {
      w.u8(op);
      w.u8(n);
      w.f64(v);
    }
    w.bool(!!p);
    if (p) {
      w.u8(
        (inp.left ? 1 : 0) |
          (inp.right ? 2 : 0) |
          (inp.jump ? 4 : 0) |
          (inp.up ? 8 : 0) |
          (it.pressed.f ? 16 : 0) |
          (it.pressed.shift ? 32 : 0),
      );
      w.i32(mask(it.down));
      w.i32(mask(it.pressed));
      w.i32(mask(it.released));
      w.f64(it.aimX);
      w.f64(it.aimY);
      w.u8((it.aimIn ? 1 : 0) | (it.sprint ? 2 : 0));
      w.i32(it.wheel);
    }
    this.hashes(this.frames++);
  }
  save() {
    this.w.dv.setInt32(this.countAt, this.frames, true);
    const gz = zlib.gzipSync(Buffer.from(this.w.bytes()), { level: 6 });
    fs.writeFileSync(path.join(OUT, this.name + '.trace.gz'), gz);
    return gz.length;
  }
}
// thứ tự bit của BodyKey bên C#: [phím giả lập, hành động trong keymap.js]
const KEYS = [
  ['KeyA', 'left'],
  ['KeyD', 'right'],
  ['KeyW', 'up'],
  ['KeyS', 'down'],
  ['Mouse0', 'lmb'],
  ['Mouse2', 'rmb'],
  ['KeyG', 'grab'],
  ['KeyX', 'lock'],
  ['KeyE', 'kickFront'],
  ['KeyQ', 'kickBack'],
  ['KeyC', 'footFront'],
  ['KeyZ', 'footBack'],
  ['Tab', 'mode'],
  ['', 'sprint'],
];

// ---------------------------------------------------------------- người chơi giả: giữ một kiểu chơi vài chục khung rồi đổi
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
function player(seed, favor) {
  const r = rng(seed * 7919 + 17),
    MODES = ['walk', 'run', 'punch', 'kick', 'climb', 'grab', 'brace', 'cast', 'cast', 'idle'];
  let o = null,
    left = 0,
    held = new Set(),
    ax = 240,
    ay = 150,
    grip = null, // nút đang dùng để cầm vũ khí
    drop = 0;
  return f => {
    const p = SK.free.player,
      b = p.be,
      apart = e => Math.hypot(e.x + e.w / 2 - b.x, e.y - p.y),
      foe = PX.players.filter(e => FT.isEnemy(p, e)).sort((a, c) => apart(a) - apart(c))[0],
      want = new Set();
    if (left-- <= 0 || !o) {
      left = 14 + Math.floor(r() * 70);
      o = {
        mode:
          favor === 'arm' && r() < (WE.list.some(w => w.holder === b) ? 0.9 : 0.65)
            ? 'arm'
            : favor && r() < 0.6
              ? favor
              : MODES[Math.floor(r() * MODES.length)],
        dir: r() < 0.5 ? -1 : 1,
        la: r() < 0.7,
        ra: r() < 0.5,
        jump: r() < 0.35,
      };
      Object.assign(o, {
        foot: r() < 0.5,
        ang: r() * 6.28,
        rad: 4 + r() * 12,
        spin: (r() - 0.5) * 0.5,
        aim: r() < 0.5,
        down: r() < 0.4,
        hop: r() < 0.5,
      });
      Object.assign(o, { tx: p.x + (r() - 0.5) * 260, ty: p.y + (r() - 0.6) * 160, hold: 5 + Math.floor(r() * 50), start: left });
      if (foe && r() < 0.6) o.dir = foe.x > p.x ? 1 : -1;
      if (o.mode === 'climb' || o.mode === 'arm') left += 70;
      if (o.mode === 'cast' && r() < 0.5) o.ty = PX.surfaceBelow(clamp(Math.round(o.tx), 5, 474), Math.round(p.y) - 30) + r() * 8;
    }
    const m = o.mode,
      t = left,
      J = b.skeleton.joints,
      sh = J.frontShoulder,
      ls = b.locomotion.balanceState,
      fallen = ls === 'fallen' || ls === 'getup';
    o.ang += o.spin;
    let x = sh.wx + Math.cos(o.ang) * o.rad,
      y = sh.wy + Math.sin(o.ang) * o.rad;
    if (m === 'walk' || m === 'run') want.add(o.dir < 0 ? 'KeyA' : 'KeyD');
    if (m === 'run' && o.start - t === 2) want.clear(); // nhấn đúp để chạy nhanh
    const near = foe ? foe.x + foe.w / 2 - b.x : 99, // đối thủ đầu tiên đang ở bên nào, cách bao xa
      side = near < 0 ? -1 : 1;
    if (m === 'punch') {
      // đặt con trỏ lên người đối thủ rồi bấm, kéo tay ra sau, vung tới, nhả; không có ai gần thì khua quanh mình
      const c = t % 26;
      if (foe && o.aim) {
        if (c > 20) {
          x = foe.x + foe.w / 2;
          y = foe.y + 6;
        } else if (c > 11) {
          x = sh.wx - side * 6;
          y = sh.wy + (o.down ? 5 : 1);
        } else {
          x = foe.x + foe.w / 2 + side * 5;
          y = foe.y + 4;
        }
      }
      if (o.la && c > 4 && c < 24) want.add('Mouse0');
      if (o.ra && (o.aim ? c > 6 && c < 23 : t % 30 > 7)) want.add('Mouse2');
      if (foe && Math.abs(near) > 9) want.add(side > 0 ? 'KeyD' : 'KeyA');
    }
    if (m === 'kick') {
      if (t % 26 > 13) want.add(o.foot ? 'KeyQ' : 'KeyE');
      if (o.aim) want.add(o.foot ? 'KeyZ' : 'KeyC');
      if (foe) {
        x = foe.x + foe.w / 2;
        y = foe.y + (o.down ? 15 : 7);
      }
      if (foe && Math.abs(near) > 8) want.add(side > 0 ? 'KeyD' : 'KeyA');
    }
    if (m === 'climb') {
      const beat = o.hop ? 22 : 34,
        k = (t % beat) / beat;
      x = sh.wx + o.dir * (3.5 + r() * 2);
      y = sh.wy - 6 + (1 - k) * 14;
      if (o.la ? t % (beat * 2) > 5 : t % (beat * 2) < beat) want.add('Mouse0');
      if (o.ra ? (t + beat) % (beat * 2) > 5 : t % (beat * 2) >= beat) want.add('Mouse2');
      if (o.foot) want.add(o.dir < 0 ? 'KeyA' : 'KeyD');
      if (o.down && t % 90 < 16) {
        // ngắm phép ở xa trong lúc đang treo
        x = o.tx;
        y = o.ty;
      }
    }
    if (m === 'grab') {
      if (o.aim && foe) {
        x = foe.x + foe.w / 2 + (r() - 0.5) * 4;
        y = foe.y + 6 + (r() - 0.5) * 4;
      } else if (t % 44 > 14) {
        x = b.x + o.dir * 5;
        y = BB.worldHooks.surfaceY(x, b.y + 8) + 1.2;
      } else if (t % 44 > 7) x = sh.wx - b.face * 5;
      else x = sh.wx + b.face * 9;
      if (o.ra) {
        if (t % 44 > 3) want.add('Mouse0'); // nắm bằng chính nút tay
      } else if (t % 44 > 3) want.add('KeyG');
      if (o.foot && t === 8) want.add('KeyX');
      if (o.down) want.add('KeyS');
    }
    if (m === 'arm') {
      const mine = WE.list.find(w => w.holder === b);
      if (!o.arm) Object.assign(o, { arm: 1 + Math.floor(r() * 8), two: r() < 0.45, cell: r(), beat: 12 + Math.floor(r() * 18) });
      if (mine && mine.lodged) {
        // vũ khí cắm chặt: kéo ngược theo thân nó để rút ra, thỉnh thoảng bỏ đó hoặc kéo sai hướng
        const q = WE.toWorld(mine, mine.gripFront.lx, mine.gripFront.ly),
          back = Math.cos(mine.ang) > 0 ? -1 : 1,
          wrong = o.down && t % 50 > 38 ? -1 : 1;
        x = q.x - Math.cos(mine.ang) * 24 * wrong;
        y = q.y - Math.sin(mine.ang) * 24 * wrong;
        if (grip && !(o.hop && t % 70 < 4)) want.add(grip);
        if (o.two) want.add(grip === 'Mouse0' ? 'Mouse2' : 'Mouse0');
        if (o.foot) want.add(back < 0 ? 'KeyA' : 'KeyD');
      } else if (mine) {
        const turn = foe && Math.abs(near) < 40 ? side : o.dir,
          u = (t % o.beat) / o.beat;
        let a = o.ang,
          d = o.rad;
        if (o.arm === 1) [a, d] = [1.2 - u * 3, 10]; // bổ từ trên xuống trước mặt
        if (o.arm === 2) [a, d] = [(o.foot ? 0.1 : -0.3) + (r() - 0.5) * 0.1, 3 + 13 * Math.abs(Math.sin(u * 6.28))]; // đâm
        if (o.arm === 3) [a, d] = [0.4 + Math.sin(u * 6.28) * 1.3, 13]; // quét sát đất
        if (o.arm === 5) [a, d] = [2.9 - 0.4 * Math.sin(u * 6.28), 9]; // giật ngược ra sau
        if (o.arm === 6) [a, d] = [0.7 + o.cell * 0.9, 2 + 15 * Math.abs(Math.sin(u * 6.28))]; // cắm xuống đất
        if (o.arm === 7) [a, d] = [1.7 - Math.min(1, u * 1.6) * 3.6, 14]; // bổ hết tầm xuống đất
        if (o.arm === 8) [a, d] = [-0.9 + u * 0.4, u > 0.5 ? 3 : 18]; // đâm chếch lên
        x = sh.wx + Math.cos(a) * d * turn;
        y = sh.wy + Math.sin(a) * d;
        if (drop > 0) drop--;
        else if (r() < 0.006) drop = 5;
        if (!drop && grip) want.add(grip);
        if (o.two && !(t % 60 > 52)) {
          if (t % 60 > 44) {
            const q = WE.toWorld(mine, mine.gripFront.lx, mine.gripFront.ly);
            x = q.x;
            y = q.y;
          }
          want.add(grip === 'Mouse0' ? 'Mouse2' : 'Mouse0');
        }
        if (o.down && t === 9) want.add('KeyX');
        if (o.hop && Math.abs(near) > 12 && (foe.isBoss || Math.abs(near) < 200)) want.add(side > 0 ? 'KeyD' : 'KeyA');
        if (o.arm === 5 && o.foot) want.add(turn > 0 ? 'KeyA' : 'KeyD');
      } else {
        const far = w => Math.abs(w.wx - b.x) + Math.abs(w.wy - b.y - 9) * 0.5,
          near3 = WE.list
            .filter(q => !q.holder && !q.dead && q.live > 1)
            .sort((p1, p2) => far(p1) - far(p2))
            .slice(0, 3),
          w = near3[Math.floor(o.cell * near3.length)];
        if (w && far(w) < 200) {
          const live = [];
          for (let i = 0; i < w.mat.length; i++) if (w.mat[i]) live.push(i);
          const i = live[Math.floor(o.cell * live.length)],
            q = o.aim ? WE.toWorld(w, (i % w.w) + 0.5, Math.floor(i / w.w) + 0.5) : WE.toWorld(w, w.gripFront.lx, w.gripFront.ly);
          x = q.x;
          y = q.y - 0.3;
          if (Math.abs(q.x - b.x) > 6) want.add(q.x > b.x ? 'KeyD' : 'KeyA');
          else if (t % 64 > 4) {
            grip = o.la ? 'Mouse0' : o.ra ? 'Mouse2' : 'KeyG';
            want.add(grip);
          }
          if (held.has(grip) && b.grasp && (b.grasp.front || b.grasp.back)) want.add(grip);
        } else want.add(o.dir < 0 ? 'KeyA' : 'KeyD');
      }
    }
    if (m === 'brace') want.add('KeyS');
    if (m === 'cast') {
      if (o.aim && foe) {
        x = foe.x + foe.w / 2 + (r() - 0.5) * 12;
        y = foe.y + 8 + (r() - 0.5) * 12;
      } else {
        x = o.tx;
        y = o.ty;
      }
      const s = o.start - t;
      if (s > 2 && s < 2 + o.hold) want.add(o.la ? 'Mouse0' : 'Mouse2');
      if (s > 1 + o.hold && s < 6 + o.hold) x += o.dir * (s - o.hold) * 14; // vẩy tay khi thả
      if (r() < 0.04) want.add('KeyF');
      if (r() < 0.02) want.add('ShiftLeft');
      if (o.foot) want.add(o.dir < 0 ? 'KeyA' : 'KeyD');
    }
    if ((o.jump && t % 30 < 4 && m !== 'arm') || (fallen && m !== 'brace' && m !== 'grab')) want.add('KeyW');
    if (r() < 0.0015) want.add('Tab');
    const at = (f * 1000) / 60;
    for (const c of held) if (!want.has(c)) key(c, false, at);
    for (const c of want) if (!held.has(c)) key(c, true, at);
    if (r() < 0.004 && !want.has('Mouse0')) {
      // bấm rồi nhả ngay giữa hai khung
      key('Mouse0', true, at + 1);
      key('Mouse0', false, at + 2);
    }
    held = want;
    const reach = Math.hypot(x - ax, y - ay),
      k = reach > 0 ? Math.min(1, (m === 'cast' ? 16 : 40) / reach) : 0;
    ax += (x - ax) * k;
    ay += (y - ay) * k;
    const inside = !(f % 400 > 385);
    dev.inject({ type: 'move', x: clamp(ax, 0, 479.9), y: clamp(ay, 0, 255.9), inside });
    if (r() < 0.02) dev.inject({ type: 'wheel', notches: r() < 0.5 ? 1 : -1 });
  };
}
// hai nút chuột đi qua mặt nạ nút như trình duyệt, còn lại là phím
let mouse = 0;
function key(code, down, t) {
  if (code === 'Mouse0' || code === 'Mouse2') {
    mouse = down ? mouse | (code === 'Mouse0' ? 1 : 2) : mouse & ~(code === 'Mouse0' ? 1 : 2);
    dev.inject({ type: 'buttons', mask: mouse });
  } else dev.inject({ type: 'key', code, down, t });
}

// ---------------------------------------------------------------- dựng trận
function resetWorld(seed) {
  BB.input.reset(); // nhả nút của trận trước, có thể rút số ngẫu nhiên nên phải trước khi gieo hạt
  BB.input.holdCur = BB.input.lastCur = null;
  PX.players = [];
  PX.seedRng(seed);
  Object.assign(PX.SIM, { gravity: true, heat: true, structure: true, speed: 1, paused: false });
  PX.frame = 0;
  PX.upd.fill(0);
  PX.nextChunkId = 1;
  PX.lastStructFrame = 0;
  PX.urgent = PX.loadDirty = false;
  GM.state = 'fight';
  for (const a of [PX.load, PX.hang, PX.gnd]) a.fill(0);
  PX.hitstop = SK.slowmo = 0;
  GM.sbDummy = null;
  Object.assign(SK.free, { player: null, r: 11, inside: true, mx: 240, my: 160, fastMana: true });
  SK.fxRings = [];
  SK.fxStreaks = [];
  GM.pressed.clear();
  dev.inject({ type: 'blur' });
  mouse = 0;
  worldFrame = 0;
  BB._fxFrame = -1;
  BB.ledger = {};
  clumps.length = 0;
  BB.rigidBodies = [];
  WE.clear();
  WE.frame = 0;
  Core.Ledger.reset();
}

/** Việc xảy ra từ ngoài lên võ sĩ thứ n, đầu khung (cùng thứ tự với EmbodyGoldenTests.Apply). */
const BLOW = ['neutral', 'earth', 'water', 'fire', 'wind'];
const OPS = [
  (p, v) => FT.hitFighter(p, { damage: 9, element: BLOW[Math.abs(v) % 10], kx: v < 0 ? -160 : 160, ky: -70, stun: 0.25 }),
  (p, v) => {
    // một khối đang chở: dời người đi một quãng
    p.x += v;
  },
  (p, v) => FT.applyStatus(p, 'entangled', v),
  (p, v) => (p.hp = p.maxHp * v),
  (p, v) => {
    // kéo võ sĩ này tới sát người chơi, lệch ngang v ô tính từ giữa thân
    const me = PX.players[0];
    p.x = me.x + me.w / 2 + v - p.w / 2;
    p.y = me.y + me.h - p.h - 1;
    p.vx = p.vy = 0;
  },
  // đổ một đống sỏi (v = 0), đất (1), bùn (2), gỗ (3), đá (4) hay sắt (5) quanh chân người này
  (p, v) =>
    SK.runVerbs(
      { spawn: { m: ['GRAVEL', 'DIRT', 'MUD', 'WOOD', 'STONE', 'IRON'][v], count: 90, r: 9, place: true } },
      p.x + p.w / 2,
      p.y + p.h - 2,
      { silent: true },
    ),
  // đặt vũ khí thứ n (theo thứ tự công thức) nằm trên mặt đất ở cột v
  (p, v, n) => WP.dropAt(ARMS[n], v),
  // người thứ n ném một vũ khí vào người chơi. v = số thứ tự công thức · 1000 + tốc độ + phần lẻ (ném lệch và xoay bao nhiêu)
  (p, v) => {
    const me = PX.players[0],
      kind = Math.floor(v / 1000),
      speed = Math.floor(v) % 1000,
      off = v - Math.floor(v),
      dir = me.x + me.w / 2 >= p.x + p.w / 2 ? 1 : -1,
      x = p.x + p.w / 2 + dir * 8,
      y = p.y + 5,
      a = Math.atan2(me.y + me.h / 2 - y, me.x + me.w / 2 - x) + (off - 0.5) * 0.5;
    WE.throw(WP.spawn(ARMS[kind], x, y, { ang: a }), Math.cos(a) * speed, Math.sin(a) * speed, (off - 0.5) * 18, p);
  },
  // rèn vũ khí thứ n ngay cạnh người chơi, lệch ngang v ô, cao hơn đầu 8 ô: chỗ lò rèn thả vũ khí ra
  (p, v, n) => WP.spawn(ARMS[n], PX.players[0].x + PX.players[0].w / 2 + v, PX.players[0].y - 8),
  // rèn vũ khí thứ n từ ô thật quanh chân người chơi, lệch ngang v ô; thiếu chất thì thôi
  (p, v, n) => {
    const me = PX.players[0],
      preset = WE.PRESETS[ARMS[n]];
    try {
      WP.forgeHere(preset.bp, preset.recipe, me.x + me.w / 2 + v, me.y + me.h, 14);
    } catch (e) {
      if (!/^Không (đủ vật liệu|lấy đủ)/.test(e.message)) throw e;
    }
  },
  // phóng vũ khí thứ n cắm chéo xuống đất cạnh người chơi, lệch ngang v ô
  (p, v, n) => {
    const me = PX.players[0],
      a = Math.PI / 2 + v * 0.04;
    WE.throw(WP.spawn(ARMS[n], me.x + me.w / 2 + v, me.y + 2, { ang: a }), Math.cos(a) * 210, Math.sin(a) * 210, 0, me);
  },
];

function trace(name, plan, seed) {
  GM.mode = plan.boss ? 'boss' : plan.human === false ? 'auto4' : 'free';
  resetWorld(seed);
  const r = rng(seed * 31 + 5);
  if (plan.boss) BP.bind();
  GM.buildFreeArena(plan.map);
  PX.clearDynamic();
  PX.players = [];
  const fighters = plan.fighters.map((id, k) => ({
    id,
    x: plan.xs[k],
    face: k === 0 ? 1 : -1,
    team: k,
    slot: k,
    human: k === 0 && plan.human !== false,
    bot: !(k === 0 && plan.human !== false) && id !== 'bia',
    immortal: plan.immortal !== false || id === 'bia',
    body: !(plan.boxes || []).includes(k),
  }));
  PX.players = fighters.map(f => {
    let p;
    if (f.bot) p = GM.freeBot(f.id, f.x, f.face, f.team, f.slot, '#fff');
    else {
      p = GM.standOnGround(
        FT.makeFighter(f.id, f.x, f.face, { team: f.team, slotIdx: f.slot, dummy: f.immortal, script: f.human ? null : GM.idle }),
      );
      if (f.human) SK.makeHand(p, { r: SK.free.r });
    }
    p.dummy = f.immortal;
    return p;
  });
  if (plan.boss) {
    const def = BE.get(plan.boss),
      y = def.body.mode === 'hang' ? 40 : PX.surfaceBelow(260, 120) - def.size.h;
    PX.players.push(BE.spawn(plan.boss, 260 - def.size.w / 2, y, { difficulty: 'normal' }));
    FT.link(PX.players[0], PX.players[1]);
  } else {
    if (PX.players.length > 1) PX.players[0].opponent = PX.players[1];
    PX.players.forEach(p => p.isBot && FT.pickBotTarget(p));
  }
  let id = 9001;
  fighters.forEach((f, k) => f.body && bodyState.prepare(BB.attach(PX.players[k], undefined, { id: id++ })));
  if (fighters[0].human) SK.free.player = PX.players[0];
  const me = fighters[0].human ? PX.players[0] : null,
    R = new Recorder(name, { seed, map: plan.map, boss: plan.boss, fighters }),
    drive = me && player(seed, plan.favor),
    seen = {};
  for (let f = 0; f < plan.frames; f++) {
    const ops = [];
    if (plan.rate)
      fighters.forEach((g, n) => {
        if (r() >= plan.rate) return;
        const q = r();
        if (q < 0.6) ops.push([0, n, (r() < 0.5 ? -1 : 1) * (10 + Math.floor(r() * 5))]);
        else if (q < 0.8) ops.push([1, n, (r() - 0.5) * 12]);
        else ops.push([2, n, 0.5 + r()]);
      });
    if (plan.summon && f % plan.summon === 40)
      ops.push([4, 1 + (Math.floor(f / plan.summon) % (fighters.length - 1)), (r() < 0.5 ? -1 : 1) * (8 + r() * 5)]);
    if (plan.pour && f % plan.pour === 15) ops.push([5, 0, Math.floor(r() * (plan.arms ? 6 : 3))]);
    if (plan.arms && f === 2)
      for (let k = 0; k < plan.arms; k++) ops.push([6, Math.floor(r() * ARMS.length), plan.xs[0] + (r() - 0.5) * 120]);
    if (plan.arms && f % 240 === 130) ops.push([8, Math.floor(r() * ARMS.length), (r() - 0.5) * 24]);
    if (plan.arms && f % 170 === 60) ops.push([9, Math.floor(r() * ARMS.length), (r() - 0.5) * 24]);
    if (plan.stick && f % plan.stick === 30)
      ops.push([
        10,
        ARMS.indexOf(['thuong_sat', 'kiem_sat', 'riu_sat', 'thuong_go'][Math.floor(r() * 4)]),
        (r() < 0.5 ? -1 : 1) * (4 + r() * 8),
      ]);
    if (plan.hurl && f % plan.hurl === plan.hurl - 5)
      ops.push([
        7,
        fighters.length > 1 ? 1 + Math.floor(r() * (fighters.length - 1)) : 0,
        Math.floor(r() * ARMS.length) * 1000 + 70 + Math.floor(r() * 220) + Math.floor(r() * 1024) / 1024,
      ]);
    for (const [op, n, v] of ops) OPS[op](PX.players[n], v, n);
    if (drive) drive(f);
    GM.step(DT);
    R.after(me, ops);
    const at = (k, v) => v && (seen[k] = (seen[k] || 0) + 1);
    for (const p of PX.players) {
      const b = p.be;
      if (!b || !b.alive) continue;
      at('leo', b.limbCtrl.climbing);
      at('bò', b.limbCtrl.proneGripping);
      at('trèo mép', b.limbCtrl.mantle);
      at('ngã', b.locomotion.balanceState === 'fallen');
      at('nước', b.locomotion.subFrac > 0);
    }
    at('cầm đất', clumps.length);
    for (const w of WE.list) {
      at('vũ khí ' + w.state, true);
      at('hai tay', w.holder && w.heldSides.front && w.heldSides.back);
      at('kẹt trên tay', w.holder && w.lodged);
    }
    for (const h of ['lmb', 'rmb']) at(h + ':' + BB.input.arbiter.hands[h].owner, BB.input.arbiter.hands[h].owner);
  }
  const size = R.save();
  console.log(
    name.padEnd(20) +
      plan.frames +
      ' khung · ' +
      (size / 1024).toFixed(0) +
      ' KB · đòn ' +
      BB.strikes.count +
      ' ném ' +
      BB.strikes.thrown +
      ' · nhận ' +
      PX.players.map(p => p.taken.toFixed(0)).join('/') +
      ' · ' +
      Object.entries(seen)
        .map(([k, v]) => k + ' ' + v)
        .join(', ') +
      (plan.arms
        ? ' · ' + ['hits', 'lodges', 'clashes', 'terrainCut', 'chips', 'breaks'].map(k => k + ' ' + WE.stats[k]).join(' ')
        : ''),
  );
  BB.strikes.count = BB.strikes.thrown = 0;
}

const HERO = ['thach', 'viem', 'lam', 'phong', 'diep'],
  MAPS = ['elem', 'arena', 'lab', 'bossCave'],
  pick = (a, s) => a[s % a.length];
const PLANS = {
  bots: s => ({
    human: false,
    map: pick(MAPS, s),
    fighters: [0, 1, 2, 3].map(k => pick(HERO, s + k)),
    xs: [36, 156, 315, 435],
    frames: 1200,
  }),
  death: s => ({
    human: false,
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), pick(HERO, s + 2), 'thach'],
    xs: [160, 240, 320],
    frames: 1500,
    immortal: false,
  }),
  duel: s => ({ map: pick(MAPS, s), fighters: [pick(HERO, s), pick(HERO, s + 3)], xs: [150, 260], frames: 1500 }),
  punch: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), 'bia', 'bia'],
    boxes: s % 2 ? [2] : [],
    xs: [200, 214, 240],
    favor: 'punch',
    summon: 70,
    frames: 1200,
  }),
  kick: s => ({
    map: pick(MAPS, s + 1),
    fighters: [pick(HERO, s + 1), 'bia', pick(HERO, s)],
    xs: [200, 214, 300],
    favor: 'kick',
    boxes: [1],
    summon: 60,
    frames: 1200,
  }),
  grab: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), 'bia'],
    xs: [120, 136],
    favor: 'grab',
    summon: 130,
    pour: 90,
    frames: 1200,
  }),
  climb: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), 'bia'],
    xs: [pick([60, 150, 240, 330, 420], s), 300],
    favor: 'climb',
    frames: 1500,
  }),
  cast: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), pick(HERO, s + 1)],
    xs: [150, 260],
    favor: 'cast',
    frames: 1200,
    boxes: s % 2 ? [1] : [],
  }),
  knock: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), pick(HERO, s + 2), 'bia'],
    xs: [150, 260, 200],
    rate: 0.02,
    frames: 1200,
  }),
  boss: s => ({
    map: 'bossCave',
    boss: pick(
      [
        'nhen-re-co-thu',
        'bach-tuc-co-xuong',
        'coc-hut-khi-ap',
        'cu-hanh-co-co',
        'cu-thu-co-thanh',
        'dan-dao-trung',
        'dan-giac-phong',
        'lo-co-nham-tuong',
      ],
      s,
    ),
    fighters: [pick(HERO, s)],
    xs: [48],
    frames: 1200,
  }),
};
// trận có vũ khí: arms = số vũ khí nằm sẵn trên sân, hurl = cứ ngần ấy khung lại có người ném một vũ khí vào người chơi
const BOSSES = ['nhen-re-co-thu', 'cu-hanh-co-co', 'cu-thu-co-thanh', 'dan-giac-phong', 'lo-co-nham-tuong'];
const ARMED = {
  swing: s => ({
    map: pick(MAPS, s),
    fighters: [pick(HERO, s), 'bia', 'bia'],
    boxes: s % 2 ? [2] : [],
    xs: [200, 220, 170],
    favor: 'arm',
    arms: 6,
    summon: 90,
    pour: 260,
    frames: 1500,
  }),
  hurl: s => ({
    map: pick(MAPS, s + 1),
    fighters: [pick(HERO, s + 1), 'bia', pick(HERO, s)],
    boxes: s % 3 === 0 ? [1] : [],
    xs: [200, 260, 150],
    favor: 'arm',
    arms: 2,
    hurl: 45,
    pour: 300,
    frames: 1200,
  }),
  pull: s => ({
    map: pick(['elem', 'lab', 'arena'], s),
    fighters: [pick(HERO, s), 'bia'],
    xs: [200, 225],
    favor: 'arm',
    arms: 1,
    stick: 100,
    frames: 1200,
  }),
  fight: s => ({
    map: pick(MAPS, s + 2),
    fighters: [pick(HERO, s + 2), pick(HERO, s)],
    xs: [180, 260],
    favor: 'arm',
    arms: 5,
    hurl: 200,
    immortal: s % 3 !== 0,
    rate: 0.004,
    frames: 1500,
  }),
  boss: s => ({
    map: 'bossCave',
    boss: pick(BOSSES, s),
    fighters: [pick(HERO, s)],
    xs: [48],
    favor: 'arm',
    arms: 2,
    frames: 1200,
  }),
};
const only = process.argv[2] ? new RegExp(process.argv[2]) : null;
const list = [...Object.entries(PLANS).map(p => ['embody-', ...p]), ...Object.entries(ARMED).map(p => ['wield-', ...p])];
list.forEach(([kind, key, plan], k) => {
  for (let s = 1; s <= SEEDS; s++) {
    const name = kind + key + '-' + s;
    if (!only || only.test(name)) trace(name, plan(s), 20000 + k * 1000 + s);
  }
});

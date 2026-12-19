// Thế giới mẫu và kịch bản ngẫu nhiên có hạt giống để chạy BodyEngine MỘT MÌNH: lưới ô tĩnh, vài cơ thể, người lái giả (đi, chạy,
// đấm, đá, leo, nắm, gồng), bot, và đòn từ ngoài (chém, đập, lửa, nước, giáp đá, hồi phục). Bản C# dựng cùng thế giới ở BodyLab.cs.
'use strict';
const GW = 480,
  GH = 256;
// mã chất như bản C# (Battle.Model.Mat): [khoá BodyEngine, rắn, ma sát, lún]
const MATS = [
  ['EMPTY', 0, 0.85, 0],
  ['BED', 1, 0.95, 0],
  ['STONE', 1, 0.95, 0],
  ['DIRT', 1, 0.72, 0.06],
  ['WOOD', 1, 0.78, 0],
  ['GRAVEL', 1, 0.52, 0.25],
  ['WATER', 0, 0.24, 0.15],
];
MATS[12] = ['MUD', 1, 0.3, 0.7];
const ID = {},
  MU = new Float32Array(16),
  SINK = new Float32Array(16);
MATS.forEach(([k, , mu, sink], m) => {
  ID[k] = m;
  MU[m] = mu;
  SINK[m] = sink;
});
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
function mulberry(seed) {
  let s = seed | 0;
  return () => {
    s = (s + 0x6d2b79f5) | 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function newWorld(BE, seed) {
  const grid = new Uint8Array(GW * GH),
    rnd = mulberry(seed);
  const at = (x, y) => (x < 0 || x >= GW || y < 0 || y >= GH ? ID.BED : grid[y * GW + x]);
  const solidAt = (x, y) => {
    const ix = Math.floor(x),
      iy = Math.floor(y);
    if (ix < 0 || ix >= GW || iy >= GH) return true;
    return iy >= 0 && MATS[grid[iy * GW + ix]][1] === 1;
  };
  const W = { grid, entities: [], frame: 0, given: 0, taken: 0, casts: 0, logs: [] };
  W.fill = (x0, y0, x1, y1, m) => {
    for (let y = Math.max(0, y0); y <= Math.min(GH - 1, y1); y++)
      for (let x = Math.max(0, x0); x <= Math.min(GW - 1, x1); x++) grid[y * GW + x] = ID[m];
  };
  const wh = (W.wh = {
    rng: { next: rnd },
    rigidBodies: [],
    getEntities: () => W.entities,
    getWeightBlocks: () => [],
    surfaceY(wx, yHint) {
      const x = clamp(Math.floor(wx), 0, GW - 1);
      let y = Math.max(0, Math.floor((yHint ?? 160) - 18));
      while (y < GH - 1 && !solidAt(x, y)) y++;
      return y;
    },
    isSolidAt: (x, y) => solidAt(x, y),
    sampleCellInfo(x, y) {
      const m = at(Math.floor(x), Math.floor(y));
      return { solid: solidAt(x, y), mu: MU[m], sink: SINK[m], matKey: MATS[m][0] };
    },
    sampleGround(wx, yHint) {
      const ix = clamp(Math.floor(wx), 2, GW - 3),
        sy = wh.surfaceY(ix, yHint);
      let m = at(ix, sy);
      for (let dy = 1; dy <= 2; dy++)
        if (at(ix, sy - dy) === ID.WATER) {
          m = ID.WATER;
          break;
        }
      const yL = wh.surfaceY(ix - 2, sy - 8),
        yR = wh.surfaceY(ix + 2, sy - 8),
        jumpL = Math.abs(yL - sy) > 4,
        jumpR = Math.abs(yR - sy) > 4;
      let dx = 4,
        dy = yR - yL;
      if (jumpL && !jumpR) {
        dx = 2;
        dy = yR - sy;
      } else if (jumpR && !jumpL) {
        dx = 2;
        dy = sy - yL;
      } else if (jumpL && jumpR) dy = 0;
      const inv = 1 / Math.hypot(dx, dy);
      return { surfaceY: sy, nx: dy * inv, ny: -dx * inv, mu: MU[m], sink: SINK[m], matKey: MATS[m][0], solid: solidAt(ix, sy) };
    },
    spawnPart(x, y, matKey) {
      if (['GRAVEL', 'LOOSE_DIRT', 'MUD'].includes(matKey)) W.given++;
    },
    spawnDebris() {},
    spark() {},
    onSlashVisual() {},
    onImpactLog(msg) {
      W.logs.push(String(msg));
    },
    isHeadInWater: (x, y) => at(Math.floor(x), Math.floor(y)) === ID.WATER,
    takeMatter(wx, wy, maxCells, keys) {
      const ok = m => m > 1 && m !== ID.WATER && keys.includes(MATS[m][0]),
        ix = Math.floor(wx),
        iy = Math.floor(wy);
      let seed = -1;
      for (let r = 0; r <= 2 && seed < 0; r++)
        for (let dy = -r; dy <= r && seed < 0; dy++)
          for (let dx = -r; dx <= r; dx++) {
            const x = ix + dx,
              y = iy + dy;
            if (x < 4 || x >= GW - 4 || y < 1 || y >= GH - 1 || !ok(grid[y * GW + x])) continue;
            seed = y * GW + x;
            break;
          }
      if (seed < 0) return null;
      const m = grid[seed],
        taken = [],
        queue = [seed],
        seen = new Set(queue);
      while (queue.length && taken.length < maxCells) {
        let best = 0;
        for (let q = 1; q < queue.length; q++) if (queue[q] < queue[best]) best = q;
        const i = queue.splice(best, 1)[0];
        taken.push(i);
        for (const j of [i - GW, i - 1, i + 1, i + GW])
          if (j >= 0 && j < grid.length && !seen.has(j) && grid[j] === m) {
            seen.add(j);
            queue.push(j);
          }
      }
      let sx = 0,
        sy = 0;
      for (const i of taken) {
        grid[i] = 0;
        sx += (i % GW) + 0.5;
        sy += ((i / GW) | 0) + 0.5;
      }
      W.taken += taken.length;
      return { matKey: MATS[m][0], count: taken.length, x: sx / taken.length, y: sy / taken.length, col: '#8d90a8' };
    },
    sampleWaterSubmersion(f) {
      const none = { subFrac: 0, subArea: 0, subLungArea: 0 },
        cx = Math.floor(f.x),
        wet = (dx, dy) => at(cx + dx, Math.floor(f.y + dy)) === ID.WATER;
      if (!f.alive || !(wet(0, 17) || wet(0, 10) || wet(-3, 17) || wet(3, 17))) return none;
      const step = Math.max(1, f.dens),
        cell = (step * step) / (f.dens * f.dens),
        { LUNG, FAT } = BE.Materials.ids;
      let all = 0,
        sub = 0,
        lung = 0,
        fat = 0;
      for (const pt of f.order) {
        if (pt.id === 'cloak' || pt.liveCount === 0) continue;
        for (let y = 0; y < pt.h; y += step)
          for (let x = 0; x < pt.w; x += step) {
            const lv = pt.layer[y * pt.w + x];
            if (!lv) continue;
            all += cell;
            const p = BE.Anatomy.localToWorld(pt, x, y);
            if (at(Math.floor(p.wx), Math.floor(p.wy)) !== ID.WATER) continue;
            sub += cell;
            if (lv === LUNG) lung += cell;
            else if (lv === FAT) fat += cell;
          }
      }
      return { subFrac: all > 0 ? clamp(sub / all, 0, 1) : 0, subArea: sub, subLungArea: lung, subFatArea: fat };
    },
    onLimbElementCast() {
      W.casts++;
    },
  });
  return W;
}

// ------------------------------------------------------------------------------------------------ kịch bản
const BUILDS = ['thach', 'viem', 'lam', 'phong', 'bia', 'dovat'];
function terrain(W, r, kind) {
  W.fill(0, 222, GW - 1, GH - 1, 'STONE');
  W.fill(0, 252, GW - 1, GH - 1, 'BED');
  if (kind === 'flat') return;
  if (kind === 'soft') {
    // nền rời toàn sân: bốc, cạy và ném
    W.fill(0, 216, GW - 1, 221, 'GRAVEL');
    W.fill(120, 214, 239, 221, 'DIRT');
    W.fill(240, 215, 359, 221, 'MUD');
    return;
  }
  if (kind === 'walls') {
    // nhiều tường cao để leo, búng đà, trèo mép
    for (let x = 40; x < 450; x += 56 + ((r() * 30) | 0)) {
      const w = 12 + ((r() * 16) | 0),
        h = 30 + ((r() * 70) | 0);
      W.fill(x, 222 - h, x + w, 221, ['STONE', 'DIRT', 'WOOD'][(r() * 3) | 0]);
    }
    return;
  }
  const mats = ['DIRT', 'GRAVEL', 'MUD', 'WOOD', 'STONE'];
  for (let x = 20; x < 460;) {
    const w = 14 + ((r() * 46) | 0),
      t = r(),
      m = mats[(r() * mats.length) | 0];
    if (t < 0.3) W.fill(x, 222, x + w, 225 + ((r() * 8) | 0), m);
    else if (t < 0.42) W.fill(x, 222, x + w, 234 + ((r() * 10) | 0), 'WATER');
    else if (t < 0.56) W.fill(x, 220 - ((r() * 9) | 0), x + w, 221, m);
    else if (t < 0.68) W.fill(x, 206 - ((r() * 44) | 0), x + (w >> 1), 221, m === 'MUD' ? 'STONE' : m);
    else if (t < 0.78) for (let k = 0; k < w; k++) W.fill(x + k, 222 - (k >> 1), x + k, 221, m === 'WOOD' ? 'DIRT' : m);
    else if (t < 0.88) {
      const y = 180 + ((r() * 24) | 0);
      W.fill(x, y, x + w, y + 4, 'STONE');
    }
    x += w + 8 + ((r() * 24) | 0);
  }
}

// người lái giả: giữ một kiểu chơi vài chục khung rồi đổi. favor: kiểu chơi hay dùng của kịch bản này
function pilot(seed, favor) {
  const r = mulberry(seed ^ 0x51ab),
    MODES = [
      ['walk', 0.22],
      ['run', 0.34],
      ['punch', 0.52],
      ['kick', 0.62],
      ['climb', 0.76],
      ['grab', 0.88],
      ['brace', 0.94],
      ['idle', 1],
    ];
  let t = 0,
    o = null;
  const pick = () => {
    const q = r();
    return favor && r() < 0.65 ? favor : MODES.find(m => q < m[1])[0];
  };
  return (f, W) => {
    if (t-- <= 0 || !o) {
      t = 12 + ((r() * 70) | 0);
      o = {
        mode: pick(),
        dir: r() < 0.5 ? -1 : 1,
        la: r() < 0.6,
        ra: r() < 0.5,
        jump: r() < 0.35,
        foot: r() < 0.5,
        ang: r() * 6.283,
      };
      Object.assign(o, {
        rad: 4 + r() * 12,
        spin: (r() - 0.5) * 0.5,
        lock: r() < 0.15,
        aim: r() < 0.4,
        down: r() < 0.3,
        hop: r() < 0.5,
      });
      if (o.mode === 'climb') t += 60;
    }
    const ls = f.locomotion.balanceState,
      fallen = ls === 'fallen' || ls === 'getup',
      shaky = ls === 'stumble' || fallen,
      m = o.mode,
      sh = f.skeleton.joints.frontShoulder,
      foe = W.entities.find(e => e !== f);
    o.ang += o.spin;
    let x = sh.wx + Math.cos(o.ang) * o.rad,
      y = sh.wy + Math.sin(o.ang) * o.rad,
      la = m === 'punch' && o.la,
      ra = m === 'punch' && o.ra;
    if (m === 'climb') {
      // kéo chuột từ trên xuống rồi vung lên lại; đổi tay theo nhịp, có lúc chỉ một tay, có lúc vẩy nhanh
      const beat = o.hop ? 22 : 34,
        k = (t % beat) / beat;
      x = sh.wx + o.dir * (3.5 + r() * 2);
      y = sh.wy - 6 + (1 - k) * 14;
      la = o.la ? t % (beat * 2) > 5 : t % (beat * 2) < beat;
      ra = o.ra ? (t + beat) % (beat * 2) > 5 : t % (beat * 2) >= beat;
    }
    if (m === 'grab') {
      if (o.aim && foe) {
        x = foe.x + (r() - 0.5) * 4;
        y = foe.y + 6 + (r() - 0.5) * 4;
      } else if (t % 44 > 14) {
        x = f.x + o.dir * 5;
        y = W.wh.surfaceY(x, f.y + 8) + 1.2;
      } else if (t % 44 > 7) x = sh.wx - f.face * 5;
      else x = sh.wx + f.face * 9;
    }
    if (m === 'punch' && o.aim && foe) {
      x = foe.x + (t % 12 < 6 ? 0 : -f.face * 9);
      y = foe.y + 5;
    }
    const dir = m === 'walk' || m === 'run' ? o.dir : m === 'climb' && o.foot ? o.dir : 0,
      up = (o.jump && t % 30 < 4) || (fallen && m !== 'brace' && m !== 'grab'),
      low = m === 'brace' || (m === 'grab' && o.down);
    return {
      moveDir: dir,
      wantJump: !shaky && up,
      sprint: m === 'run' && !shaky,
      assistLevel: shaky ? 0.62 : 0.88,
      balanceCtrl: {
        leanX: shaky ? dir : 0,
        pitch: low ? -1 : 0,
        brace: low && dir === 0,
        stanceLock: !fallen && low,
        stepTrigger: up && shaky && !fallen,
        handBraceTarget: null,
        manualGetup: true,
        riseHold: fallen && !low && up,
        stayLow: fallen && low,
        rollDir: fallen ? dir : 0,
      },
      limbCtrl: {
        enabled: true,
        cursorX: x,
        cursorY: y,
        hoverAim: true,
        leftArm: la,
        rightArm: ra,
        backKick: m === 'kick' && o.foot && t % 26 > 13,
        frontKick: m === 'kick' && !o.foot && t % 26 > 13,
        backFootAim: m === 'kick' && o.aim && o.foot,
        frontFootAim: m === 'kick' && o.aim && !o.foot,
        stomp: low,
        grab: m === 'grab' && t % 44 > 3,
        lock: o.lock && t === 8,
        elemCast: false,
      },
    };
  };
}

// bot: chỉ đi, nhảy, tự đứng dậy; không lái tay chân
function bot(seed) {
  const r = mulberry(seed ^ 0x77e1);
  let t = 0,
    dir = 0,
    jump = false;
  return f => {
    if (t-- <= 0) {
      t = 20 + ((r() * 80) | 0);
      dir = r() < 0.25 ? 0 : r() < 0.5 ? -1 : 1;
      jump = r() < 0.5;
    }
    const ls = f.locomotion.balanceState,
      fallen = ls === 'fallen' || ls === 'getup';
    if (dir) f.face = dir;
    return {
      moveDir: dir,
      wantJump: !fallen && jump && t % 37 < 3,
      sprint: false,
      assistLevel: 0.88,
      limbCtrl: null,
      balanceCtrl: {
        leanX: 0,
        pitch: 0,
        brace: false,
        stanceLock: false,
        stepTrigger: false,
        manualGetup: true,
        riseHold: fallen,
        stayLow: false,
        rollDir: 0,
      },
    };
  };
}

// đòn và tác động từ ngoài
function events(r, W, rate) {
  const out = [];
  W.entities.forEach((f, k) => {
    if (r() >= rate) return;
    const q = r(),
      dir = r() < 0.5 ? -1 : 1,
      x = f.x + (r() - 0.5) * 8,
      y = f.y + r() * 18;
    if (q < 0.28) out.push({ op: 'push', k, v: [dir * (20 + r() * 260), -r() * 120, (r() - 0.5) * 12] });
    else if (q < 0.46) out.push({ op: 'crush', k, v: [x, y, dir * r() * 160, -r() * 60, 2.5 + r() * 2, 40 + r() * 320] });
    else if (q < 0.6) {
      const a = (r() - 0.5) * 1.2;
      out.push({
        op: 'slash',
        k,
        v: [x - dir * 9, y - a * 9, x + dir * 9, y + a * 9, 80 + r() * 420, r() < 0.7 ? 0 : 1, (r() * 4) | 0],
      });
    } else if (q < 0.74) out.push({ op: 'heat', k, v: [x, y, 4 + r() * 4, 60 + r() * 170] });
    else if (q < 0.84) out.push({ op: 'water', k, v: [x, y, 5 + r() * 4, 60 + r() * 180] });
    else if (q < 0.93) out.push({ op: 'coat', k, v: [x, y, 3 + r() * 4] });
    else out.push({ op: 'heal', k, v: [f.x + (r() - 0.5) * 5, y, 4 + r() * 8] });
  });
  return out;
}
const OPS = ['push', 'crush', 'slash', 'heat', 'water', 'coat', 'heal'],
  DEPTH = ['auto', 'front', 'core', 'back'];
function applyEvent(BE, W, e) {
  const f = W.entities[e.k],
    v = e.v,
    hit = ev => BE.DamageAdapter.fromBattleHit([f], W.wh.rigidBodies, W.wh, ev);
  if (e.op === 'push') BE.Locomotion.applyPush(f, v[0], v[1], v[2], W.wh);
  else if (e.op === 'crush') hit({ kind: 'crush', x: v[0], y: v[1], vx: v[2], vy: v[3], r: v[4], force: v[5], label: 'ĐÒN' });
  else if (e.op === 'slash')
    hit({
      kind: 'slash',
      x0: v[0],
      y0: v[1],
      x1: v[2],
      y1: v[3],
      force: v[4],
      label: 'CHÉM',
      hitMode: v[5] ? 'cleave' : 'singleChain',
      depthLayer: DEPTH[v[6]],
    });
  else if (e.op === 'heat') hit({ kind: 'heat', x: v[0], y: v[1], r: v[2], power: v[3] });
  else if (e.op === 'water') hit({ kind: 'water', x: v[0], y: v[1], r: v[2], amount: v[3] });
  else if (e.op === 'coat') hit({ kind: 'stoneCoat', target: f, x: v[0], y: v[1], r: v[2] });
  else BE.Biology.healBrush(f, v[0], v[1], v[2], W.wh);
}

// plan: { kind: địa hình, favor: kiểu chơi, rate: tần suất đòn, n: số thân, bots: tỉ lệ bot }
function setup(BE, W, seed, plan) {
  const r = mulberry(seed * 7919 + 13),
    drive = [];
  terrain(W, r, plan.kind);
  for (let k = 0; k < plan.n; k++) {
    const x = plan.close ? 200 + k * 16 + r() * 4 : 60 + r() * 360,
      y = W.wh.surfaceY(x, 40) - 18.2,
      f = BE.Anatomy.createEntity(BUILDS[(r() * (k ? BUILDS.length : 4)) | 0], x, y, {
        id: 9001 + k,
        dens: 2,
        face: r() < 0.5 ? -1 : 1,
      });
    W.entities.push(f);
    drive.push(k > 0 && r() < (plan.bots ?? 0.5) ? bot(seed * 31 + k) : pilot(seed * 31 + k, plan.favor));
  }
  return { drive, r, rate: plan.rate };
}
module.exports = { newWorld, setup, events, applyEvent, OPS, MATS, GW, GH };

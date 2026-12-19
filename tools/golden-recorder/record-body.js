// Ghi vết mẫu của BodyEngine chạy một mình trên thế giới mẫu (body-lab.js). Bản C# phát lại: Packages/com.battlegame.tests/Tests/BodyLab*.cs.
//
//   node tools/golden-recorder/record-body.js              ghi mọi vết body-* vào dotnet/golden
//   node tools/golden-recorder/record-body.js climb        chỉ các vết có tên khớp biểu thức
//   SEEDS=20 OUT=/tmp/v node …/record-body.js              mỗi kịch bản 20 hạt giống, để dò lỗi
//   OUT=/tmp/v DUMP=body-climb-1@600 node …/record-body.js climb-1
//                                                          ghi trạng thái dạng chữ ở khung 600 để so với "Battle.Tests dump"
'use strict';
const fs = require('fs'),
  path = require('path'),
  zlib = require('zlib');
const { standalone } = require('./load-body.js'),
  { Writer, hashBytes } = require('./state.js'),
  { pow } = require('./pow.js'),
  lab = require('./body-lab.js'),
  state = require('./body-state.js');
const OUT = process.env.OUT || path.join(__dirname, '..', '..', 'dotnet', 'golden'),
  SEEDS = +process.env.SEEDS || 1,
  DUMP = process.env.DUMP || '';
fs.mkdirSync(OUT, { recursive: true });
// kiểu địa hình, số thân, tần suất đòn mỗi khung, kiểu chơi ưu tiên
const PLANS = {
  walk: { kind: 'rough', n: 2, rate: 0, favor: 'walk', bots: 0.5, frames: 900 },
  run: { kind: 'rough', n: 1, rate: 0.002, favor: 'run', frames: 900 },
  climb: { kind: 'walls', n: 2, rate: 0, favor: 'climb', bots: 0, frames: 1500 },
  climbhit: { kind: 'walls', n: 2, rate: 0.006, favor: 'climb', bots: 0, frames: 1200 },
  fight: { kind: 'flat', n: 3, rate: 0.002, favor: 'punch', bots: 0.3, close: true, frames: 900 },
  kick: { kind: 'rough', n: 2, rate: 0.002, favor: 'kick', bots: 0.5, close: true, frames: 900 },
  grab: { kind: 'soft', n: 3, rate: 0.004, favor: 'grab', bots: 0.4, close: true, frames: 1200 },
  brace: { kind: 'flat', n: 2, rate: 0.02, favor: 'brace', bots: 0.5, frames: 900 },
  wound: { kind: 'rough', n: 3, rate: 0.03, bots: 0.5, frames: 900 },
  mixed: { kind: 'rough', n: 3, rate: 0.01, bots: 0.4, frames: 1500 },
};

function writeInput(w, inp) {
  w.bool(!!inp);
  if (!inp) return;
  const b = inp.balanceCtrl,
    l = inp.limbCtrl,
    bits = (...v) => v.reduce((s, x, k) => s | (x ? 1 << k : 0), 0);
  w.i32(inp.moveDir);
  w.f64(inp.assistLevel);
  w.i32(b.leanX);
  w.i32(b.pitch);
  w.i32(b.rollDir);
  w.i32(bits(inp.wantJump, inp.sprint, b.stepTrigger, b.brace, b.stanceLock, b.manualGetup, b.riseHold, b.stayLow));
  w.bool(!!l);
  if (!l) return;
  w.f64(l.cursorX);
  w.f64(l.cursorY);
  w.i32(
    bits(
      l.hoverAim,
      l.leftArm,
      l.rightArm,
      l.frontKick,
      l.backKick,
      l.frontFootAim,
      l.backFootAim,
      l.stomp,
      l.grab,
      l.lock,
      l.elemCast,
    ),
  );
}

function record(name, plan, seed) {
  const BE = standalone({ pow }),
    W = lab.newWorld(BE, seed),
    S = lab.setup(BE, W, seed, plan),
    DT = BE.WORLD.DT,
    w = new Writer();
  W.entities.forEach(state.prepare);
  const str = s => {
    const a = Buffer.from(s, 'utf8');
    w.i32(a.length);
    for (const b of a) w.u8(b);
  };
  for (const c of 'BGL1') w.u8(c.charCodeAt(0));
  str(name);
  w.i32(seed);
  w.need(W.grid.length);
  new Uint8Array(w.buf, w.n, W.grid.length).set(W.grid);
  w.n += W.grid.length;
  w.i32(W.entities.length);
  for (const f of W.entities) {
    w.i32(f.id);
    str(f.key);
    w.f64(f.x);
    w.f64(f.y);
    w.i32(f.face);
  }
  w.i32(plan.frames);
  const st = new Writer(),
    matter = BE.Grasp.matter.list,
    mat = k => (k ? lab.MATS.findIndex(m => m && m[0] === (k === 'LOOSE_DIRT' ? 'DIRT' : k)) : 0);
  const save = () => state.write(st, { bodies: W.entities, pieces: W.wh.rigidBodies, clumps: matter, worldFrame: W.frame, mat });
  const seen = {};
  for (let n = 0; n < plan.frames; n++) {
    W.frame++;
    const evs = lab.events(S.r, W, S.rate),
      inputs = [];
    for (const e of evs) lab.applyEvent(BE, W, e);
    W.entities.forEach((f, k) => {
      if (k === 0) BE.Hooks.emit('world.step', DT, W.frame, W.wh);
      if (!f.alive) return inputs.push(null);
      const inp = S.drive[k](f, W);
      inputs.push(inp);
      BE.Locomotion.stepLocomotion(f, DT, W.frame, inp, W.wh);
      BE.Biology.stepEntityBiology(f, DT, W.wh);
      if ((W.frame + f.id) % 4 === 0) BE.Physics.stepEntityStructuralLoad(f, DT, W.wh, 0);
      const l = f.limbCtrl,
        g = f.grasp,
        at = (k, v) => v && (seen[k] = (seen[k] || 0) + 1);
      at('leo', l.climbing);
      at('trèo mép', l.mantle);
      at('búng đà', l.dynoTimer > 0);
      at('nhảy tay', l.sameHandHop);
      at('bò', l.proneGripping);
      at('thủ', l.dualGuard);
      at('nhấc', (g.front && g.front.mode === 'lift') || (g.back && g.back.mode === 'lift'));
      at('kéo', (g.front && /drag|anchor/.test(g.front.mode)) || (g.back && /drag|anchor/.test(g.back.mode)));
      at('ngã', f.locomotion.balanceState === 'fallen');
      at('một chân', f.balance.singleLegMode);
      at('què/bò', f.posture !== 'stand');
    });
    w.u8(evs.length);
    for (const e of evs) {
      w.u8(lab.OPS.indexOf(e.op));
      w.u8(e.k);
      w.u8(e.v.length);
      for (const v of e.v) w.f64(v);
    }
    inputs.forEach(i => writeInput(w, i));
    st.n = 0;
    save();
    st.i32(W.taken, 'taken');
    st.i32(W.given, 'given');
    st.i32(W.casts, 'casts');
    w.i32(hashBytes(st.bytes()) | 0);
    if (DUMP === name + '@' + n) {
      st.n = 0;
      st.log = [];
      save();
      fs.writeFileSync(path.join(OUT, name + '.js.txt'), st.log.join('\n') + '\n');
      st.log = null;
    }
  }
  const gz = zlib.gzipSync(Buffer.from(w.bytes()), { level: 6 });
  fs.writeFileSync(path.join(OUT, name + '.trace.gz'), gz);
  const alive = W.entities.filter(f => f.alive).length;
  console.log(
    name.padEnd(18) +
      plan.frames +
      ' khung · ' +
      W.entities.length +
      ' thân, sống ' +
      alive +
      ' · ' +
      W.wh.rigidBodies.length +
      ' mảnh · bốc ' +
      W.taken +
      ' trả ' +
      W.given +
      ' · ' +
      (gz.length / 1024).toFixed(0) +
      ' KB · ' +
      Object.entries(seen)
        .map(([k, v]) => k + ' ' + v)
        .join(', '),
  );
}

const only = process.argv[2] ? new RegExp(process.argv[2]) : null;
Object.entries(PLANS).forEach(([key, plan], p) => {
  for (let s = 1; s <= SEEDS; s++) {
    const name = 'body-' + key + '-' + s;
    if (!only || only.test(name)) record(name, plan, 1000 * (p + 1) + s);
  }
});

// Ghi trạng thái của WeaponEngine đúng thứ tự với WeaponWorld.Sync và Weapon.Sync bên C#.
'use strict';
const STATE = { free: 0, rest: 1, held: 2, lodged: 3 };
const KEYS = ['dao', 'kiem', 'thuong', 'riu', 'bua', 'chuy'];

/**
 * @param actor (ref) → số thứ tự từ 1 của người cầm hay người ném, 0 = không ai
 * @param byId  (mã thực thể của WorldCore) → số thứ tự từ 1
 */
function write(w, { WE, C, actor, byId }) {
  const M = C.Materials;
  w.i32(WE.frame, 'frame');
  w.i32(WE.peekId(), 'nextId');
  M.list.forEach((m, k) => w.i32(Math.round((C.Ledger.dust[m.key] || 0) * 4), 'dust[' + k + ']'));
  w.i32(WE.list.length, 'weapons#');
  WE.list.forEach((o, k) => {
    w.i32(o.id, 'id');
    w.str(o.bp);
    w.in('weapon' + k, () => weapon(w, o, M, actor, byId));
  });
}
const pose = (w, p, l) => {
  w.f64(p.wx, l + '.x');
  w.f64(p.wy, l + '.y');
  w.f64(p.ang, l + '.ang');
  w.i32(p.flip || 0, l + '.flip');
};
function weapon(w, o, M, actor, byId) {
  w.str(o.name);
  w.bool(o.fragment, 'fragment');
  for (const [a, l] of [
    [o.mat, 'mat'],
    [o.role, 'role'],
  ])
    for (let i = 0; i < a.length; i++) w.u8(a[i], l + '[' + i + ']');
  for (let i = 0; i < o.hp.length; i++) w.f32(o.hp[i], 'hp[' + i + ']');
  const scrap = Object.keys(o.scrap);
  w.i32(scrap.length, 'scrap#');
  for (const k of scrap) {
    w.u8(M.index(k), 'scrap.mat');
    w.i32(o.scrap[k], 'scrap.n');
  }
  for (const [k, l] of [
    ['wx', 'x'],
    ['wy', 'y'],
    ['ang', 'ang'],
    ['vx', 'vx'],
    ['vy', 'vy'],
    ['vang', 'vang'],
  ])
    w.f64(o[k], l);
  w.i32(o.flip, 'flip');
  pose(w, o.prev, 'prev');
  w.f64(o.gripFront.lx, 'front.lx');
  w.f64(o.gripFront.ly, 'front.ly');
  w.bool(!!o.gripBack, 'back');
  if (o.gripBack) {
    w.f64(o.gripBack.lx, 'back.lx');
    w.f64(o.gripBack.ly, 'back.ly');
  }
  w.i32(STATE[o.state], 'state');
  w.bool(!!o.lodged, 'lodged');
  if (o.lodged)
    w.in('lodged', () => {
      const g = o.lodged;
      w.i32(g.x, 'x');
      w.i32(g.y, 'y');
      w.u8(M.index(g.mat), 'mat');
      for (const k of ['depth', 'resist', 'loosen']) w.f64(g[k], k);
      w.bool(g.hook, 'hook');
    });
  w.i32(actor(o.holder), 'holder');
  w.i32(actor(o.thrower), 'thrower');
  w.bool(o.dead, 'dead');
  w.bool(o.flying, 'flying');
  for (const k of ['coherence', 'throwIgnore', 'swingArc', 'thrustAcc']) w.f64(o[k], k);
  w.i32(o.origEdge, 'origEdge');
  w.i32(o.restN, 'restN');
  w.i32(o.heldFrame === undefined ? -9 : o.heldFrame, 'heldFrame');
  w.i32(o.sinceContact || 0, 'sinceContact');
  w.bool(o.contact, 'contact');
  w.bool(!!o.restRef, 'restAt');
  if (o.restRef) pose(w, { wx: o.restRef.x, wy: o.restRef.y, ang: o.restRef.ang }, 'restAt');
  w.i32(o.cool.size, 'cools#');
  for (const [k, t] of o.cool) {
    const kind = k === 'terrain' ? 0 : k.startsWith('e:') ? 1 : 2;
    w.i32(kind, 'cool.kind');
    w.i32(kind === 1 ? byId(k.slice(2)) : 0, 'cool.who');
    w.i32(kind === 2 ? +k.slice(2) : 0, 'cool.weapon');
    w.f64(t, 'cool.left');
  }
}
module.exports = { write, KEYS };

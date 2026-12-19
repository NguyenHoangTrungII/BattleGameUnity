// Nạp WeaponEngine của bản JS trong Node. Mã được vá TRONG BỘ NHỚ ở năm chỗ (không sửa file nào của bản JS):
//   1. Tia lửa rút số từ dòng ngẫu nhiên trang trí (fxr), vẽ nhiều hay ít không đổi trận đấu. Cùng quy ước với load.js.
//   2. Mảnh gãy chỉ còn một ô vi: trả chất của nó về sổ bụi rồi mới dọn. Bản JS bỏ luôn nên mất vật chất.
//   3. Vũ khí gãy ngay trên tay: mảnh văng ra không còn coi là đang được tay đó cầm. Bản JS chép nguyên sổ cầm nắm sang mảnh.
//   4. Rèn từ đất đá mà gặp ô đang bị chiếm: trả lại các ô đã lấy rồi mới báo lỗi. Bản JS báo lỗi luôn nên mất mấy ô đó.
//   5. Mở số hiệu kế tiếp (nextId) ra ngoài để ghi vào vết.
'use strict';
const fs = require('fs'),
  path = require('path'),
  vm = require('vm');
const REPO = process.env.BATTLE_JS || path.join(__dirname, '..', '..', '..', 'BattleGame');
const ROOT = path.join(REPO, 'engines', 'weapons');

function patchWeapons(src, name, patched) {
  const out = src.split('\n').map((line, n) => {
    if (!/WE\.spark\(/.test(line) || /WE\.spark = /.test(line)) return line;
    patched.push(name + ':' + (n + 1) + '  ' + line.trim().slice(0, 150));
    return line.replace(/WE\.rnd\(\)/g, 'fxr()');
  });
  let text = out.join('\n');
  const swap = (a, b) => {
    if (!text.includes(a)) throw new Error('không thấy chỗ cần sửa trong ' + name + ': ' + a);
    text = text.replace(a, b);
    patched.push(name + '  ' + b.slice(0, 150));
  };
  if (name === 'wp.physics.js')
    swap('if (w.dead) { WE.remove(w); continue; }', "if (w.dead) { WE.destroy(w, 'vụn'); continue; }");
  if (name === 'wp.forge.js')
    swap(
      'thrower: null, throwIgnore: 0, twoHand: false, ver: 0,',
      '_carry: null, thrower: null, throwIgnore: 0, twoHand: false, ver: 0,',
    );
  if (name === 'wp.forge.js') {
    swap('const taken = {};', 'const taken = {}, back = [];');
    swap('if (W.take(p.x, p.y) === k) got++;', 'if (W.take(p.x, p.y) === k) { got++; back.push([p.x, p.y, k]); }');
    swap("throw new Error('Không lấy đủ '", "for (const [x, y, k2] of back) W.put(x, y, k2); throw new Error('Không lấy đủ '");
  }
  if (name === 'wp.core.js') swap('WE.newId = () => nextId++;', 'WE.newId = () => nextId++; WE.peekId = () => nextId;');
  return text;
}

/** Nạp engine vào ngữ cảnh c (đã có Math tất định, fxr và WorldCore). */
function loadWeapons(c, patched = []) {
  vm.runInContext('var fxr = globalThis.fxr || (globalThis.fxr = () => .5);', c);
  const eng = JSON.parse(fs.readFileSync(path.join(ROOT, 'engine.json'), 'utf8'));
  for (const f of eng.core) {
    const name = path.basename(f);
    vm.runInContext(patchWeapons(fs.readFileSync(path.join(ROOT, f), 'utf8'), name, patched), c, { filename: name });
  }
  return c.WeaponEngine;
}

/** Engine đứng một mình, chỉ có WorldCore. */
function standalone(math) {
  const g = { console, Math: Object.create(Math) };
  for (const k of Object.getOwnPropertyNames(Math)) if (typeof Math[k] === 'function') g.Math[k] = Math[k];
  Object.assign(g.Math, math);
  g.globalThis = g;
  g.window = g;
  const c = vm.createContext(g);
  for (const f of ['core', 'materials', 'world', 'entities', 'hits', 'ledger'])
    vm.runInContext(fs.readFileSync(path.join(REPO, 'core', f + '.js'), 'utf8'), c, { filename: f + '.js' });
  return { WE: loadWeapons(c), C: c.WorldCore };
}
module.exports = { loadWeapons, standalone };

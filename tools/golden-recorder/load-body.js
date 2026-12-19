// Nạp BodyEngine của bản JS trong Node. Mã được vá TRONG BỘ NHỚ ở ba chỗ (không sửa file nào của bản JS):
//   1. x ** 2 thành x * x: mỗi trình chạy JS tính luỹ thừa có thể lệch ở bit cuối, bản C# nhân thẳng.
//   2. Tia lửa rút số từ dòng ngẫu nhiên trang trí (fxr), vẽ nhiều hay ít không đổi trận đấu. Cùng quy ước với load.js.
//   3. Võ sĩ chết khi đang cầm một nắm đất hay một vũ khí: vật rơi ra. Bản JS quên hai loại vật này nên chúng kẹt lại giữa trời mãi.
'use strict';
const fs = require('fs'),
  path = require('path'),
  vm = require('vm');
const REPO = process.env.BATTLE_JS || path.join(__dirname, '..', '..', '..', 'BattleGame');
const ROOT = path.join(REPO, 'engines', 'body');

/** (biểu thức) ** 2 → sq(biểu thức) */
function squares(line) {
  for (let at; (at = line.indexOf('** 2')) >= 0;) {
    let k = at - 1;
    while (line[k] === ' ') k--;
    if (line[k] !== ')') throw new Error('không hiểu luỹ thừa: ' + line.trim());
    const end = k;
    let depth = 0;
    for (; k >= 0; k--) {
      if (line[k] === ')') depth++;
      if (line[k] === '(' && --depth === 0) break;
    }
    line = line.slice(0, k) + 'sq' + line.slice(k, end + 1) + line.slice(at + 4);
  }
  return line;
}

function patchBody(src, name, patched) {
  const out = src.split('\n').map((line, n) => {
    const was = line;
    if (line.includes('** 2') && !/^\s*\/\//.test(line)) line = squares(line);
    if (/\.spark\(/.test(line)) line = line.replace(/(worldHooks\.)?rng\.next\(\)/g, 'fxr()');
    if (line !== was) patched.push(name + ':' + (n + 1) + '  ' + line.trim().slice(0, 150));
    return line;
  });
  let text = out.join('\n');
  if (name === 'be.grasp.js') {
    const at = "for (const kind of ['rigid', 'weight', 'custom'])";
    if (!text.includes(at)) throw new Error('không thấy chỗ dọn vật vô chủ trong be.grasp.js');
    text = text.replace(at, "for (const kind of ['rigid', 'weight', 'custom', 'matter', 'weapon'].filter(k => providers[k]))");
    patched.push('be.grasp.js  người cầm chết thì nắm đất, vũ khí rơi ra');
  }
  return text;
}

/** Nạp engine vào ngữ cảnh c (đã có Math tất định và fxr). */
function loadBody(c, patched = []) {
  vm.runInContext('var sq = v => v * v; var fxr = globalThis.fxr || (globalThis.fxr = () => .5);', c);
  const eng = JSON.parse(fs.readFileSync(path.join(ROOT, 'engine.json'), 'utf8'));
  for (const f of eng.core) {
    const name = path.basename(f);
    vm.runInContext(patchBody(fs.readFileSync(path.join(ROOT, f), 'utf8'), name, patched), c, { filename: name });
  }
  return c.BodyEngine;
}

/** Engine đứng một mình, không có thế giới pixel. */
function standalone(math) {
  const g = { console, Date, performance: { now: () => 0 }, setTimeout, clearTimeout, Promise, Math: Object.create(Math) };
  for (const k of Object.getOwnPropertyNames(Math)) if (typeof Math[k] === 'function') g.Math[k] = Math[k];
  Object.assign(g.Math, math);
  g.globalThis = g;
  g.window = g;
  return loadBody(vm.createContext(g));
}
module.exports = { loadBody, standalone, ROOT };

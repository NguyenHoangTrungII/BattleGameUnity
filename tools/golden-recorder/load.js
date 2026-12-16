// Nạp engine pixel của bản JS trong Node, không cần trình duyệt và không sửa file nào của bản JS.
// Mã được vá TRONG BỘ NHỚ ở sáu chỗ, vì bản C# cố ý làm khác:
//   1. Tia lửa và bụi trang trí dùng dòng ngẫu nhiên riêng (fxr), để vẽ nhiều hay ít không đổi kết quả trận đấu.
//   2. Sửa lỗi dây trói (khối lượng vô hạn làm toạ độ dây thành NaN). Xem docs/MIGRATION.md.
//   3. Người chơi vùng vẫy trong kén: tính theo phím đang bấm, không trễ một khung.
//   4. Boss gục thì rết xương đổ cả chuỗi đốt, cự hành rụng hết chân. Bản JS có viết đoạn này nhưng không bao giờ chạy tới.
//   5. Cóc phun sỏi bằng bão khí áp: hạt thuộc hệ Đất (bản JS ghi tên hệ là 'stone', không có trong bảng hệ).
//   6. Cóc ngậm đủ giờ thì nhổ văng con mồi. Bản JS để con mồi tự thoát đúng khung đó nên cú nhổ không bao giờ chạy.
// load({ bosses: true }) nạp thêm Boss Engine và cầu nối của nó, cũng tách dòng ngẫu nhiên trang trí như điểm 1.
'use strict';
const fs = require('fs'),
  path = require('path'),
  vm = require('vm');
// Mặc định: thư mục BattleGame nằm cạnh BattleGameUnity. Để chỗ khác thì đặt biến môi trường BATTLE_JS.
const REPO = process.env.BATTLE_JS || path.join(__dirname, '..', '..', '..', 'BattleGame');
const ROOT = path.join(REPO, 'engines', 'pixel');
if (!fs.existsSync(path.join(ROOT, 'engine.json')))
  throw new Error('Không thấy bản JS ở ' + ROOT + ' (đặt BATTLE_JS=đường dẫn tới BattleGame)');

function fakeDom() {
  const noop = () => {};
  const ctx2d = new Proxy(
    {},
    {
      get: (t, k) =>
        k in t
          ? t[k]
          : k === 'measureText'
            ? () => ({ width: 10 })
            : k === 'createLinearGradient'
              ? () => ({ addColorStop: noop })
              : noop,
      set: (t, k, v) => {
        t[k] = v;
        return true;
      },
    },
  );
  const mkEl = () => {
    const el = {
      style: {},
      dataset: {},
      classList: { toggle: noop, add: noop, remove: noop },
      value: '',
      checked: false,
      hidden: false,
      innerHTML: '',
      textContent: '',
      disabled: false,
      open: false,
      width: 0,
      height: 0,
      addEventListener: noop,
      removeEventListener: noop,
      setAttribute: noop,
      getAttribute: () => null,
      appendChild: noop,
      focus: noop,
      scrollIntoView: noop,
      getContext: () => ctx2d,
      getBoundingClientRect: () => ({ left: 0, top: 0, width: 960, height: 512 }),
      setPointerCapture: noop,
    };
    return el;
  };
  const els = new Map();
  const document = {
    getElementById: id => {
      if (!els.has(id)) els.set(id, mkEl());
      return els.get(id);
    },
    createElement: mkEl,
    querySelectorAll: () => [],
    activeElement: null,
    createRange: () => ({ selectNodeContents: noop }),
  };
  return { document, ctx2d };
}

function load(opts = {}) {
  const { document } = fakeDom();
  const g = {
    console,
    Math: Object.create(Math),
    Date,
    performance: { now: () => 0 },
    setTimeout,
    clearTimeout,
    Promise,
    document,
    addEventListener() {},
    localStorage: { getItem: () => null, setItem() {} },
    navigator: {},
    requestAnimationFrame() {},
    ImageData: class {
      constructor(w, h) {
        this.data = new Uint8ClampedArray(w * h * 4);
      }
    },
    getSelection: () => ({}),
  };
  for (const k of Object.getOwnPropertyNames(Math)) if (typeof Math[k] === 'function') g.Math[k] = Math[k];
  if (opts.math) Object.assign(g.Math, opts.math);
  g.window = g;
  g.globalThis = g;
  const c = vm.createContext(g);
  const eng = JSON.parse(fs.readFileSync(path.join(ROOT, 'engine.json'), 'utf8'));
  const patched = [];
  for (const f of eng.files.map(f => f.path)) {
    if (f === 'game/boot.js') continue;
    let src = fs.readFileSync(path.join(ROOT, f), 'utf8');
    if (opts.patch !== false) {
      src = src
        .split('\n')
        .map((line, n) => {
          const fx =
            (/sparkAt\(/.test(line) && /rnd\(\)/.test(line)) ||
            (f.endsWith('kit.lua.js') && /H\.overheat \|\| 0\) > \.35 && rnd\(\) < H\.overheat/.test(line)) ||
            (f.endsWith('kit.gio.js') && /ox = \(rnd\(\) - \.5\) \* R \* 1\.1/.test(line)) ||
            (f.endsWith('kit.moc.js') && /const jx = \(rnd\(\)/.test(line));
          if (!fx) return line;
          patched.push(f + ':' + (n + 1) + '  ' + line.trim().slice(0, 170));
          return line.replace(/rnd\(\)/g, 'fxr()');
        })
        .join('\n');
    }
    // dây trói cùng lúc một vật nhấc được và một vật bất động: khối lượng = vô hạn, nhân với 0 ra NaN, cả dây biến mất
    if (opts.patch !== false && f.endsWith('moc.step.js')) {
      const bad = 'iy += arch * (s.boundMass / Math.max(1, s.boundCap)) * 7;';
      if (!src.includes(bad)) throw new Error('không thấy dòng cần sửa trong moc.step.js');
      src = src.replace(bad, 'iy += arch * (isFinite(s.boundMass) ? s.boundMass / Math.max(1, s.boundCap) : 1) * 7;');
      patched.push(f + '  sag hữu hạn');
    }
    // người chơi đang bị boss giam: tính vùng vẫy theo phím của khung này, không phải khung trước
    if (opts.patch !== false && f === 'fighters/fighters.js') {
      const at = '  tickStatuses(p, dt);\n  p.inp = ';
      if (!src.includes(at)) throw new Error('không thấy chỗ đọc phím trong fighters.js');
      src = src.replace(
        at,
        "  if (FT.hooks.state === 'fight' && !p.script && isHumanMode() && p === FT.hooks.free.player) p.inp = FT.hooks.readMoveInput();\n" + at,
      );
      patched.push(f + '  phím vùng vẫy');
    }
    if (f === 'physics/px.core.js')
      src = src.replace(
        'const seedRng =',
        'PX.__rng = { get: () => rngState, set: v => { rngState = v | 0; } };\nconst seedRng =',
      );
    vm.runInContext('var fxr = globalThis.fxr || (globalThis.fxr = () => .5);', c);
    vm.runInContext(src, c, { filename: f });
  }
  if (opts.bosses) loadBosses(c, opts, patched);
  return {
    g: c,
    PX: c.PixelPhysics,
    FT: c.PixelFighters,
    SK: c.PixelSkills,
    GM: c.BattleGame,
    BE: c.BossEngine,
    BP: c.PixelBossBridge,
    patched,
  };
}

function loadBosses(c, opts, patched) {
  const dir = path.join(REPO, 'engines', 'boss'),
    eng = JSON.parse(fs.readFileSync(path.join(dir, 'engine.json'), 'utf8'));
  for (const f of [...eng.core.map(n => path.join(dir, n)), path.join(REPO, 'bridges', 'boss-pixel', 'boss.pixel.js')]) {
    const lines = fs.readFileSync(f, 'utf8').split('\n');
    let src = lines
      .map((line, n) => {
        // tia lửa, bụi và vân màu của khối: chỉ để nhìn
        const spark = /W\.spark\(/.test(line),
          block = /if \(c\.rnd\(\) < [.\d]+\) \{\s*$/.test(line) && /^\s*W\.spark\(/.test(lines[n + 1] || ''),
          grain = /nz: Math\.floor\(c\.rnd\(\) \* 255\)/.test(line),
          inflow = /const a = is360 \? c\.rnd\(\)|const r0 = 26 \+ c\.rnd\(\)/.test(line), // vệt gió hút vào mồm cóc
          bugs = /sp = 140 \+ c\.rnd\(\) \* 140;/.test(line); // đao trùng văng tán loạn (đàn trùng chỉ để nhìn)
        if (opts.patch === false || !/c\.rnd\(\)/.test(line) || !(spark || block || grain || inflow || bugs)) return line;
        patched.push(path.basename(f) + ':' + (n + 1) + '  ' + line.trim().slice(0, 170));
        return line.replace(/c\.rnd\(\)/g, 'fxr()');
      })
      .join('\n');
    // bão khí áp phun sỏi với tên hệ 'stone', không có trong bảng hệ: phải là 'earth'
    if (opts.patch !== false && path.basename(f) === 'boss_coc_hut_khi_ap.js') {
      const at = "mode, mode === 'fire' ? 255 : 0);";
      if (!src.includes(at)) throw new Error('không thấy chỗ phun sỏi trong boss_coc_hut_khi_ap.js');
      src = src.replace(at, "mode === 'stone' ? 'earth' : mode, mode === 'fire' ? 255 : 0);");
      patched.push('boss_coc_hut_khi_ap.js  sỏi thuộc hệ Đất');
      // trạng thái bị ngậm hết cùng khung với đồng hồ nhổ, mà mã xét trạng thái trước: con mồi tự thoát, không bao giờ bị nhổ văng
      const gulp = /(W\.applyStatus\(t?f, GULP, c\.cfg\.gulpTime)\);/g;
      if ((src.match(gulp) || []).length !== 2) throw new Error('không thấy chỗ ngậm con mồi trong boss_coc_hut_khi_ap.js');
      src = src.replace(gulp, '$1 + .1);');
      patched.push('boss_coc_hut_khi_ap.js  ngậm đủ lâu để nhổ');
    }
    // hai boss xử lý lúc gục trong onHurt, mà onHurt chạy trước khi trừ máu nên không bao giờ thấy hp <= 0: gọi thêm khi đã gục
    if (opts.patch !== false && path.basename(f) === 'boss_engine.js') {
      const at = 'release(p) { releaseBoss(p); },';
      if (!src.includes(at)) throw new Error('không thấy chỗ boss gục trong boss_engine.js');
      src = src.replace(
        at,
        "release(p) { releaseBoss(p); const D = p.boss.def; if (D.id === 'bach-tuc-co-xuong' || D.id === 'cu-hanh-co-co') D.armor.onHurt(p.boss.c, 0, false); },",
      );
      patched.push('boss_engine.js  boss gục thì buông xác');
    }
    vm.runInContext(src, c, { filename: path.basename(f) });
  }
}
module.exports = { load, ROOT };

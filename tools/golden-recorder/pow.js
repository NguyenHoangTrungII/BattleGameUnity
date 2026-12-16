// Hàm pow của fdlibm (Sun Microsystems), cùng thuật toán với DMath.Pow bên C#.
// Math.pow của mỗi trình chạy JS có thể lệch nhau ở bit cuối, nên khi ghi vết phải thay bằng bản này.
'use strict';
const f64 = new Float64Array(1),
  u32 = new Uint32Array(f64.buffer),
  i32 = new Int32Array(f64.buffer);
const hi = x => {
    f64[0] = x;
    return i32[1];
  },
  lo = x => {
    f64[0] = x;
    return u32[0];
  };
const setHi = (x, h) => {
    f64[0] = x;
    i32[1] = h;
    return f64[0];
  },
  setLo = (x, l) => {
    f64[0] = x;
    u32[0] = l;
    return f64[0];
  };
const abs = Math.abs;
const bp = [1.0, 1.5],
  dp_h = [0.0, 5.84962487220764160156e-1],
  dp_l = [0.0, 1.35003920212974897128e-8],
  two53 = 9007199254740992.0,
  huge = 1e300;
const L1 = 5.99999999999994648725e-1,
  L2 = 4.28571428578550184252e-1,
  L3 = 3.33333329818377432918e-1,
  L4 = 2.72728123808534006489e-1,
  L5 = 2.30660745775561754067e-1,
  L6 = 2.06975017800338417784e-1;
const P1 = 1.66666666666666019037e-1,
  P2 = -2.77777777770155933842e-3,
  P3 = 6.61375632143793436117e-5,
  P4 = -1.6533902205465251539e-6,
  P5 = 4.13813679705723846039e-8;
const lg2 = 6.93147180559945286227e-1,
  lg2_h = 6.93147182464599609375e-1,
  lg2_l = -1.90465429995776804525e-9,
  ovt = 8.0085662595372944372e-17,
  cp = 9.61796693925975554329e-1,
  cp_h = 9.61796700954437255859e-1,
  cp_l = -7.02846165095275826516e-9,
  ivln2 = 1.442695040888963387,
  ivln2_h = 1.44269502162933349609,
  ivln2_l = 1.92596299112661746887e-8;
// pow: chỉ phần x > 0 hữu hạn (mô phỏng chỉ dùng cơ số dương)
function pow(x, y) {
  let hx = hi(x);
  const lx = lo(x);
  const hy = hi(y),
    ly = lo(y);
  let ix = hx & 0x7fffffff;
  const iy = hy & 0x7fffffff;
  if ((iy | ly) === 0) return 1;
  if (x !== x || y !== y) return NaN;
  if (ly === 0) {
    if (iy === 0x3ff00000) return hy < 0 ? 1 / x : x;
    if (hy === 0x40000000) return x * x;
    if (hy === 0x3fe00000 && hx >= 0) return Math.sqrt(x);
  }
  let ax = abs(x);
  if (lx === 0 && (ix === 0x7ff00000 || ix === 0 || ix === 0x3ff00000)) {
    let z = ax;
    if (hy < 0) z = 1 / z;
    return z;
  }
  let t1, t2;
  const s = 1;
  if (iy > 0x41e00000) {
    if (iy > 0x43f00000) {
      if (ix <= 0x3fefffff) return hy < 0 ? huge * huge : tiny * tiny;
      if (ix >= 0x3ff00000) return hy > 0 ? huge * huge : tiny * tiny;
    }
    if (ix < 0x3fefffff) return hy < 0 ? s * huge * huge : s * tiny * tiny;
    if (ix > 0x3ff00000) return hy > 0 ? s * huge * huge : s * tiny * tiny;
    const t = ax - 1,
      w = t * t * (0.5 - t * (0.3333333333333333333333 - t * 0.25)),
      u = ivln2_h * t,
      v = t * ivln2_l - w * ivln2;
    t1 = setLo(u + v, 0);
    t2 = v - (t1 - u);
  } else {
    let n = 0;
    if (ix < 0x00100000) {
      ax *= two53;
      n -= 53;
      ix = hi(ax);
    }
    n += (ix >> 20) - 0x3ff;
    const j = ix & 0x000fffff;
    let k;
    ix = j | 0x3ff00000;
    if (j <= 0x3988e) k = 0;
    else if (j < 0xbb67a) k = 1;
    else {
      k = 0;
      n += 1;
      ix -= 0x00100000;
    }
    ax = setHi(ax, ix);
    let u = ax - bp[k],
      v = 1 / (ax + bp[k]);
    const ss = u * v,
      s_h = setLo(ss, 0);
    f64[0] = 0;
    i32[1] = ((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18);
    const t_h0 = f64[0];
    let t_h = t_h0,
      t_l = ax - (t_h - bp[k]);
    const s_l = v * (u - s_h * t_h - s_h * t_l);
    let s2 = ss * ss;
    let r = s2 * s2 * (L1 + s2 * (L2 + s2 * (L3 + s2 * (L4 + s2 * (L5 + s2 * L6)))));
    r += s_l * (s_h + ss);
    s2 = s_h * s_h;
    t_h = setLo(3 + s2 + r, 0);
    t_l = r - (t_h - 3 - s2);
    u = s_h * t_h;
    v = s_l * t_h + t_l * ss;
    const p_h = setLo(u + v, 0),
      p_l = v - (p_h - u),
      z_h = cp_h * p_h,
      z_l = cp_l * p_h + p_l * cp + dp_l[k],
      t = n;
    t1 = setLo(z_h + z_l + dp_h[k] + t, 0);
    t2 = z_l - (t1 - t - dp_h[k] - z_h);
  }
  const yy1 = setLo(y, 0);
  let p_l = (y - yy1) * t1 + y * t2,
    p_h = yy1 * t1,
    z = p_l + p_h;
  let j = hi(z),
    i = lo(z) | 0;
  if (j >= 0x40900000) {
    if (((j - 0x40900000) | i) !== 0) return s * huge * huge;
    if (p_l + ovt > z - p_h) return s * huge * huge;
  } else if ((j & 0x7fffffff) >= 0x4090cc00) {
    if (((j - (0xc090cc00 | 0)) | i) !== 0) return s * tiny * tiny;
    if (p_l <= z - p_h) return s * tiny * tiny;
  }
  i = j & 0x7fffffff;
  let k = (i >> 20) - 0x3ff,
    n = 0;
  if (i > 0x3fe00000) {
    n = j + (0x00100000 >> (k + 1));
    k = ((n & 0x7fffffff) >> 20) - 0x3ff;
    f64[0] = 0;
    i32[1] = n & ~(0x000fffff >> k);
    const t = f64[0];
    n = ((n & 0x000fffff) | 0x00100000) >> (20 - k);
    if (j < 0) n = -n;
    p_h -= t;
  }
  let t = setLo(p_l + p_h, 0);
  const u = t * lg2_h,
    v = (p_l - (t - p_h)) * lg2 + t * lg2_l;
  z = u + v;
  const w = v - (z - u);
  t = z * z;
  const tt1 = z - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5)))),
    r = (z * tt1) / (tt1 - 2) - (z + z * w) - 0 + 0;
  const rr = (z * tt1) / (tt1 - 2) - (w + z * w);
  z = 1 - (rr - z);
  j = hi(z);
  j += n << 20;
  if (j >> 20 <= 0) z = z * Math.pow(2, n);
  else z = setHi(z, j);
  void r;
  return s * z;
}
module.exports = { pow };

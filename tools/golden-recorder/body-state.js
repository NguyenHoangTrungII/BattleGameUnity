// Ghi trạng thái cơ thể (BodyEngine) của bản JS theo đúng thứ tự trường mà Battle.Anatomy ghi, để so từng khung.
// Thứ tự sinh từ các lớp dữ liệu C# (hàm Sync). Thêm hay đổi trường bên C# thì sửa hàm cùng tên ở đây.
'use strict';
const ENUMS = {
  JointHealth: ['Ok', 'Strained', 'Weak', 'Limp', 'Severed'],
  Footing: ['Balanced', 'Stumble', 'Fallen', 'Getup'],
  JumpPhase: ['None', 'Crouch', 'Extend'],
  GaitMode: ['Idle', 'Walk', 'Sprint', 'Brake'],
  FootPhase: ['Stance', 'Swing'],
  Side: ['Front', 'Back'],
  GetupPhase: ['None', 'GroundContact', 'FindSupport', 'ShiftWeight', 'PlantFoot', 'PushUp', 'CenterCom'],
  GetupMethod: ['HandsAndLegs', 'OneArm', 'KneeRoll', 'OneLeg'],
  ClimbSurface: ['Wall', 'Floor', 'Ceiling'],
  MantlePhase: ['PullUp', 'PushOver'],
  HopPhase: ['Drop', 'Hop'],
  HopWay: ['Up', 'Down'],
  Posture: ['Stand', 'Limp', 'Crawl', 'Immobile', 'Dead'],
  HoldMode: ['None', 'Lift', 'Drag'],
  SlotMode: ['Reach', 'Lift', 'Drag'],
  GrabVia: ['Api', 'Grab', 'Button'],
};
const pascal = s => s.replace(/(^|_)([a-z])/g, (m, a, c) => c.toUpperCase());
const EN = {};
for (const e in ENUMS)
  EN[e] = v => {
    const k = ENUMS[e].indexOf(pascal(v === null || v === undefined ? 'none' : v === 'anchor' ? 'drag' : String(v)));
    if (k < 0) throw new Error('không có ' + e + ' cho ' + JSON.stringify(v));
    return k;
  };
// ngữ cảnh: danh sách thân, mảnh, nắm và bảng mã chất của thế giới đang ghi
let bodies = [],
  pieces = [],
  clumps = [],
  weapons = [],
  matOf = k => k;
const bodyRef = b => (b ? bodies.indexOf(b) : -1);
const holdRef = (w, o, l) => {
  let kind = -1,
    at = 0;
  if (o && o._matter) {
    at = clumps.indexOf(o);
    if (at >= 0) kind = 0;
  } else if (o && o.strikePts) {
    if (!o.dead && o.live >= 2) kind = 4;
    at = weapons.indexOf(o);
  } else if (o && o.parts) {
    if (o.alive) {
      kind = 3;
      at = bodies.indexOf(o);
    }
  } else if (o && !o.dead && o.liveCount >= 2) {
    kind = 1;
    at = pieces.indexOf(o);
  }
  w.i32(kind, l + '.kind');
  w.i32(kind < 0 ? 0 : at, l + '.at');
};
const colorOf = c => (typeof c === 'string' && c[0] === '#' ? parseInt(c.slice(1), 16) : 0);
const str = (w, s) => {
  const a = Buffer.from(s, 'utf8');
  w.i32(a.length, '');
  for (const b of a) {
    w.need(1);
    w.dv.setUint8(w.n++, b);
  }
};
const array = (w, a, l) => {
  const u = new Uint8Array(a.buffer, a.byteOffset, a.byteLength);
  w.need(u.length);
  new Uint8Array(w.buf, w.n, u.length).set(u);
  w.n += u.length;
  if (w.log) a.forEach((v, k) => v && w.note(l + '[' + k + ']', v));
};
const maybe = (w, o, l, each) => {
  w.bool(!!o, l);
  if (o) w.in(l, () => each(o));
};
const maybePoint = (w, p, l) => {
  w.bool(!!p, l);
  if (!p) return;
  w.f64(p.x, l + '.x');
  w.f64(p.y, l + '.y');
};
const maybeSurface = (w, p, l) => {
  w.bool(!!p, l);
  if (!p) return;
  w.i32(p.sx, l + '.sx');
  w.i32(p.sy, l + '.sy');
  for (const k of ['nx', 'ny', 'x', 'y', 'mu']) w.f64(p[k], l + '.' + k);
};
const maybeLaunch = (w, p, l) => {
  w.bool(!!p, l);
  if (!p) return;
  w.f64(p.vx, l + '.vx');
  w.f64(p.vy, l + '.vy');
  w.f64(p.handFN, l + '.handFn');
};
const hull = (w, list, l) => {
  w.i32(list ? list.length : 0, l + '#');
  for (const p of list || []) {
    w.i32(p.lx ?? p.rx, l + '.x');
    w.i32(p.ly ?? p.ry, l + '.y');
  }
};
const KIN = ['comVx', 'comVy', 'armRelVx', 'armRelVy', 'vang', 'gripWx', 'gripWy', 'comWx', 'comWy'];
const kin = (w, list) => {
  w.i32(list.length, 'kin#');
  for (const p of list) for (const k of KIN) w.f64(p[k], 'kin.' + k);
};
const balanceInput = (w, o) => {
  w.i32(o.leanX || 0, 'leanX');
  w.i32(o.pitch || 0, 'pitch');
  w.bool(o.stepTrigger, 'stepTrigger');
  w.bool(o.brace, 'brace');
  w.bool(o.stanceLock, 'stanceLock');
  w.bool(o.manualGetup, 'manual');
  w.bool(o.riseHold, 'riseHold');
  w.bool(o.stayLow, 'stayLow');
  w.i32(o.rollDir || 0, 'rollDir');
};
const rigidPhys = (w, o) => {
  w.i32(o.live, 'live');
  w.i32(o.frame, 'frame');
  for (const [k, l] of [
    ['massKg', 'massKg'],
    ['inertia', 'inertia'],
    ['comLx', 'comLx'],
    ['comLy', 'comLy'],
    ['spanWorld', 'span'],
    ['radius', 'radius'],
  ])
    w.f64(o[k], l);
};
const S = {};
S.Joint = (w, o) => {
  w.f64(o.angle ?? 0, 'angle');
  w.f64(o.targetAngle ?? 0, 'targetAngle');
  w.f64(o.angVel ?? 0, 'angVel');
  w.f64(o.inertia ?? 0, 'inertia');
  w.f64(o.carryInertia ?? 0, 'carryInertia');
  w.f64(o.motorStrength ?? 0, 'motorStrength');
  w.f64(o.integrity ?? 0, 'integrity');
  w.i32(EN.JointHealth(o.damageState), 'health');
  w.i32(o.liveSeamCount ?? 0, 'liveSeams');
  w.f64(o.extTorque ?? 0, 'extTorque');
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.worldAngle ?? 0, 'worldAngle');
  w.f64(o.facingWorldAngle ?? 0, 'facingWorldAngle');
};
S.Skeleton = (w, o) => {
  for (const j of o.jointOrder) w.in(pascal(j.id.replace(/Joint$/, '')), () => S.Joint(w, j));
  w.f64(o.rootAngle ?? 0, 'rootAngle');
  w.f64(o.rootTargetAngle ?? 0, 'rootTargetAngle');
  w.f64(o.rootAngVel ?? 0, 'rootAngVel');
  w.f64(o.rootExtTorque ?? 0, 'rootExtTorque');
  w.f64(o.rootYOffset ?? 0, 'rootYOffset');
  w.f64(o.gaitLean ?? 0, 'gaitLean');
  w.f64(o.reachBend ?? 0, 'reachBend');
  w.f64(o.reachSquat ?? 0, 'reachSquat');
  w.f64(o.reachHinge ?? 0, 'reachHinge');
  w.f64(o.reachHingeHold ?? 0, 'reachHingeHold');
  w.f64(o.stanceSquat ?? 0, 'stanceSquat');
  w.f64(o.floorCrawlLow ?? NaN, 'floorCrawlLow');
  maybePoint(w, o.ikTargets.frontHand, 'handGoal.front');
  maybePoint(w, o.ikTargets.backHand, 'handGoal.back');
  maybePoint(w, o.ikTargets.frontFoot, 'footGoal.front');
  maybePoint(w, o.ikTargets.backFoot, 'footGoal.back');
};
S.MicroGrid = (w, o) => {
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.ang ?? 0, 'ang');
  w.f64(o.facingWorldAngle ?? 0, 'facingWorldAngle');
  w.i32(o.face ?? 0, 'face');
  array(w, o.layer, 'layer');
  array(w, o.r, 'r');
  array(w, o.g, 'g');
  array(w, o.b, 'b');
  array(w, o.load, 'load');
  array(w, o.fatigue, 'fatigue');
  array(w, o.stress, 'stress');
  array(w, o.heat, 'heat');
  array(w, o.wet, 'wet');
  array(w, o.soot, 'soot');
  array(w, o.bleed, 'bleed');
  array(w, o.exposed, 'exposed');
  array(w, o.extAir, 'extAir');
  array(w, o.stumpOpen, 'stumpOpen');
  w.bool(o.airDirty, 'airDirty');
  w.i32(o.liveCount ?? 0, 'liveCount');
  w.i32(o.liveStone ?? 0, 'liveStone');
  w.f64(o.dryWeight ?? 0, 'dryWeight');
  w.f64(o.wetWeight ?? 0, 'wetWeight');
  w.f64(o.stoneWeight ?? 0, 'stoneWeight');
  w.f64(o.muscleWeight ?? 0, 'muscleWeight');
  w.f64(o.fatWeight ?? 0, 'fatWeight');
  w.f64(o.boneWeight ?? 0, 'boneWeight');
  w.f64(o.liveWeight ?? 0, 'liveWeight');
  w.f64(o.origWeight ?? 0, 'origWeight');
  w.f64(o.comLx ?? 0, 'comLx');
  w.f64(o.comLy ?? 0, 'comLy');
  w.i32(o.overloadedCount ?? 0, 'overloadedCount');
  w.f64(o.avgFatigue ?? 0, 'avgFatigue');
  w.bool(o.awake, 'awake');
};
S.BodyPart = (w, o) => {
  S.MicroGrid(w, o);
  w.i32(o.liveBone ?? 0, 'liveBone');
  w.i32(o.liveFlesh ?? 0, 'liveFlesh');
  w.i32(o.liveTendon ?? 0, 'liveTendon');
  w.f64(o.rigidReach ?? 0, 'rigidReach');
  w.f64(o.stoneReach ?? 0, 'stoneReach');
  hull(w, o.colPts, 'hull');
};
S.Contact = (w, o) => {
  w.bool(o.grounded, 'grounded');
  w.bool(o.slipping, 'slipping');
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.nx ?? 0, 'nx');
  w.f64(o.ny ?? 0, 'ny');
  w.f64(o.tx ?? 0, 'tx');
  w.f64(o.ty ?? 0, 'ty');
  w.f64(o.fn ?? 0, 'fn');
  w.f64(o.ft ?? 0, 'ft');
  w.f64(o.fx ?? 0, 'fx');
  w.f64(o.fy ?? 0, 'fy');
  w.f64(o.mu ?? 0, 'mu');
  w.f64(o.sink ?? 0, 'sink');
  w.f64(o._w ?? 0, 'weight');
};
S.FootTrack = (w, o) => {
  w.i32(EN.FootPhase(o.state), 'state');
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.startX ?? 0, 'startX');
  w.f64(o.targetX ?? 0, 'targetX');
  w.f64(o.t ?? 0, 't');
  w.f64(o.dur ?? 0, 'dur');
  w.f64(o.liftH ?? 0, 'liftH');
  w.f64(o.slipAccum ?? 0, 'slipAccum');
};
S.Gait = (w, o) => {
  w.i32(EN.GaitMode(o.mode), 'mode');
  w.bool(o.wantSprint, 'wantSprint');
  w.bool(o.braking, 'braking');
  w.f64(o.sprintFrac ?? 0, 'sprintFrac');
  w.i32(o.activeSwing ? EN.Side(o.activeSwing) : -1, 'activeSwing');
  w.i32(EN.Side(o.lastSwung), 'lastSwung');
  w.f64(o.stanceSlipAccum ?? 0, 'stanceSlipAccum');
  w.f64(o.stepShock.front ?? 0, 'stepShock.front');
  w.f64(o.stepShock.back ?? 0, 'stepShock.back');
  w.in('feet.front', () => S.FootTrack(w, o.feet.front));
  w.in('feet.back', () => S.FootTrack(w, o.feet.back));
};
S.Locomotion = (w, o) => {
  w.f64(o.mass ?? 0, 'mass');
  w.f64(o.massKg ?? 0, 'massKg');
  w.f64(o.muscleMassKg ?? 0, 'muscleKg');
  w.f64(o.musclePower ?? 0, 'musclePower');
  w.f64(o.massRatio ?? 0, 'massRatio');
  w.f64(o.comX ?? 0, 'comX');
  w.f64(o.comY ?? 0, 'comY');
  w.f64(o.captureX ?? 0, 'captureX');
  w.f64(o.supportMin ?? 0, 'supportMin');
  w.f64(o.supportMax ?? 0, 'supportMax');
  w.f64(o.supportY ?? 0, 'supportY');
  w.f64(o.comErr ?? 0, 'comErr');
  w.f64(o.catchErr ?? 0, 'catchErr');
  w.f64(o.catchBestErr ?? 0, 'catchBestErr');
  w.f64(o.comOutside ?? 0, 'comOutside');
  w.i32(EN.Footing(o.balanceState), 'footing');
  w.i32(o.fallDir ?? 0, 'fallDir');
  w.f64(o.fallTimer ?? 0, 'fallTimer');
  w.i32(EN.JumpPhase(o.jumpState), 'jump');
  w.f64(o.jumpTimer ?? 0, 'jumpTimer');
  w.f64(o.jumpBudget.front ?? 0, 'jumpBudget.front');
  w.f64(o.jumpBudget.back ?? 0, 'jumpBudget.back');
  w.f64(o.crouchComp ?? 0, 'crouchComp');
  w.f64(o.landingShock ?? 0, 'landingShock');
  w.f64(o.vExpected ?? 0, 'expectedVx');
  w.f64(o.handFN ?? 0, 'handFn');
  w.f64(o.peakGetupHandFN ?? 0, 'peakGetupHandFn');
  w.bool(o.slipping, 'slipping');
  w.f64(o.activeMu ?? 0, 'activeMu');
  w.f64(o.groundNormal.nx ?? 0, 'groundNx');
  w.f64(o.groundNormal.ny ?? 0, 'groundNy');
  w.in('gait', () => S.Gait(w, o.gait));
  for (const c of ['frontFoot', 'backFoot', 'frontHand', 'backHand', 'torso'].map(id => o.contacts.find(c => c.id === id)))
    w.in('contact', () => S.Contact(w, c));
};
S.Reflex = (w, o) => {
  for (const x of o.ring) {
    w.f64(x.comErr ?? 0, 'ring.comErr');
    w.f64(x.vDisturb ?? 0, 'ring.disturb');
    w.f64(x.rootAngle ?? 0, 'ring.rootAngle');
  }
  w.i32(o.ringIdx ?? 0, 'ringIdx');
  w.f64(o.sensedComErr ?? 0, 'sensedComErr');
  w.f64(o.sensedDisturb ?? 0, 'sensedDisturb');
  w.f64(o.sensedTilt ?? 0, 'sensedTilt');
  w.f64(o.perceivedCaptureX ?? 0, 'perceivedCaptureX');
  w.f64(o.vestibularNoise ?? 0, 'vestibularNoise');
  w.f64(o.concussion ?? 0, 'concussion');
  w.i32(o.headImpactDir ?? 0, 'headImpactDir');
  w.f64(o.headGuardTimer ?? 0, 'headGuardTimer');
  w.i32(EN.Side(o.headGuardSide), 'headGuardSide');
  w.f64(o.hipCounterLean ?? 0, 'hipLean');
  w.f64(o.hipCorrectiveTorque ?? 0, 'hipTorque');
  w.f64(o.crouchBias ?? 0, 'crouchBias');
  w.f64(o.armWindmill ?? 0, 'armWindmill');
  w.f64(o.stanceHalfWidth ?? 0, 'stanceHalfWidth');
  w.f64(o.strideCapScale ?? 0, 'strideScale');
  w.i32(o.antalgicSide ? EN.Side(o.antalgicSide) : -1, 'antalgicSide');
  w.f64(o.antalgicBias ?? 0, 'antalgicBias');
  w.f64(o.comShiftX ?? 0, 'comShiftX');
  w.i32(o.recoverySteps ?? 0, 'recoverySteps');
  w.f64(o.gaitPerturb ?? 0, 'gaitPerturb');
  w.i32(o.gaitPerturbDir ?? 0, 'gaitPerturbDir');
  w.bool(o.fallBreakActive, 'fallBreak');
};
S.Balance = (w, o) => {
  w.f64(o.edgeProximity ?? 0, 'edgeProximity');
  w.f64(o.stability ?? 0, 'stability');
  w.f64(o.recoveryStrength ?? 0, 'recoveryStrength');
  w.f64(o.stepAbility ?? 0, 'stepAbility');
  w.f64(o.slipAmount ?? 0, 'slipAmount');
  w.f64(o.slipAccum ?? 0, 'slipAccum');
  w.f64(o.braceStrength ?? 0, 'brace');
  w.bool(o.stanceLock, 'stanceLock');
  w.f64(o.catchGraceT ?? 0, 'catchGrace');
  w.f64(o.catchGraceMax ?? 0, 'catchGraceMax');
  w.f64(o.toppleT ?? 0, 'topple');
  w.bool(o.singleLegMode, 'oneLeg');
  w.i32(o.singleLegSide ? EN.Side(o.singleLegSide) : -1, 'standSide');
  w.i32(o.singleLegLiftSide ? EN.Side(o.singleLegLiftSide) : -1, 'liftSide');
  w.f64(o.singleLegHoldTime ?? 0, 'oneLegTime');
  w.f64(o.singleLegLoadRatio ?? 0, 'oneLegLoad');
  w.f64(o.singleLegLean ?? 0, 'oneLegLean');
  w.f64(o.singleLegArmSpread ?? 0, 'oneLegArms');
  w.f64(o.singleLegWobble ?? 0, 'oneLegWobble');
  w.i32(EN.GetupPhase(o.getupPhase), 'phase');
  w.i32(EN.GetupMethod(o.getupMethod), 'method');
  w.i32(EN.Side(o.plantFootSide), 'plantFoot');
  w.f64(o.peakShiftHandFN ?? 0, 'peakShiftHandFn');
  w.f64(o.riseProgress ?? 0, 'rise');
  w.f64(o.riseVel ?? 0, 'riseVel');
  w.f64(o.fallStunTimer ?? 0, 'fallStun');
  w.bool(o.manualGetup, 'manual');
  w.bool(o.playerRiseHold, 'riseHold');
  w.bool(o.playerStayLow, 'stayLow');
  w.i32(o.playerRollDir ?? 0, 'wantRoll');
  w.f64(o.rollTimer ?? 0, 'rollTimer');
  w.f64(o.rollCooldown ?? 0, 'rollCooldown');
  w.i32(o.rollDir ?? 0, 'rollDir');
  w.bool(o.kneelHoldActive, 'kneeling');
  w.bool(o.getupSlipping, 'getupSlipping');
  w.f64(o.playerHandPush ?? 0, 'handPush');
  w.f64(o.assistLevel ?? 0, 'assist');
  balanceInput(w, o.playerCtrl || {});
  w.f64(o.playerLeanOffset ?? 0, 'leanOffset');
  w.f64(o.playerComShift ?? 0, 'comShift');
  w.f64(o.playerTorque ?? 0, 'playerTorque');
  w.f64(o.playerStepCooldown ?? 0, 'stepCooldown');
  w.bool(o.playerStepPulse, 'stepPulse');
};
S.Grip = (w, o) => {
  w.f64(o.x ?? 0, 'x');
  w.f64(o.y ?? 0, 'y');
  w.i32(o.sx ?? 0, 'sx');
  w.i32(o.sy ?? 0, 'sy');
  w.f64(o.nx ?? 0, 'nx');
  w.f64(o.ny ?? 0, 'ny');
  w.f64(o.mu ?? 0, 'mu');
  w.f64(o.lastCurX ?? 0, 'lastCurX');
  w.f64(o.lastCurY ?? 0, 'lastCurY');
  w.f64(o.desBodyX ?? 0, 'desBodyX');
  w.f64(o.desBodyY ?? 0, 'desBodyY');
  w.f64(o.startBodyX ?? 0, 'startBodyX');
  w.f64(o.startBodyY ?? 0, 'startBodyY');
  w.f64(o.strokeProg ?? 0, 'strokeProg');
  w.bool(o.hitClamp, 'hitClamp');
  w.bool(o.autoLatched, 'autoLatched');
  w.f64(o.autoHoldTimer ?? 0, 'autoHoldTimer');
  w.f64(o.pullVx ?? 0, 'pullVx');
  w.f64(o.pullVy ?? 0, 'pullVy');
  w.f64(o.peakPullVx ?? 0, 'peakPullVx');
  w.f64(o.peakPullVy ?? 0, 'peakPullVy');
  w.f64(o.peakPullTimer ?? 0, 'peakPullTimer');
  w.f64(o.pulledUpDist ?? 0, 'pulledUpDist');
  w.f64(o.upSweepDist ?? 0, 'upSweepDist');
  w.f64(o.downStrokeDist ?? 0, 'downStrokeDist');
  w.f64(o.upStrokeClearDist ?? 0, 'upStrokeClearDist');
  w.bool(o.upHopArmed, 'upHopArmed');
  w.bool(o.downHopArmed, 'downHopArmed');
  w.bool(o.awaitingDownStroke, 'awaitingDownStroke');
  w.bool(o.awaitingUpStroke, 'awaitingUpStroke');
  w.bool(o.upSweepMode, 'upSweepMode');
  w.f64(o.slipAccum ?? 0, 'slipAccum');
  w.bool(o.clampUp, 'clampUp');
  w.bool(o.proneGrip, 'proneGrip');
};
S.LimbTrack = (w, o) => {
  w.bool(o.active, 'active');
  w.bool(o.holding, 'holding');
  w.bool(o.wasHolding, 'wasHolding');
  maybePoint(w, o.target, 'target');
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.prevWx ?? 0, 'prevWx');
  w.f64(o.prevWy ?? 0, 'prevWy');
  w.f64(o.vx ?? 0, 'vx');
  w.f64(o.vy ?? 0, 'vy');
  w.f64(o.speed ?? 0, 'speed');
  w.f64(o.charge ?? 0, 'charge');
  w.f64(o.releaseTimer ?? 0, 'releaseTimer');
  w.f64(o.releaseDirX ?? 0, 'releaseDirX');
  w.f64(o.releaseDirY ?? 0, 'releaseDirY');
  w.f64(o.throwFollowTimer ?? 0, 'throwFollowTimer');
  w.f64(o.throwFollowDirX ?? 0, 'throwFollowDirX');
  w.f64(o.throwFollowDirY ?? 0, 'throwFollowDirY');
  w.f64(o.hitCooldown ?? 0, 'hitCooldown');
  w.f64(o.kickTimer ?? 0, 'kickTimer');
  w.f64(o.vaultCooldown ?? 0, 'vaultCooldown');
  w.bool(o.dynoLockout, 'dynoLockout');
  maybe(w, o.grip, 'grip', x => S.Grip(w, x));
  maybeSurface(w, o.autoReachHold, 'reach');
  maybeSurface(w, o.groundTouchSurf, 'touch');
  maybePoint(w, o.reachDown, 'reachDown');
};
S.Mantle = (w, o) => {
  w.i32(EN.MantlePhase(o.phase), 'phase');
  w.f64(o.t ?? 0, 't');
  w.f64(o.phaseT ?? 0, 'phaseT');
  w.f64(o.edgeX ?? 0, 'edgeX');
  w.f64(o.ledgeX ?? 0, 'ledgeX');
  w.f64(o.ledgeY ?? 0, 'ledgeY');
  w.f64(o.standX ?? 0, 'standX');
  w.f64(o.standY ?? 0, 'standY');
  w.f64(o.handX ?? 0, 'handX');
  w.f64(o.handY ?? 0, 'handY');
  w.i32(o.dir ?? 0, 'dir');
};
S.HandHop = (w, o) => {
  w.i32(EN.Side(o.side), 'side');
  w.i32(EN.HopWay(o.triggerDir), 'way');
  w.i32(EN.HopPhase(o.phase), 'phase');
  w.f64(o.t ?? 0, 't');
  w.f64(o.phaseT ?? 0, 'phaseT');
  w.f64(o.startY ?? 0, 'startY');
  w.f64(o.maxDropY ?? 0, 'maxDropY');
  w.f64(o.oldGripY ?? 0, 'oldGripY');
  w.f64(o.wallX ?? 0, 'wallX');
  w.i32(o.wallDir ?? 0, 'wallDir');
  w.f64(o.wallNx ?? 0, 'wallNx');
  w.f64(o.mu ?? 0, 'mu');
  maybeSurface(w, o.targetHold, 'hold');
  w.bool(o.hopFired, 'fired');
};
S.Limbs = (w, o) => {
  w.bool(o.active, 'active');
  w.bool(o.dualGuard, 'dualGuard');
  w.bool(o.climbing, 'climbing');
  w.bool(o.proneGripping, 'proneGripping');
  w.i32(EN.ClimbSurface(o.climbSurfaceKind), 'climb');
  w.i32(o.climbWallDir ?? 0, 'climbWallDir');
  w.f64(o.climbWallX ?? NaN, 'climbWallX');
  w.f64(o.climbLegPhase ?? 0, 'climbLegPhase');
  w.f64(o.climbSlipAccum ?? 0, 'climbSlipAccum');
  w.bool(o.climbSlipping, 'climbSlipping');
  w.f64(o.climbIntentX ?? 0, 'climbIntentX');
  w.f64(o.climbIntentY ?? 0, 'climbIntentY');
  w.f64(o.switchGraceTimer ?? 0, 'switchGrace');
  w.f64(o.lastGripNx ?? 0, 'lastGripNx');
  w.f64(o.lastGripNy ?? 0, 'lastGripNy');
  w.f64(o.lastClimbX ?? 0, 'lastClimbX');
  w.f64(o.lastClimbY ?? 0, 'lastClimbY');
  w.f64(o.dynoTimer ?? 0, 'dynoTimer');
  w.f64(o.dynoCooldown ?? 0, 'dynoCooldown');
  w.i32(EN.Side(o.dynoCatchSide), 'dynoCatchSide');
  w.f64(o.dynoWallX ?? NaN, 'dynoWallX');
  w.i32(o.dynoWallDir ?? 0, 'dynoWallDir');
  maybeLaunch(w, o.pendingDyno, 'launch');
  maybe(w, o.mantle, 'mantle', x => S.Mantle(w, x));
  w.f64(o.mantleCooldown ?? 0, 'mantleCooldown');
  w.i32(o.lastSlowClimbSide ? EN.Side(o.lastSlowClimbSide) : -1, 'slowClimbSide');
  w.f64(o.lastSlowClimbTimer ?? 0, 'slowClimbTimer');
  w.f64(o.lastSlowGripY ?? 0, 'slowGripY');
  w.f64(o.lastSlowWallX ?? NaN, 'slowWallX');
  w.i32(o.lastSlowWallDir ?? 0, 'slowWallDir');
  w.bool(o.sameHandUpLocked, 'upLocked');
  maybe(w, o.sameHandHop, 'hop', x => S.HandHop(w, x));
  w.f64(o.sameHandHopCooldown ?? 0, 'hopCooldown');
  w.f64(o.elemCooldown ?? 0, 'elementCooldown');
  w.in('arms.front', () => S.LimbTrack(w, o.arms.front));
  w.in('arms.back', () => S.LimbTrack(w, o.arms.back));
  w.in('legs.front', () => S.LimbTrack(w, o.legs.front));
  w.in('legs.back', () => S.LimbTrack(w, o.legs.back));
  w.f64(o.lastStrikeForce ?? 0, 'lastStrikeForce');
  w.i32(o.strikeCount ?? 0, 'strikeCount');
};
S.HandHold = (w, o) => {
  w.f64(o.lx ?? 0, 'lx');
  w.f64(o.ly ?? 0, 'ly');
  w.f64(o.wristOffset ?? 0, 'wristOffset');
};
S.Carry = (w, o) => {
  w.i32(bodyRef(o.holder), 'holder');
  maybe(w, o.heldSides.front, 'hands.front', x => S.HandHold(w, x));
  maybe(w, o.heldSides.back, 'hands.back', x => S.HandHold(w, x));
  w.i32(EN.HoldMode(o.mode), 'mode');
  w.f64(o.gripQ ?? 0, 'gripQ');
  w.f64(o.twoHandGrace ?? 0, 'twoHandGrace');
  kin(w, o.kinBuf);
  w.f64(o.prevPinX ?? NaN, 'prevPinX');
  w.f64(o.prevPinY ?? NaN, 'prevPinY');
  w.f64(o.prevShX ?? NaN, 'prevShX');
  w.f64(o.prevShY ?? NaN, 'prevShY');
  w.f64(o.prevWx ?? 0, 'prevWx');
  w.f64(o.prevWy ?? 0, 'prevWy');
  w.f64(o.prevAng ?? 0, 'prevAng');
  w.f64(o.vx ?? 0, 'vx');
  w.f64(o.vy ?? 0, 'vy');
  w.f64(o.vang ?? 0, 'vang');
  w.bool(o.justPicked, 'justPicked');
  w.f64(o.hitCooldown ?? 0, 'hitCooldown');
  w.i32(bodyRef(o.thrownBy), 'thrownBy');
  w.f64(o.throwIgnoreTimer ?? 0, 'throwIgnore');
  w.f64(o.stretchT ?? 0, 'stretchT');
  w.f64(o.windup ?? 0, 'windup');
  w.f64(o.windupPeak ?? 0, 'windupPeak');
  w.f64(o.windupHold ?? 0, 'windupHold');
};
S.HandSlot = (w, o) => {
  w.i32(EN.SlotMode(o.mode), 'mode');
  w.i32(EN.GrabVia(o.via), 'via');
  w.bool(o.locked, 'locked');
  w.bool(o.joined, 'joined');
  w.f64(o.t ?? 0, 't');
  holdRef(w, o.obj, 'obj');
  w.f64(o.tx ?? 0, 'tx');
  w.f64(o.ty ?? 0, 'ty');
  w.f64(o.lx ?? 0, 'lx');
  w.f64(o.ly ?? 0, 'ly');
  w.u8(matOf(o.matKey) ?? 0, 'mat');
};
S.Grasp = (w, o) => {
  maybe(w, o.grasp.front, 'hands.front', x => S.HandSlot(w, x));
  maybe(w, o.grasp.back, 'hands.back', x => S.HandSlot(w, x));
  w.bool(o.grasp.prevBtn.front, 'prevButton.front');
  w.bool(o.grasp.prevBtn.back, 'prevButton.back');
  w.bool(o.grasp.prevGrab, 'prevGrab');
  w.bool(o.grasp.prevLock, 'prevLock');
  w.f64(o.grasp.cur.x, 'cursor.x');
  w.f64(o.grasp.cur.y, 'cursor.y');
  w.bool(!!(o._graspSkipCol && o._graspSkipCol.front), 'busy.front');
  w.bool(!!(o._graspSkipCol && o._graspSkipCol.back), 'busy.back');
  w.f64((o.carryLoad ? o.carryLoad.kg : 0) ?? 0, 'loadKg');
  w.f64((o.carryLoad ? o.carryLoad.wx : 0) ?? 0, 'loadX');
  w.f64((o.carryLoad ? o.carryLoad.wy : 0) ?? 0, 'loadY');
};
S.RigidPiece = (w, o) => {
  S.MicroGrid(w, o);
  w.f64(o.vx ?? 0, 'vx');
  w.f64(o.vy ?? 0, 'vy');
  w.f64(o.vang ?? 0, 'vang');
  w.bool(o.dead, 'dead');
  hull(w, o.hull, 'rim');
  maybe(w, o._carry, 'carry', x => S.Carry(w, x));
  w.i32(bodyRef(o.heldBy), 'heldBy');
  maybe(w, o._graspPhys, 'phys', x => rigidPhys(w, x));
};
S.Clump = (w, o) => {
  w.u8(matOf(o.matKey) ?? 0, 'mat');
  w.i32(o.cells ?? 0, 'cells');
  w.f64(o.massKg ?? 0, 'massKg');
  w.f64(o.radius ?? 0, 'radius');
  w.f64(o.wx ?? 0, 'wx');
  w.f64(o.wy ?? 0, 'wy');
  w.f64(o.vx ?? 0, 'vx');
  w.f64(o.vy ?? 0, 'vy');
  w.f64(o.ang ?? 0, 'ang');
  w.f64(o.vang ?? 0, 'vang');
  w.i32(colorOf(o.col) ?? 0, 'color');
  w.bool(o.dead, 'dead');
  maybe(w, o._carry, 'carry', x => S.Carry(w, x));
  w.i32(bodyRef(o.heldBy), 'heldBy');
};
S.LivingBody = (w, o) => {
  w.in('skeleton', () => S.Skeleton(w, o.skeleton));
  for (const p of o.order) w.in(pascal(p.id), () => S.BodyPart(w, p));
  array(w, o.seamAlive, 'seamAlive');
  w.f64(o.x ?? 0, 'x');
  w.f64(o.y ?? 0, 'y');
  w.f64(o.vx ?? 0, 'vx');
  w.f64(o.vy ?? 0, 'vy');
  w.i32(o.face ?? 0, 'face');
  w.bool(o.ground, 'ground');
  w.f64(o.brainFrac ?? 0, 'brainFrac');
  w.f64(o.heartFrac ?? 0, 'heartFrac');
  w.f64(o.lungFrac ?? 0, 'lungFrac');
  w.f64(o.spineFrac ?? 0, 'spineFrac');
  w.f64(o.blood ?? 0, 'blood');
  w.f64(o.oxygen ?? 0, 'oxygen');
  w.bool(o.alive, 'alive');
  str(w, o.fatalReason || '');
  w.i32(EN.Posture(o.posture), 'posture');
  w.f64(o.moveCap ?? 0, 'moveCap');
  w.f64(o.walkCycle ?? 0, 'walkCycle');
  w.f64(o.hopPhase ?? 0, 'hopPhase');
  w.f64(o.crawlPhase ?? 0, 'crawlPhase');
  w.f64(o.windSway ?? 0, 'windSway');
  w.in('locomotion', () => S.Locomotion(w, o.locomotion));
  w.in('reflex', () => S.Reflex(w, o.reflex));
  w.in('balance', () => S.Balance(w, o.balance));
  w.in('limbs', () => S.Limbs(w, o.limbCtrl));
  w.in('grasp', () => S.Grasp(w, o));
  maybe(w, o._carry, 'carry', x => S.Carry(w, x));
  w.i32(bodyRef(o.heldBy), 'heldBy');
};

/** Ghi mọi cơ thể và vật rời. src: { bodies, pieces, clumps, weapons, worldFrame, mat: khoá chất → mã } */
function write(w, src) {
  bodies = src.bodies;
  pieces = src.pieces.filter(r => !r.dead);
  clumps = src.clumps.filter(c => !c.dead);
  weapons = src.weapons || [];
  matOf = src.mat;
  w.i32(src.worldFrame, 'worldFrame');
  w.i32(bodies.length, 'bodies#');
  for (const b of bodies) {
    w.i32(b.id, 'id');
    str(w, b.key);
  }
  w.i32(pieces.length, 'pieces#');
  for (const r of pieces) for (const k of ['w', 'h', 'pivX', 'pivY', 'dens']) w.i32(r[k], k);
  w.i32(clumps.length, 'clumps#');
  for (const b of bodies) w.in('b' + b.id, () => S.LivingBody(w, b));
  for (const r of pieces) w.in('piece', () => S.RigidPiece(w, r));
  for (const c of clumps) w.in('clump', () => S.Clump(w, c));
}
/** Phần "đang ở trong tay ai" của từng vũ khí. Gọi ngay sau write. */
function writeCarries(w) {
  for (const o of weapons) {
    maybe(w, o._carry, 'carry', x => S.Carry(w, x));
    w.i32(bodyRef(o.heldBy), 'heldBy');
  }
}
/** Bản JS chỉ tạo phần cầm nắm khi có người lái tay; tạo sẵn ngay lúc sinh để hai bản ghi giống nhau (không đổi hành vi). */
function prepare(b) {
  b.grasp = {
    front: null,
    back: null,
    prevBtn: { front: false, back: false },
    prevGrab: false,
    prevLock: false,
    cur: { x: b.x, y: b.y + 7 },
    frame: -1,
  };
  return b;
}
module.exports = { write, writeCarries, prepare };

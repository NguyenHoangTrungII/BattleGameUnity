using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Bosses
{
    /// <summary>Điểm nhắm của một đòn.</summary>
    public readonly struct Spot
    {
        public readonly double X, Y;

        public Spot(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>Dáng mảng địa hình muốn giật: bán kính tìm ô gần nhất, nửa khung ngang/dọc, số ô ít nhất.</summary>
    public readonly struct RipShape
    {
        public readonly double R, Wx, Wy;
        public readonly int Min;

        public RipShape(double r, double wx, double wy, int min = 16)
        {
            R = r;
            Wx = wx;
            Wy = wy;
            Min = min;
        }
    }

    /// <summary>Cách bẻ đôi một khối: dải nứt thành hạt <see cref="Debris"/>, hai nửa văng ngang FlingX và xuống FlingY.</summary>
    public sealed class SplitSpec
    {
        public byte Debris = Mat.Gravel;
        public GrainEffect Effect;
        public Element Element = Element.Earth;
        public double FlingX, FlingY;
        public int MinLive = 20, RingRgb, DustRgb;
    }

    /// <summary>Cơ chế của một đòn. Find: AI tìm mục tiêu · Aim: người lái nhắm quanh tay; null nghĩa là không ra được đòn.</summary>
    sealed class MoveLogic
    {
        public Func<Spot?> Find, Aim;
        public Action Start, Step;
        public Func<double> Meter;
    }

    /// <summary>
    /// CƠ CHẾ CỦA MỘT BOSS — mỗi boss một lớp con. Lớp này không giữ trạng thái trận đấu: mọi thứ thay đổi nằm trong <see
    /// cref="BossState"/>
    /// (B), gồm trí nhớ riêng của boss và của đòn đang ra. Engine trỏ B vào đúng boss trước mỗi lần gọi.
    /// <para>Lớp con khai đòn trong <see cref="Define"/> (tên phải khớp với JSON), và viết đè các sự kiện nó cần.</para>
    /// </summary>
    public abstract partial class BossScript
    {
        public readonly string Id;
        protected BossScript(string id) { Id = id; }

        // ---------------------------------------------------------------- thế giới, gán một lần lúc khởi động
        protected ElementsWorld E;
        protected ActorWorld A;
        protected MatterWorld W;
        protected CellGrid G;
        protected FxEmitter Fx;
        /// <summary>Thư viện hiệu ứng: nung, nguội, gió, sinh vật chất, đánh vùng tròn.</summary>
        protected Effects Do;
        protected SimRandom Random;
        protected LimbOps Limbs;
        BossWorld _world;
        public BossDef Def { get; private set; }

        // ---------------------------------------------------------------- boss đang tới lượt
        protected Entity Me;
        protected BossState B;

        // ---------------------------------------------------------------- phần mỗi boss tự viết
        protected abstract void Define();
        protected abstract BossNumbers ReadNumbers(NumberTable t, ArmorRule armor);
        public abstract BossMemory NewMemory();
        public abstract MoveMemory NewMoveMemory();
        /// <summary>Mỗi khung lúc không ra đòn: rình ở đâu (đặt GoalX, GoalY).</summary>
        public virtual void Idle() { }
        /// <summary>Nội tại chạy mỗi khung, kể cả lúc đang ra đòn hay đang rơi.</summary>
        public virtual void Passive() { }
        /// <summary>Vừa sang pha mới.</summary>
        public virtual void PhaseStarted() { }
        /// <summary>Vừa rơi đập đất · vừa hết hở Lõi.</summary>
        public virtual void Fell() { }
        public virtual void Recovered() { }
        /// <summary>Đã gục: buông mọi thứ đang giữ. Gọi mỗi khung cho tới hết ván.</summary>
        public virtual void Died() { }
        /// <summary>Vừa mất máu (sau mọi hệ số) · đòn vừa bị giáp chặn bớt (heavy: một cú đánh, không phải sát thương rỉ rả).</summary>
        public virtual void Hurt(double damage, bool open) { }
        public virtual void Guarded(double damage, bool heavy, in Blow blow) { }
        /// <summary>Ô ngoài chi mà boss cũng giữ bằng cơ (mạng tơ, chân riêng…).</summary>
        public virtual void HeldCells(List<int> into) { }
        /// <summary>Trạng thái riêng của boss đang nằm trên người <paramref name="victim"/>: việc mỗi khung của nó.</summary>
        public virtual void StatusTick(Entity victim, ref StatusSet s, double dt) { }

        // ---------------------------------------------------------------- khai báo đòn và điều kiện
        readonly Dictionary<string, MoveLogic> _byName = new Dictionary<string, MoveLogic>();
        readonly Dictionary<string, Func<bool>> _when = new Dictionary<string, Func<bool>>();
        readonly Dictionary<string, Func<string>> _pick = new Dictionary<string, Func<string>>();
        MoveLogic[] _logic;
        Func<bool>[] _ruleWhen;

        /// <param name="find">AI tìm mục tiêu; không có thì nhắm thẳng đối thủ.</param>
        /// <param name="aim">Người lái nhắm; không có thì dùng find.</param>
        protected void Move(string id, Action step, Func<Spot?> find = null, Func<Spot?> aim = null, Action start = null,
            Func<double> meter = null) =>
            _byName.Add(id, new MoveLogic { Step = step, Find = find, Aim = aim, Start = start, Meter = meter });

        /// <summary>Điều kiện cho luật AI ("when" trong JSON).</summary>
        protected void When(string name, Func<bool> test) => _when.Add(name, test);
        /// <summary>Nút chọn đòn theo tình huống ("pick" trong JSON). Trả về tên đòn, null = không ra được.</summary>
        protected void Pick(string name, Func<string> choose) => _pick.Add(name, choose);

        internal BossNumbers Numbers(NumberTable t, ArmorRule armor) => ReadNumbers(t, armor);

        internal void Attach(BossWorld world, BossDef def)
        {
            _world = world;
            Def = def;
            E = world.Elements;
            A = E.Actors;
            W = E.Matter;
            G = W.Cells;
            Fx = W.Fx;
            Do = A.Effects;
            Random = W.Random;
            Limbs = world.Limbs;
            Define();
            string where = "Bosses/" + Id + ".json";
            _logic = new MoveLogic[def.Moves.Length];
            foreach (MoveDef m in def.Moves)
                _logic[m.Index] = _byName.TryGetValue(m.Id, out MoveLogic l)
                    ? l
                    : throw new ContentException(where + " ▸ moves", "đòn '" + m.Id + "' chưa có cơ chế trong mã");
            foreach (string id in _byName.Keys) def.Move(id);
            _ruleWhen = new Func<bool>[def.Rules.Length];
            for (int k = 0; k < _ruleWhen.Length; k++)
                if (def.Rules[k].When != "")
                    _ruleWhen[k] = _when.TryGetValue(def.Rules[k].When, out Func<bool> f)
                        ? f
                        : throw new ContentException(where + " ▸ ai.rules",
                        "không có điều kiện '" + def.Rules[k].When + "' (có: " + string.Join(", ", _when.Keys) + ")");
            foreach (ControlDef c in def.Controls)
                if (c.Pick != "" && !_pick.ContainsKey(c.Pick))
                    throw new ContentException(where + " ▸ controls",
                        "không có hàm chọn đòn '" + c.Pick + "' (có: " + string.Join(", ", _pick.Keys) + ")");
        }

        internal MoveLogic Logic(MoveDef m) => _logic[m.Index];
        internal Func<bool> RuleWhen(int rule) => _ruleWhen[rule];

        internal MoveDef MoveFor(ControlDef c)
        {
            if (c.Pick == "") return c.Move;
            string id = _pick[c.Pick]();
            return id == null ? null : Def.Move(id);
        }

        internal readonly struct Focus : IDisposable
        {
            readonly BossScript _s;
            readonly Entity _me;
            readonly BossState _b;

            internal Focus(BossScript s, BossState b)
            {
                _s = s;
                _me = s.Me;
                _b = s.B;
                s.Me = b.Self;
                s.B = b;
            }

            public void Dispose()
            {
                _s.Me = _me;
                _s.B = _b;
            }
        }

        /// <summary>Trỏ lớp này vào một boss trong phạm vi using; lồng nhau được (boss đánh boss).</summary>
        internal Focus On(BossState b) => new Focus(this, b);

        // ================================================================ BỘ CÔNG CỤ CHO ĐÒN
        protected double Dt => B.Dt;
        protected int Frame => _world.Clock.Frame;
        /// <summary>1 = pha đầu, 2 = pha giữa, 3 = pha cuối.</summary>
        protected int Stage => B.Stage;
        /// <summary>Tâm Lõi đầu khung.</summary>
        protected double Cx => B.Cx;
        protected double Cy => B.Cy;
        /// <summary>Đối thủ (người lái: kẻ tay đang chạm) và tâm của nó. Không có ai thì FoeX, FoeY là chỗ tay chỉ.</summary>
        protected Entity Foe => B.Foe;
        protected bool HasFoe => !B.Foe.IsNone;
        protected double FoeX => B.FoeX;
        protected double FoeY => B.FoeY;
        /// <summary>Tay người lái (AI: tâm đối thủ).</summary>
        protected double HandX => B.HandX;
        protected double HandY => B.HandY;
        protected ref Body Body => ref A.Bodies.Get(Me);
        protected ref Body BodyOf(Entity e) => ref A.Bodies.Get(e);
        protected ref Motor MotorOf(Entity e) => ref A.Motors.Get(e);
        protected ref Vitals Life => ref A.Vitals.Get(Me);
        protected ref StatusSet StatusOf(Entity e) => ref A.Statuses.Get(e);
        protected int Face => A.Motors.Get(Me).Face;
        protected static double Clamp(double v, double a, double b) => DMath.Clamp(v, a, b);
        protected static double Lerp(double a, double b, double t) => a + (b - a) * t;
        /// <summary>Hướng từ a tới b: −1 hoặc +1 (bằng nhau tính là +1).</summary>
        protected static int Toward(double a, double b) => b >= a ? 1 : -1;

        readonly List<Entity>[] _foes = { new List<Entity>(), new List<Entity>(), new List<Entity>(), new List<Entity>() };
        int _foesTurn;

        /// <summary>Mọi địch còn sống trên sân. Danh sách dùng lại: đừng giữ qua khung sau.</summary>
        protected List<Entity> Enemies()
        {
            List<Entity> l = _foes[_foesTurn++ & 3];
            l.Clear();
            for (int n = 0; n < A.Characters.Count; n++)
                if (A.IsEnemy(Me, A.Characters[n])) l.Add(A.Characters[n]);
            return l;
        }

        protected bool Hit(Entity f, double damage, Element element, double kx = double.NaN, double ky = double.NaN, double stun = .12) =>
            A.Hit(f, new Blow(damage, element, kx, ky, stun));

        /// <summary>Boss tự mất máu vì cơ chế của chính nó: không qua giáp.</summary>
        protected void HurtSelf(double damage, Element element, bool pop = true)
        {
            B.SelfHit = true;
            A.Chip(Me, damage, element, pop);
            B.SelfHit = false;
        }

        protected void Heal(double hp)
        {
            ref Vitals v = ref Life;
            v.Hp = DMath.Min(v.MaxHp, v.Hp + hp);
        }

        /// <summary>Người bị giam vừa đổi phím so với khung trước: một lần vùng vẫy.</summary>
        protected bool Struggled(Entity victim)
        {
            MoveIntent i = A.Intents.Get(victim);
            int keys = (i.Left ? 1 : 0) | (i.Right ? 2 : 0) | (i.Jump ? 4 : 0) | (i.Up ? 8 : 0);
            if (!_world.Captives.Has(victim)) _world.Captives.Add(victim, default);
            ref Captive c = ref _world.Captives.Get(victim);
            bool changed = keys != 0 && keys != c.Keys;
            c.Keys = keys;
            return changed;
        }

        // ---------------------------------------------------------------- thân bay
        /// <summary>Boss đi bộ mà lơ lửng được: khử trọng lực, kéo vận tốc đứng về want với độ nhạy rate.</summary>
        protected void Hover(double want, double rate)
        {
            ref Body p = ref Body;
            p.Vy = p.Vy + (want - p.Vy) * DMath.Min(1, Dt * rate) - W.Rules.Gravity * Dt;
        }

        /// <summary>Vận tốc đứng mà người lái muốn; chạm trần hay sàn của vùng bay thì thôi.</summary>
        protected double PilotClimb(double speed, double top, double bottom)
        {
            double want = Clamp(Steering.DirY, -1, 1) * speed;
            double y = Body.Y;
            return (y < top && want < 0) || (y > bottom && want > 0) ? 0 : want;
        }

        protected void StunAtLeast(Entity f, double seconds)
        {
            ref Motor m = ref A.Motors.Get(f);
            m.Stun = DMath.Max(m.Stun, seconds);
        }

        protected bool Open(int x, int y) => Limbs.Open(x, y);
        protected int Grow(int x, int y, byte mat, double heat = 0) => Limbs.Grow(x, y, mat, heat);
        protected int SurfaceBelow(int x, int y) => G.SurfaceBelow(x, y);

        /// <summary>Kết cấu đã đổi: tính lại sớm; now = ngay khung sau.</summary>
        protected void StructureChanged(bool now)
        {
            G.Dirty = true;
            if (now) G.Urgent = true;
        }

        protected int GrainsFree => MaxGrains - W.Grains.Count;

        // ---------------------------------------------------------------- người lái
        protected bool Piloted => _world.Pilots.Has(Me);
        /// <summary>Đầu vào của người lái (chỉ khi Piloted).</summary>
        protected ref BossPilot Steering => ref _world.Pilots.Get(Me);
        /// <summary>Đòn này do người lái bấm nút: dùng được Held, Flick, Pressed.</summary>
        protected bool Manual => Piloted && B.Move != null && B.Move.Button >= 0;
        /// <summary>Nút ra đòn còn được giữ.</summary>
        protected bool Held => Manual && _world.Pilots.Get(Me).Down((BossButton)B.Move.Button);

        /// <summary>Nút vừa bấm trong lúc đang ra đòn; hỏi trúng thì lần bấm đó coi như đã dùng.</summary>
        protected bool Pressed(BossButton b)
        {
            if (!Piloted || !(B.Hand.Press[(int)b] > 0)) return false;
            B.Hand.Press[(int)b] = 0;
            return true;
        }

        /// <summary>Vận tốc tay mấy khung gần nhất (px/s). Trả về độ lớn.</summary>
        protected double Flick(out double vx, out double vy)
        {
            PilotHand h = B.Hand;
            vx = vy = 0;
            if (h.TrailCount < 2) return 0;
            int last = h.TrailCount - 1;
            double t = DMath.Max(Dt, (h.TrailFrame[last] - h.TrailFrame[0]) * Dt);
            vx = DMath.Clamp((h.TrailX[last] - h.TrailX[0]) / t, -520, 520);
            vy = DMath.Clamp((h.TrailY[last] - h.TrailY[0]) / t, -520, 520);
            return DMath.Hypot(vx, vy);
        }

        // ---------------------------------------------------------------- nhịp đòn
        protected BossMove Now => B.Move;

        /// <summary>Đổi câu báo trên thẻ máu; hold = giữ câu này vài giây.</summary>
        protected void Say(string tell, double hold = 0)
        {
            B.Tell = tell;
            if (hold > 0) B.TellTime = hold;
        }

        /// <summary>Sang bước kế của đòn.</summary>
        protected void Next(string tell = null)
        {
            B.Move.Sub++;
            B.Move.T = 0;
            if (tell != null) B.Tell = tell;
        }

        /// <summary>Hết đòn: buông tay, nghỉ cooldown giây. loose = đánh rơi vật đang cầm thay vì thả ra bình thường.</summary>
        protected void End(double cooldown, string tell = null, bool loose = false)
        {
            Limbs.ReleaseArms(B, loose);
            B.Move = null;
            B.Cooldown = B.CooldownMax = cooldown;
            B.Tell = tell ?? (B.TellTime > 0 ? B.Tell : "");
        }

        /// <summary>Nối sang đòn khác mà không buông thứ đang cầm, giữ nguyên nút. Trả về đòn mới (trí nhớ mới tinh).</summary>
        protected BossMove Chain(string id, int sub = 0, string tell = null)
        {
            BossMove m = B.Move;
            MoveDef d = Def.Move(id);
            B.Move = new BossMove { Def = d, Sub = sub, X = m.X, Y = m.Y, Ring = d.Ring, Button = m.Button, Memory = NewMoveMemory() };
            B.Tell = tell ?? d.Tell;
            return B.Move;
        }

        /// <summary>Hở Lõi chủ động · khép Lõi sớm (khung sau tính là hồi) · kéo thân treo về điểm rình dù thiếu chân.</summary>
        protected void Stagger(double seconds) => B.Stagger = DMath.Max(B.Stagger, seconds);

        protected void EndStagger()
        {
            if (B.Stagger > 0) B.Stagger = 1e-4;
        }

        /// <summary>
        /// Mỗi lần hở Lõi chỉ lấy được một phần máu: cộng damage vào, true khi đã quá <paramref name="cap"/> × máu tối đa.
        /// </summary>
        protected bool WindowSpent(double damage, double cap)
        {
            B.WindowDamage += damage;
            return B.WindowDamage >= cap * Life.MaxHp;
        }

        protected void Lift(double seconds) => B.Lift = DMath.Max(B.Lift, seconds);
        protected bool Shed(Leg l, bool burnt = false) => Limbs.Shed(B, l, burnt);
        protected int RegrowNow(double n, double reach = 0, double stretch = 0, double up = 0) => Limbs.RegrowNow(B, n, reach, stretch, up);

        // ---------------------------------------------------------------- tay và khối
        protected Arm ArmOn(int side)
        {
            foreach (Arm a in B.Arms)
                if (a.Side == side) return a;
            return null;
        }

        /// <summary>Tay của bên đã chọn cho đòn này; chưa chọn thì lấy bên gần mục tiêu x.</summary>
        protected Arm ArmToward(double x)
        {
            if (B.Move.Side == 0) B.Move.Side = Toward(Cx, x);
            return ArmOn(B.Move.Side);
        }

        /// <summary>Vươn tay từ Lõi tới (x, y) trong <paramref name="seconds"/> giây nhịp đòn.</summary>
        protected void ReachTo(Arm arm, double x, double y, double seconds)
        {
            double t = DMath.Clamp(B.Move.T / seconds, 0, 1);
            arm.Active = true;
            arm.TipX = Lerp(Cx, x, t);
            arm.TipY = Lerp(Cy, y, t);
        }

        protected ref Chunk ChunkOf(Entity e) => ref W.Chunks.Get(e);

        /// <summary>Khối còn đó và đang trong tay mình (đang giằng co cũng tính, trừ khi allowTug = false).</summary>
        protected bool Holds(Entity e, bool allowTug = true) => W.Chunks.Alive(e)
            && (W.Chunks.Get(e).HeldBy == Me || (allowTug && Tugging(e)));

        protected bool Tugging(Entity e)
        {
            if (!W.Chunks.Alive(e)) return false;
            ref ChunkGrip g = ref E.Grip.Of(e);
            return g.Tug && g.Holder == Me;
        }

        /// <summary>Giằng co: kéo khối về phía Lõi với lực strength.</summary>
        protected void TugPull(Entity e, double strength)
        {
            ref Chunk c = ref W.Chunks.Get(e);
            double dx = Cx - c.Cx;
            double dy = Cy - c.Cy;
            double d = DMath.Or(DMath.Hypot(dx, dy), 1);
            E.Grip.Of(e).HolderPull = new Pull { X = dx / d * strength, Y = dy / d * strength, Strength = strength };
        }

        /// <summary>Lái khối đang cầm về (x, y): vận tốc muốn = độ lệch × gain, tối đa max; rate = độ nhạy bám theo.</summary>
        protected void Steer(Entity e, double x, double y, double gain, double max, double rate)
        {
            ref Chunk c = ref W.Chunks.Get(e);
            double k = DMath.Min(1, Dt * rate);
            c.Vx += (DMath.Clamp((x - c.Cx) * gain, -max, max) - c.Vx) * k;
            c.Vy += (DMath.Clamp((y - c.Cy) * gain, -max, max) - c.Vy) * k;
        }

        protected void ThrowChunk(Entity e, double vx, double vy)
        {
            ref Chunk c = ref W.Chunks.Get(e);
            c.HeldBy = Entity.None;
            c.Owner = Me;
            c.Hit.Clear();
            c.Crush.Clear();
            c.Vx = vx;
            c.Vy = vy;
            E.Grip.Of(e).Grip = 1;
        }

        /// <summary>Bỏ khối khỏi thế giới mà không thả pixel ra (bên gọi tự lo các ô của nó).</summary>
        protected void RetireChunk(Entity e)
        {
            W.Chunks.Dissolve(e);
            E.Grip.Of(e).Tug = false;
        }

        /// <summary>Nung khối thêm amount độ: mọi ô nguội hơn mức mới đều nóng lên theo.</summary>
        protected void Warm(Entity e, double amount)
        {
            ref Chunk c = ref W.Chunks.Get(e);
            c.Hot = DMath.Min(255, c.Hot + amount);
            for (int k = 0; k < c.N; k++)
                if (c.Heats[k] < c.Hot) c.Heats[k] = (byte)c.Hot;
        }

        /// <summary>Giật một mảng địa hình đúng chất gần (x, y) thành khối đang cầm. None nếu không đủ ô.</summary>
        protected Entity RipChunk(double x, double y, byte mat, double most, in RipShape shape)
        {
            List<int> cells = _world.Rip.Find(x, y, mat, most, shape);
            if (cells == null) return Entity.None;
            Entity e = W.Chunks.Make(cells, 0, 0, Me, Me);
            StructureChanged(true);
            Fx.Shake(4);
            ref Chunk c = ref W.Chunks.Get(e);
            Fx.Ring(c.Cx, c.Cy, 16, Def.Look.RipRing);
            Fx.Spark(c.Cx, c.Cy, 10, Def.Look.RipDust, -25);
            return e;
        }

        /// <summary>Bẻ khối làm đôi theo đường đứng qua tâm. Dải nứt thành hạt bay, vật chất không mất đi.</summary>
        protected bool SplitChunk(Entity e, SplitSpec o)
        {
            if (!W.Chunks.Alive(e)) return false;
            ref Chunk c = ref W.Chunks.Get(e);
            if (c.Live < o.MinLive) return false;
            double cx = c.Cx, cy = c.Cy;
            List<LooseCell> left = new List<LooseCell>();
            List<LooseCell> right = new List<LooseCell>();
            List<LooseCell> crack = new List<LooseCell>();
            for (int k = 0; k < c.N; k++)
            {
                if (c.Mats[k] == 0) continue;
                var q = new LooseCell { X = c.Xs[k] + c.Ox, Y = c.Ys[k] + c.Oy, Mat = c.Mats[k], Heat = c.Heats[k] };
                double dx = q.X + .5 - cx;
                (dx < -.8 ? left : dx > .8 ? right : crack).Add(q);
            }
            if (left.Count < 6 || right.Count < 6) return false;
            RetireChunk(e);
            foreach (LooseCell q in crack)
                if (GrainsFree > 25 && !W.Table.NoCrumble[q.Mat])
                    W.Spawn(q.X + .5, q.Y + .5, o.Debris, (Random.Next() - .5) * 160, 40 + Random.Next() * 60, Me, true, o.Effect,
                        o.Element, q.Heat);
                else left.Add(q);
            W.Chunks.MakeFrom(left, -o.FlingX, o.FlingY, Me);
            W.Chunks.MakeFrom(right, o.FlingX, o.FlingY, Me);
            Fx.HitStop(3);
            Fx.Shake(9);
            Fx.Ring(cx, cy, 28, o.RingRgb);
            Fx.Spark(cx, cy, 20, o.DustRgb, -20);
            return true;
        }

        /// <summary>
        /// Quét lưới theo bước, chỉ xét ô đúng chất và không thuộc khối đang bay. score trả về NaN để bỏ ô; điểm bằng nhau thì lấy ô gặp
        /// trước.
        /// </summary>
        protected Spot? Scan(byte mat, int x0, int x1, int stepX, int y0, int y1, int stepY, Func<int, int, double> score)
        {
            Spot? best = null;
            double top = -1e9;
            for (int y = y0; y <= y1; y += stepY)
                for (int x = x0; x <= x1; x += stepX)
                {
                    int i = y * GW + x;
                    if (G.Mat[i] != mat || G.Dyn[i] != 0) continue;
                    double s = score(x, y);
                    if (s > top)
                    {
                        top = s;
                        best = new Spot(x, y);
                    }
                }
            return best;
        }
    }

    /// <summary>Bản có kiểu: N = bảng số của boss, S = trí nhớ của boss, M = trí nhớ của đòn đang ra.</summary>
    public abstract class BossScript<TNumbers, TMemory, TMove> : BossScript
        where TNumbers : BossNumbers where TMemory : BossMemory, new() where TMove : MoveMemory, new()
    {
        protected BossScript(string id) : base(id) { }
        protected TNumbers N => (TNumbers)B.Numbers;
        protected TMemory S => (TMemory)B.Own;
        protected TMove M => (TMove)B.Move.Memory;
        public sealed override BossMemory NewMemory() => new TMemory();
        public sealed override MoveMemory NewMoveMemory() => new TMove();
    }
}

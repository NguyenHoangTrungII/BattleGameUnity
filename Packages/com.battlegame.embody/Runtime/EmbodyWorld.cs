using Battle.Actors;
using Battle.Anatomy;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;

namespace Battle.Embody
{
    /// <summary>Ai có cơ thể giải phẫu: không ai, mọi võ sĩ trừ boss, hay chỉ những ai được gọi <see cref="EmbodyWorld.Attach"/>.</summary>
    public enum AttachMode : byte { Nobody, Everyone, Manual }

    /// <summary>
    /// CỬA VÀO của module Gắn thân: cho võ sĩ một cơ thể giải phẫu, tháo ra, và hỏi ai đang mang cơ thể nào. Cơ thể chỉ thay phần
    /// chuyển động và vết thương của võ sĩ; máu, mana, trạng thái, bàn tay, kit và bot giữ nguyên.
    /// </summary>
    public sealed class EmbodyWorld
    {
        public readonly ElementsWorld Elements;
        public readonly ActorWorld Actors;
        public readonly EmbodyDef Def;
        public readonly BodyWorld Anatomy;
        public readonly ComponentPool<Embodied> Embodied;
        /// <summary>
        /// Phím chuột của người chơi, do client ghi mỗi khung. Không có component này thì cơ thể chỉ đi theo ý định đi đứng như
        /// bot.
        /// </summary>
        public readonly ComponentPool<BodyControls> Controls;
        /// <summary>Hai bàn tay đang chia thế nào (HUD đọc).</summary>
        public readonly ComponentPool<HandShare> Shares;
        /// <summary>Đổi lúc nào cũng được, có hiệu lực từ khung sau. Nobody = mọi võ sĩ trở về hộp 9 × 18.</summary>
        public AttachMode Mode = AttachMode.Everyone;

        internal readonly PixelBodyHost Host;
        internal readonly BoxOps Box;
        internal readonly StrikeOps Strikes;
        internal readonly ControlOps Control;
        internal readonly BodyDriver Driver;
        /// <summary>Đòn đang giáng xuống đã được module Anatomy tính vết thương rồi, đừng tính lần nữa.</summary>
        internal bool WoundsDone;
        int _nextId = FirstId, _loose = -1;
        const int FirstId = 9001, RenewFrames = 150;

        internal EmbodyWorld(World w, ElementsWorld elements, EmbodyDef def)
        {
            Elements = elements;
            Actors = elements.Actors;
            Def = def;
            Embodied = w.Pool<Embodied>();
            Controls = w.Pool<BodyControls>();
            Shares = w.Pool<HandShare>();
            Host = new PixelBodyHost(this, w);
            Anatomy = new BodyWorld(def.Body, Host) { Width = GridSpec.GW, Height = GridSpec.GH };
            Box = new BoxOps(Actors.Matter);
            Control = new ControlOps(this);
            Driver = new BodyDriver(this);
            Strikes = new StrikeOps(this);
            Anatomy.Extensions.Add(Strikes);
            w.Cleared += Reset;
        }

        /// <summary>So từng khung với bản JS: giữ nguyên cả những chỗ bản JS làm chưa tới.</summary>
        internal bool JsParity => Actors.Matter.Rules.JsParity;

        void Reset()
        {
            Anatomy.Clear();
            Host.Clear();
            _nextId = FirstId;
            _loose = -1;
        }

        // ---------------------------------------------------------------- gắn và tháo
        /// <summary>Cho võ sĩ một cơ thể đứng đúng chỗ hộp thân của nó đang đứng.</summary>
        /// <param name="build">Thể hình trong builds.json; bỏ trống thì theo nhân vật.</param>
        public LivingBody Attach(Entity e, string build = null)
        {
            if (Embodied.Has(e)) Remove(e);
            ref Body box = ref Actors.Bodies.Get(e);
            LivingBody b = Anatomy.Create(_nextId++, build ?? BuildOf(e), box.X + box.W / 2, box.Y + box.H - 18,
                DMath.SignOr(Actors.Motors.Get(e).Face, 1));
            var m = new Embodied { Body = b };
            Box.Wrap(ref m, ref box);
            Embodied.Add(e, m);
            Actors.Drivers.Add(e, new Driver { By = Driver });
            Arrange();
            return b;
        }

        /// <summary>Trả võ sĩ về hộp thân thường, bàn chân giữ nguyên chỗ.</summary>
        public void Detach(Entity e)
        {
            if (!Embodied.Has(e)) return;
            Remove(e);
            ref Body box = ref Actors.Bodies.Get(e);
            double cx = box.Cx, foot = box.Y + box.H;
            box.W = LivingBody.StandWidth;
            box.H = LivingBody.StandHeight;
            box.X = cx - box.W / 2;
            box.Y = foot - box.H;
        }

        void Remove(Entity e)
        {
            if (Shares.Has(e) && Shares.Get(e).On) Control.Stop(e, ref Shares.Get(e));
            Embodied.Remove(e);
            Actors.Drivers.Remove(e);
            Arrange();
        }

        string BuildOf(Entity e) => Def.Of(Actors.Characters.Get(e).Def).Build;

        /// <summary>Cơ thể luôn bước theo đúng thứ tự võ sĩ đứng trong trận.</summary>
        internal void Arrange()
        {
            Anatomy.Bodies.Clear();
            for (int n = 0; n < Actors.Characters.Count; n++)
                if (Embodied.Has(Actors.Characters[n])) Anatomy.Bodies.Add(Embodied.Get(Actors.Characters[n]).Body);
        }

        /// <summary>Bia tập không gục được: thân nát rồi thì lát sau có thân mới.</summary>
        void Renew(Entity e)
        {
            ref Embodied m = ref Embodied.Get(e);
            ref Vitals v = ref Actors.Vitals.Get(e);
            if (JsParity || m.Body.Alive || !v.Immortal || ++m.GoneFrames < RenewFrames) return;
            Attach(e);
            v.Hp = v.MaxHp;
        }

        /// <summary>Đầu khung: ai vừa xuất hiện thì gắn thân, ai vừa đổi nhân vật thì đổi thân, tắt thì tháo hết.</summary>
        internal void Settle()
        {
            for (int n = 0; n < Actors.Characters.Count && Mode != AttachMode.Manual; n++)
            {
                Entity e = Actors.Characters[n];
                bool has = Embodied.Has(e);
                if (Mode == AttachMode.Nobody)
                {
                    if (has) Detach(e);
                    continue;
                }
                if (!Actors.IsAlive(e) || !has && Actors.Drivers.Has(e)) continue;    // boss đã có engine riêng lái
                if (!has || Embodied.Get(e).Body.Alive && Embodied.Get(e).Body.Plan.Build.Key != BuildOf(e)) Attach(e);
            }
            if (Anatomy.Bodies.Count != Embodied.Count) Arrange();
            for (int n = 0; n < Embodied.Count; n++) Renew(Embodied[n]);
        }

        /// <summary>Võ sĩ đang mang cơ thể này (None nếu không ai).</summary>
        public Entity OwnerOf(LivingBody b)
        {
            for (int n = 0; n < Embodied.Count; n++)
                if (Embodied.Get(Embodied[n]).Body == b) return Embodied[n];
            return Entity.None;
        }

        /// <summary>Số ô chất này đang nằm trong tay các cơ thể, ngoài lưới pixel.</summary>
        public int HeldCells(byte mat) => Host.Held[mat];

        // ---------------------------------------------------------------- mỗi khung
        /// <summary>Nắm đất đang bay trúng ai, rồi mọi vật rời bước. Chạy đúng một lần mỗi khung, ngay trước cơ thể đầu tiên.</summary>
        internal void StepLoose(in Tick tick)
        {
            if (_loose == tick.Frame) return;
            _loose = tick.Frame;
            Anatomy.Frame = tick.Frame;
            Strikes.ThrownHits();
            Anatomy.StepWorld(tick.Dt);
        }

        /// <summary>Thế giới dời cơ thể đi (khối chở, boss kéo): bàn chân đi theo, không bị bỏ lại chỗ cũ.</summary>
        internal void Carry(LivingBody b, double dx, double dy)
        {
            b.X += dx;
            b.Y += dy;
            if (JsParity) return;                                       // bản JS tìm bàn chân sai chỗ nên chỉ dời phần thân
            foreach (Side side in Sides.All)
            {
                FootTrack f = b.Locomotion.Gait.Feet[side];
                f.Wx += dx;
                f.Wy += dy;
                f.StartX += dx;
                f.TargetX += dx;
            }
        }

        /// <summary>
        /// Giáng một đòn của tay chân hay vật ném lên võ sĩ, boss cũng được. False = không ăn thua (đang miễn nhiễm, đã gục).
        /// </summary>
        internal bool Land(Entity foe, in Blow blow) => (!Embodied.Has(foe) || Embodied.Get(foe).Body.Alive) && LandWounded(foe, blow);

        /// <summary>
        /// Máu mất, cú hất và choáng của một đòn mà vết thương trên cơ thể đã được tính riêng (lưỡi kiếm đã cắt, búa đã nện).
        /// </summary>
        public bool LandWounded(Entity foe, in Blow blow)
        {
            WoundsDone = true;
            bool landed = Actors.Hit(foe, blow);
            WoundsDone = false;
            return landed;
        }

        internal string LabelOf(Element e) => e == Element.Neutral
            ? "VA ĐẬP"
            : "ĐÒN HỆ " + Actors.Model.ElementOf(e).Name.ToUpperInvariant();

        /// <summary>Chập mạnh hai lòng bàn tay: phép nhỏ theo hệ của cơ thể, mạnh theo đà tay.</summary>
        internal void PalmBurst(LivingBody b, in PalmCast cast)
        {
            Entity e = OwnerOf(b);
            if (e.IsNone) return;
            Element element = Def.Of(Actors.Characters.Get(e).Def).Palm;
            int dir = DMath.SignOr(cast.DirX, Actors.Motors.Get(e).Face);
            Actors.Effects.Run(Def.PalmOf(element), cast.X + cast.DirX * 3, cast.Y + cast.DirY * 3,
                new Cause(e, element, dir, DMath.Clamp(cast.Power, .6, 2.2)));
        }

        /// <summary>Chi đứt và xác. Chạy cuối phần nhân vật, kể cả khi không còn cơ thể nào sống.</summary>
        internal void StepPieces(in Tick tick)
        {
            if (JsParity) return;                                       // bản JS để mảnh đứt lơ lửng, không vẽ
            StepLoose(tick);
            Anatomy.StepPieces(tick.Dt);
        }

        /// <summary>Võ sĩ gục vì hết máu: cơ thể đổ xuống thành xác.</summary>
        internal void Collapse(Entity e)
        {
            LivingBody b = Embodied.Get(e).Body;
            if (b.Alive && !JsParity) Anatomy.Kill(b, b.Vx * 1.6, b.Vy);
        }

        // ---------------------------------------------------------------- lưu và nạp
        internal void Sync(StateSync s, StateRefs refs)
        {
            s.Enum(ref Mode, "mode");
            s.I32(ref _nextId, "nextId");
            Host.Sync(s);
            int n = s.Count(Embodied.Count, "embodied");
            var who = new Entity[n];
            for (int k = 0; k < n; k++)
            {
                if (!s.Reading) who[k] = OwnerOf(Anatomy.Bodies[k]);
                refs.Body(s, ref who[k], "who");
            }
            Anatomy.Sync(s);
            for (int k = 0; k < n; k++)
            {
                Embodied m = s.Reading ? new Embodied { Body = Anatomy.Bodies[k] } : Embodied.Get(who[k]);
                s.F64(ref m.X, "x");
                s.F64(ref m.Y, "y");
                s.F64(ref m.Vx, "vx");
                s.F64(ref m.Vy, "vy");
                s.F64(ref m.OwnVx, "ownVx");
                s.F64(ref m.OwnVy, "ownVy");
                s.F64(ref m.DashVx, "dashVx");
                s.F64(ref m.Stuck, "stuck");
                s.F64(ref m.StuckX, "stuckX");
                s.F64(ref m.HandWait.Front, "handWait.front");
                s.F64(ref m.HandWait.Back, "handWait.back");
                s.F64(ref m.FootWait.Front, "footWait.front");
                s.F64(ref m.FootWait.Back, "footWait.back");
                s.I32(ref m.GoneFrames, "gone");
                bool shared = Shares.Has(who[k]);
                s.Bool(ref shared, "share");
                if (s.Reading)
                {
                    Embodied.Add(who[k], m);
                    Actors.Drivers.Add(who[k], new Driver { By = Driver });
                    if (shared)
                    {
                        Shares.Add(who[k], default);
                        Controls.Add(who[k], default);
                    }
                }
                if (shared) Shares.Get(who[k]).Sync(s);
            }
        }
    }
}

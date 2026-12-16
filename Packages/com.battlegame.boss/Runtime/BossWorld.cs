using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;

namespace Battle.Bosses
{
    /// <summary>Người đang bị boss giam (kén, ngậm trong mồm): nhớ phím vừa bấm để biết lúc nào là vùng vẫy.</summary>
    public struct Captive { public int Keys; }

    /// <summary>CỬA VÀO của module Boss: sinh boss, giao cho người lái, ra đòn theo lệnh, và vài công cụ thử nghiệm.</summary>
    public sealed class BossWorld
    {
        public readonly ElementsWorld Elements;
        public readonly BossCatalog Catalog;
        public readonly SimClock Clock;
        public readonly ComponentPool<Boss> Bosses;
        public readonly ComponentPool<BossPilot> Pilots;
        public readonly ComponentPool<Captive> Captives;
        public readonly LimbOps Limbs;
        /// <summary>Tắt thì boss vẫn rình nhưng không tự ra đòn (thử từng đòn bằng <see cref="Trigger"/>).</summary>
        public bool AiEnabled = true;

        internal readonly MoveOps Moves;
        internal readonly PilotOps Pilot;
        internal readonly RipOps Rip;
        internal readonly BossDriver Driver;
        readonly BossScript[] _scripts;

        internal BossWorld(World w, ElementsWorld e, BossCatalog catalog)
        {
            Elements = e;
            Catalog = catalog;
            Clock = e.Clock;
            Bosses = w.Pool<Boss>();
            Pilots = w.Pool<BossPilot>();
            Captives = w.Pool<Captive>();
            Limbs = new LimbOps(e);
            Moves = new MoveOps(this);
            Pilot = new PilotOps(this);
            Rip = new RipOps(e.Matter.Cells);
            Driver = new BossDriver(this);
            _scripts = new BossScript[catalog.Bosses.Length];
            BossScript[] all = catalog.Scripts();
            for (int k = 0; k < _scripts.Length; k++)
            {
                BossDef d = catalog.Bosses[k];
                foreach (BossScript s in all)
                    if (s.Id == d.Id) _scripts[k] = s;
                _scripts[k].Attach(this, d);
                foreach (StatusDef q in d.Statuses) e.Actors.Ports.StatusTicks[(int)q.Id] = new OwnStatusTick(_scripts[k]);
            }
        }

        sealed class OwnStatusTick : IStatusTick
        {
            readonly BossScript _s;
            internal OwnStatusTick(BossScript s) { _s = s; }
            public void Tick(Entity e, ref StatusSet s, in Tick tick) => _s.StatusTick(e, ref s, tick.Dt);
        }

        internal BossScript ScriptOf(BossState b)
        {
            for (int k = 0; k < _scripts.Length; k++)
                if (_scripts[k].Def == b.Def) return _scripts[k];
            return null;
        }

        public bool IsBoss(Entity e) => Bosses.Has(e);
        public BossState Of(Entity e) => Bosses.Get(e).State;

        // ---------------------------------------------------------------- sinh boss
        /// <summary>Đặt boss với góc trên-trái ở (x, y) rồi bám hết các chân.</summary>
        public Entity Spawn(BossDef def, double x, double y, int difficulty = 0, int face = -1, int team = 1, int slot = 1)
        {
            ActorWorld a = Elements.Actors;
            Entity e = a.Spawn(def.Character, x, face, team, slot, bot: true);
            ref Body p = ref a.Bodies.Get(e);
            p.Y = y;
            p.W = def.W;
            p.H = def.H;
            ref Vitals v = ref a.Vitals.Get(e);
            BossState b = Attach(e, def, difficulty);
            v.Hp = v.MaxHp = b.Difficulty.Hp;
            b.GoalX = b.AimX = p.Cx;
            b.GoalY = b.AimY = p.Cy;
            foreach (Leg l in b.Legs)
            {
                l.KneeX = l.TipX = x;
                l.KneeY = l.TipY = y;
            }
            foreach (Arm arm in b.Arms)
            {
                arm.TipX = arm.RootX = p.Cx;
                arm.TipY = arm.RootY = p.Cy;
            }
            Limbs.PlantAll(b, p.Cx, p.Cy);
            return e;
        }

        internal BossState Attach(Entity e, BossDef def, int difficulty)
        {
            BossScript s = null;
            foreach (BossScript q in _scripts)
                if (q.Def == def) s = q;
            var b = new BossState(e, def, def.Difficulties[difficulty], s.NewMemory());
            Bosses.Add(e, new Boss { State = b });
            Elements.Actors.Drivers.Add(e, new Driver { By = Driver });
            return b;
        }

        internal BossState Restore(Entity e, BossDef def, int difficulty, State.StateSync s, StateRefs refs)
        {
            BossState b = Attach(e, def, difficulty);
            Sync(b, s, refs);
            return b;
        }

        internal void Sync(BossState b, State.StateSync s, StateRefs refs) => b.Sync(s, refs, ScriptOf(b).NewMoveMemory);

        // ---------------------------------------------------------------- điều khiển
        /// <summary>Giao boss cho người lái (ghi <see cref="BossPilot"/> mỗi khung) hoặc trả lại cho AI.</summary>
        public void SetPilot(Entity boss, bool piloted, in BossPilot first = default)
        {
            if (piloted) Pilots.Add(boss, first); else Pilots.Remove(boss);
            Pilot.Take(boss);
        }

        /// <summary>Ra đòn ngay, bỏ qua thời gian nghỉ. False nếu boss đang rơi, đang hở Lõi, hoặc đòn không có mục tiêu.</summary>
        public bool Trigger(Entity boss, MoveDef move) => Moves.Trigger(boss, move);

        /// <summary>Thước đo của đòn đang ra (0..1), NaN nếu đòn không có.</summary>
        public double Meter(Entity boss)
        {
            BossState b = Of(boss);
            if (b.Move == null) return double.NaN;
            BossScript s = ScriptOf(b);
            System.Func<double> f = s.Logic(b.Move.Def).Meter;
            if (f == null) return double.NaN;
            using (s.On(b)) return f();
        }

        // ---------------------------------------------------------------- công cụ thử nghiệm
        /// <summary>Chặt một chân đang bám, như một nhát chém thật.</summary>
        public bool CutLeg(Entity boss)
        {
            foreach (Leg l in Of(boss).Legs)
                if (l.Alive)
                {
                    Limbs.CutAtKnee(l, 10, 0xff6b6b);
                    return true;
                }
            return false;
        }

        /// <summary>Chặt đủ chân để boss mất treo. Trả về số chân đã chặt.</summary>
        public int CutToDrop(Entity boss)
        {
            BossState b = Of(boss);
            int n = System.Math.Max(0, b.LegsAlive - (int)b.Numbers.DropAt);
            int k = 0;
            foreach (Leg l in b.Legs)
                if (l.Alive && k < n)
                {
                    Limbs.CutAtKnee(l, 8, 0xffd27a);
                    k++;
                }
            return n;
        }

        public void RegrowAll(Entity boss)
        {
            BossState b = Of(boss);
            b.Stagger = 0;
            foreach (Leg l in b.Legs)
                if (!l.Alive) l.RegrowTime = 0;
        }
    }
}

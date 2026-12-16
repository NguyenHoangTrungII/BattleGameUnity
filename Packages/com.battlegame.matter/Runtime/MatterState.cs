using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Modules;
using Battle.State;
using static Battle.Matter.GridSpec;

namespace Battle.Matter
{
    /// <summary>
    /// Đổi qua lại giữa tham chiếu trong bộ nhớ (Entity) và tham chiếu trong bản chụp: nhân vật ghi bằng số thứ tự (từ 1),
    /// khối ghi bằng mã khối; 0 = không có. Nhờ vậy bản chụp không phụ thuộc mã thực thể của từng máy.
    /// </summary>
    public sealed class StateRefs
    {
        readonly MatterWorld _m;
        public StateRefs(MatterWorld m) { _m = m; }

        public int Body(Entity e)
        {
            if (e.IsNone) return 0;
            for (int n = 0; n < _m.Bodies.Count; n++)
                if (_m.Bodies[n] == e) return n + 1;
            return 0;
        }

        public Entity Body(int n) => n == 0 ? Entity.None : _m.Bodies[n - 1];
        public int Chunk(Entity e) => _m.Chunks.Alive(e) ? _m.Chunks.Get(e).Id : 0;
        public Entity Chunk(int id) => id == 0 ? Entity.None : _m.Chunks.ById(id);

        public void Body(StateSync s, ref Entity e, string label = "")
        {
            int n = s.Reading ? 0 : Body(e);
            s.I32(ref n, label);
            if (s.Reading) e = Body(n);
        }

        public void Chunk(StateSync s, ref Entity e, string label = "")
        {
            int n = s.Reading ? 0 : Chunk(e);
            s.I32(ref n, label);
            if (s.Reading) e = Chunk(n);
        }

        public void Bodies(StateSync s, ref EntitySet set, string label = "")
        {
            int n = s.Count(set.Count, label);
            if (s.Reading) set = default;
            for (int k = 0; k < n; k++)
            {
                Entity e = s.Reading ? default : set[k];
                Body(s, ref e, label);
                if (s.Reading) set.Add(e);
            }
        }

        public void Write(StateWriter w, in EntitySet s, string label)
        {
            w.I32(s.Count, label + "#");
            for (int k = 0; k < s.Count; k++) w.I32(Body(s[k]), label + k);
        }

        public void Read(StateReader r, ref EntitySet s)
        {
            s = default;
            int n = r.I32();
            for (int k = 0; k < n; k++) s.Add(Body(r.I32()));
        }

        public static void Write(StateWriter w, GrainEffect fx)
        {
            w.Bool(fx != null, "fx");
            if (fx == null) return;
            w.F64(fx.Damage, "fx.damage");
            w.F64(fx.ThrownMul, "fx.thrownMul");
            w.F64(fx.Push, "fx.push");
            w.F64(fx.Stun, "fx.stun");
            w.Bool(fx.Cool, "fx.cool");
            w.I32(fx.Statuses.Length, "fx.status#");
            foreach (StatusDose d in fx.Statuses)
            {
                w.U8((int)d.Status, "fx.status");
                w.F64(d.Seconds, "fx.sec");
            }
        }

        public static GrainEffect ReadEffect(StateReader r)
        {
            if (!r.Bool()) return null;
            var fx = new GrainEffect { Damage = r.F64(), ThrownMul = r.F64(), Push = r.F64(), Stun = r.F64(), Cool = r.Bool() };
            fx.Statuses = new StatusDose[r.I32()];
            for (int k = 0; k < fx.Statuses.Length; k++) fx.Statuses[k] = new StatusDose((Status)r.U8(), r.F64());
            return fx;
        }
    }

    /// <summary>Thứ tự các phần trong bản chụp. Phần trỏ tới nhân vật/khối phải đọc sau phần tạo ra chúng.</summary>
    public static class StateOrder
    {
        public const int Clock = 0, Cells = 10, Actors = 20, Chunks = 30, Force = 40, Grains = 50, Grips = 60, Hands = 70, Shots = 80,
            Rules = 90;
    }

    sealed class ClockSection : IStateSection
    {
        readonly MatterWorld _m;
        readonly SimClock _clock;

        public ClockSection(MatterWorld m, SimClock c)
        {
            _m = m;
            _clock = c;
        }

        public string Name => "clock";

        public void Write(StateWriter w)
        {
            CellGrid g = _m.Cells;
            w.I32(_clock.Frame, "frame");
            w.I32(_m.Random.State, "rng");
            w.Bool(g.Dirty, "dirty");
            w.Bool(g.Urgent, "urgent");
            w.Bool(g.LoadDirty, "loadDirty");
            w.I32(g.LastStructFrame, "lastStruct");
            w.I32(g.Overloaded, "overloaded");
            w.I32(_m.Chunks.NextId, "nextChunkId");
        }

        public void Read(StateReader r)
        {
            CellGrid g = _m.Cells;
            _clock.Frame = r.I32();
            _m.Random.State = r.I32();
            g.Dirty = r.Bool();
            g.Urgent = r.Bool();
            g.LoadDirty = r.Bool();
            g.LastStructFrame = r.I32();
            g.Overloaded = r.I32();
            _m.Chunks.NextId = r.I32();
        }
    }

    sealed class CellsSection : IStateSection
    {
        readonly CellGrid _g;
        public CellsSection(MatterWorld m) { _g = m.Cells; }
        public string Name => "cells";

        public void Write(StateWriter w)
        {
            w.Array1(_g.Mat);
            w.Array1(_g.Life);
            w.Array1(_g.Heat);
            w.Array1(_g.Upd);
            w.Array1(_g.Dyn);
            w.Array1(_g.Pocc);
            w.Array1(_g.Load);
            w.Array1(_g.Stress);
            w.Array1(_g.Fatigue);
            w.Array1(_g.Hang);
            w.Array1(_g.Grounded);
            w.Array1(_g.Awake);
        }

        public void Read(StateReader r)
        {
            r.Array1(_g.Mat);
            r.Array1(_g.Life);
            r.Array1(_g.Heat);
            r.Array1(_g.Upd);
            r.Array1(_g.Dyn);
            r.Array1(_g.Pocc);
            r.Array1(_g.Load);
            r.Array1(_g.Stress);
            r.Array1(_g.Fatigue);
            r.Array1(_g.Hang);
            r.Array1(_g.Grounded);
            r.Array1(_g.Awake);
            _g.OverTiles.Clear();
            _g.Reindex();
            _g.RepaintAll();
        }
    }

    sealed class ChunksSection : IStateSection
    {
        readonly MatterWorld _m;
        readonly StateRefs _refs;

        public ChunksSection(MatterWorld m, StateRefs refs)
        {
            _m = m;
            _refs = refs;
        }

        public string Name => "chunks";

        /// <summary>Nhiệt thường là số nguyên, ghi 4 byte; khối đang được nung dần thì lẻ: ghi −1 rồi tới số thực.</summary>
        static void WriteHot(StateWriter w, double v)
        {
            bool whole = v == (int)v;
            w.I32(whole ? (int)v : -1, "hot");
            if (!whole) w.F64(v, "hot.exact");
        }

        static double ReadHot(StateReader r)
        {
            int v = r.I32();
            return v >= 0 ? v : r.F64();
        }

        public void Write(StateWriter w)
        {
            ComponentPool<Chunk> pool = _m.Chunks.Pool;
            w.I32(pool.Count, "#");
            for (int n = 0; n < pool.Count; n++)
            {
                ref Chunk c = ref pool.Get(pool[n]);
                w.Enter("chunk" + n);
                w.I32(c.Id, "id");
                w.I32(c.N, "n");
                w.I32(c.Live, "live");
                w.I32(c.Ox, "ox");
                w.I32(c.Oy, "oy");
                w.F64(c.Vx, "vx");
                w.F64(c.Vy, "vy");
                w.F64(c.AccX, "accX");
                w.F64(c.AccY, "accY");
                WriteHot(w, c.Hot);
                w.I32(_refs.Body(c.HeldBy), "heldBy");
                w.I32(_refs.Body(c.Owner), "owner");
                w.Bool(c.NeedFaces, "needFaces");
                w.I32(c.X0, "x0");
                w.I32(c.X1, "x1");
                w.I32(c.Y0, "y0");
                w.I32(c.Y1, "y1");
                w.Bool(c.Dead, "dead");
                _refs.Write(w, c.Hit, "hit");
                _refs.Write(w, c.Crush, "crush");
                for (int k = 0; k < c.N; k++)
                {
                    w.I32(c.Xs[k], "xs");
                    w.I32(c.Ys[k], "ys");
                    w.U8(c.Mats[k], "ms");
                    w.U8(c.Heats[k], "hz");
                }
                w.I32(c.FaceCount, "faces#");
                for (int f = 0; f < c.FaceCount; f++)
                {
                    w.I32(c.Faces[f], "face");
                    w.I32(c.SegTop[c.Faces[f]], "segTop");
                }
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            int count = r.I32();
            for (int n = 0; n < count; n++)
            {
                var c = new Chunk
                {
                    Id = (ushort)r.I32(),
                    N = r.I32(),
                    Live = r.I32(),
                    Ox = r.I32(),
                    Oy = r.I32(),
                    Vx = r.F64(),
                    Vy = r.F64(),
                    AccX = r.F64(),
                    AccY = r.F64(),
                    Hot = ReadHot(r),
                    HeldBy = _refs.Body(r.I32()),
                    Owner = _refs.Body(r.I32()),
                    NeedFaces = r.Bool(),
                    X0 = r.I32(),
                    X1 = r.I32(),
                    Y0 = r.I32(),
                    Y1 = r.I32(),
                    Dead = r.Bool()
                };
                _refs.Read(r, ref c.Hit);
                _refs.Read(r, ref c.Crush);
                c.Xs = new short[c.N];
                c.Ys = new short[c.N];
                c.Mats = new byte[c.N];
                c.Heats = new byte[c.N];
                c.SegTop = new short[c.N];
                c.Faces = new int[c.N];
                for (int k = 0; k < c.N; k++)
                {
                    c.Xs[k] = (short)r.I32();
                    c.Ys[k] = (short)r.I32();
                    c.Mats[k] = r.U8();
                    c.Heats[k] = r.U8();
                }
                c.FaceCount = r.I32();
                for (int f = 0; f < c.FaceCount; f++)
                {
                    c.Faces[f] = r.I32();
                    c.SegTop[c.Faces[f]] = (short)r.I32();
                }
                _m.Chunks.Pool.Add(_m.World.Create(), c);
            }
            _m.Chunks.Reindex();
        }
    }

    sealed class ForceSection : IStateSection
    {
        readonly ForceField _f;
        public ForceSection(MatterWorld m) { _f = m.Force; }
        public string Name => "force";

        public void Write(StateWriter w)
        {
            w.I32(_f.Active.Count, "#");
            foreach (int k in _f.Active)
            {
                w.I32(k, "k");
                w.F32(_f.X[k], "fx");
                w.F32(_f.Y[k], "fy");
            }
        }

        public void Read(StateReader r)
        {
            _f.Clear();
            int n = r.I32();
            for (int q = 0; q < n; q++)
            {
                int k = r.I32();
                _f.X[k] = r.F32();
                _f.Y[k] = r.F32();
                _f.On[k] = true;
                _f.Active.Add(k);
            }
        }
    }

    sealed class GrainsSection : IStateSection
    {
        readonly MatterWorld _m;
        readonly StateRefs _refs;

        public GrainsSection(MatterWorld m, StateRefs refs)
        {
            _m = m;
            _refs = refs;
        }

        public string Name => "grains";

        public void Write(StateWriter w)
        {
            GrainBuffer b = _m.Grains;
            w.I32(b.Count, "#");
            for (int n = 0; n < b.Count; n++)
            {
                ref Grain g = ref b.Items[n];
                w.Enter("grain" + n);
                w.F64(g.X, "x");
                w.F64(g.Y, "y");
                w.F64(g.Vx, "vx");
                w.F64(g.Vy, "vy");
                w.U8(g.Mat, "m");
                w.I32(_refs.Body(g.Owner), "owner");
                w.Bool(g.Thrown, "thrown");
                StateRefs.Write(w, g.Effect);
                w.U8((int)g.Element, "el");
                w.I32(g.Heat, "heat");
                w.I32(g.Lance, "lance");
                w.I32(g.HitCooldown, "hitCd");
                int by = _refs.Body(g.SteeredBy);
                w.I32(by, "bendBy");
                if (by != 0)
                {
                    w.F64(g.Angle, "ang");
                    w.F64(g.Segment, "seg");
                    w.F64(g.Radius, "rad");
                    w.I32(g.SteerLife, "life");
                }
                w.Leave();
            }
        }

        public void Read(StateReader r)
        {
            GrainBuffer b = _m.Grains;
            b.Clear();
            int count = r.I32();
            for (int n = 0; n < count; n++)
            {
                var g = new Grain
                {
                    X = r.F64(),
                    Y = r.F64(),
                    Vx = r.F64(),
                    Vy = r.F64(),
                    Mat = r.U8(),
                    Owner = _refs.Body(r.I32()),
                    Thrown = r.Bool(),
                    Effect = StateRefs.ReadEffect(r),
                    Element = (Element)r.U8(),
                    Heat = r.I32(),
                    Lance = r.I32(),
                    HitCooldown = r.I32(),
                    SteeredBy = _refs.Body(r.I32()),
                    SteerLife = -1
                };
                if (!g.SteeredBy.IsNone)
                {
                    g.Angle = r.F64();
                    g.Segment = r.F64();
                    g.Radius = r.F64();
                    g.SteerLife = r.I32();
                }
                b.Add(g);
            }
        }
    }
}

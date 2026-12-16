using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Modes
{
    /// <summary>Một nét cọ: kéo công cụ từ (X0, Y0) tới (X1, Y1).</summary>
    public struct BrushStroke
    {
        public SandboxTool Tool;
        public int X0, Y0, X1, Y1, Brush;
    }

    /// <summary>
    /// SANDBOX — rót vật chất, nung, xoá, thả khối nặng, đặt bia, để thử vật lý bằng tay. Nét cọ xếp hàng và chạy ở đầu khung như
    /// mọi lệnh khác; đang tạm dừng thì gọi <see cref="Apply"/> để tô ngay.
    /// </summary>
    public sealed class Sandbox
    {
        readonly Match _match;
        readonly ElementsWorld _e;
        readonly MatterWorld _m;
        readonly CellGrid _g;
        readonly MaterialTable _t;
        readonly List<BrushStroke> _queue = new List<BrushStroke>();
        Entity _dummy;

        internal Sandbox(Match match, ElementsWorld e)
        {
            _match = match;
            _e = e;
            _m = e.Matter;
            _g = _m.Cells;
            _t = _m.Table;
        }

        public SandboxTool[] Tools => _e.Model.Modes.Tools;
        public SandboxTool Eraser => Array.Find(Tools, t => t.Kind == SandboxToolKind.Erase);
        /// <summary>Bia tập đang đặt trên sân (None nếu chưa có).</summary>
        public Entity Dummy => _e.World.IsAlive(_dummy) ? _dummy : Entity.None;

        internal void Forget()
        {
            _dummy = Entity.None;
            _queue.Clear();
        }

        internal void Restore(Entity dummy) => _dummy = dummy;

        public enum Switch { Gravity, Heat, Structure }

        /// <summary>Bật/tắt một phần vật lý để xem riêng từng thứ. Ván mới thì bật lại cả ba.</summary>
        public void Flip(Switch w)
        {
            MatterSwitches s = _m.Switches;
            if (w == Switch.Gravity) s.Gravity = !s.Gravity;
            else if (w == Switch.Heat) s.Heat = !s.Heat;
            else s.Structure = !s.Structure;
            if (!s.Structure)
            {
                Array.Clear(_g.Stress, 0, N);
                Array.Clear(_g.Fatigue, 0, N);
            }
            _g.Finish();
        }

        public void Queue(in BrushStroke s) => _queue.Add(s);

        public void Apply()
        {
            foreach (BrushStroke s in _queue) Run(s);
            _queue.Clear();
        }

        void Run(in BrushStroke s)
        {
            if (s.Tool.Kind == SandboxToolKind.Weight)
            {
                Weight(s.Tool, s.X1, s.Y1, s.Brush);
                return;
            }
            if (s.Tool.Kind == SandboxToolKind.Dummy)
            {
                PlaceDummy(s.X1, s.Y1);
                return;
            }
            int d = Math.Max(Math.Abs(s.X1 - s.X0), Math.Abs(s.Y1 - s.Y0));
            int n = Math.Max(1, DMath.Ceil(d / DMath.Max(1, s.Brush / 2.0)));
            for (int k = 1; k <= n; k++)
                Dab(s.Tool, DMath.Round(s.X0 + (double)(s.X1 - s.X0) * k / n), DMath.Round(s.Y0 + (double)(s.Y1 - s.Y0) * k / n), s.Brush);
        }

        void Dab(SandboxTool tool, int cx, int cy, int r)
        {
            byte m = tool.Material;
            bool loose = tool.Kind == SandboxToolKind.Pour && _t.Kind[m] >= (byte)MaterialKind.Powder;
            for (int y = Math.Max(1, cy - r); y <= Math.Min(GH - 2, cy + r); y++)
                for (int x = Math.Max(4, cx - r); x <= Math.Min(GW - 5, cx + r); x++)
                {
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                    int i = y * GW + x;
                    byte o = _g.Mat[i];
                    if (o == Mat.Bed || _g.Dyn[i] != 0) continue;
                    if (tool.Kind == SandboxToolKind.Erase)
                    {
                        if (o != 0) _g.Set(i, 0);
                    }
                    else if (tool.Kind == SandboxToolKind.Heat)
                    {
                        if (o != 0)
                        {
                            _g.SetHeat(i, Math.Min(255, _g.Heat[i] + 24));
                            _g.Repaint[TileOf(i)] = 1;
                        }
                    }
                    else if (loose)                                     // rót: thưa, chỉ vào chỗ trống
                    {
                        if (_m.Random.Next() > .35 || !(o == 0 || _t.Kind[o] == (byte)MaterialKind.Gas)) continue;
                        _g.Set(i, m, m == Mat.Fire ? 80 + (int)(_m.Random.Next() * 40) : 0);
                        int src = _t.HeatSource[m];
                        if (src != 0) _g.Heat[i] = (byte)src;
                    }
                    else if (o == 0 || _t.Kind[o] >= (byte)MaterialKind.Liquid) _g.Set(i, m);
                }
        }

        /// <summary>Cỡ khối tải theo cỡ cọ.</summary>
        public static void WeightSize(int brush, out int w, out int h)
        {
            w = Math.Max(6, brush * 2);
            h = Math.Max(4, DMath.Round(brush * 1.2));
        }

        void Weight(SandboxTool tool, int cx, int cy, int brush)
        {
            WeightSize(brush, out int w, out int h);
            int x0 = Math.Max(4, cx - w / 2);
            int y0 = Math.Max(1, cy - h / 2);
            for (int y = y0; y < Math.Min(GH - 2, y0 + h); y++) for (int x = x0; x < Math.Min(GW - 4, x0 + w); x++)
                {
                    int i = y * GW + x;
                    byte o = _g.Mat[i];
                    if (_g.Dyn[i] == 0 && o != Mat.Bed && (o == 0 || _t.Kind[o] >= (byte)MaterialKind.Liquid)) _g.Set(i, tool.Material);
                }
        }

        void PlaceDummy(int x, int y)
        {
            if (Dummy.IsNone) _dummy = _match.Place(_e.Model.Character("bia"), 0, -1, 1, 0, "", 0xe9eaf4, immortal: true);
            ref Body b = ref _e.Actors.Bodies.Get(_dummy);
            int top = _g.SurfaceBelow(x, y - 10);
            b.X = DMath.Clamp(x - b.W / 2, 5, GW - 5 - b.W);
            b.Y = Math.Min(top, GH - 20) - b.H;
            b.Vx = b.Vy = 0;
            for (int n = 0; n < 60 && _m.Blocked(b, b.X, b.Y); n++) b.Y -= 1;
        }

        /// <summary>Chụp cảnh đang có để đấu trên đó (chọn sân <see cref="Match.CustomArena"/>).</summary>
        public void UseAsArena()
        {
            var s = new SceneShot { Mat = (byte[])_g.Mat.Clone(), Heat = (byte[])_g.Heat.Clone(), Life = (byte[])_g.Life.Clone() };
            ComponentPool<Chunk> all = _m.Chunks.Pool;
            for (int n = 0; n < all.Count; n++)
            {
                ref Chunk c = ref all.Get(all[n]);
                if (c.Dead) continue;
                for (int k = 0; k < c.N; k++)
                {
                    int x = c.Xs[k] + c.Ox, y = c.Ys[k] + c.Oy;
                    if (c.Mats[k] == 0 || !Inside(x, y)) continue;
                    int i = y * GW + x;
                    if (s.Mat[i] == 0 || s.Mat[i] == Mat.Vine || _t.Kind[s.Mat[i]] >= (byte)MaterialKind.Liquid)
                    {
                        s.Mat[i] = c.Mats[k];
                        s.Heat[i] = c.Heats[k];
                    }
                }
            }
            _match.Custom = s;
            _match.Setup.Arena = Match.CustomArena;
        }
    }
}

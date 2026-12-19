using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Battle.Ecs;
using Battle.Matter;
using Battle.Modules;
using Battle.State;

namespace Battle.Tests
{
    /// <summary>
    /// Vết vàng: bản ghi từng khung do engine JS gốc sinh ra (tools/golden/trace.js). Mỗi khung gồm: sửa trạng thái từ ngoài
    /// (sự kiện của bài test), ý định và lệnh của người chơi, rồi mã băm của từng phần trạng thái SAU khung đó.
    /// </summary>
    public sealed class GoldenTrace
    {
        public static readonly string[] Sections = { "clock", "actors", "chunks", "force", "grains", "grips", "hands", "shots" };

        public static readonly string[] Arrays = { "grid", "life", "heat", "upd", "dyn", "pocc", "load", "stress", "fatigue", "hang",
            "gnd", "awake" };

        public struct Intent
        {
            public int Actor, Move, Keys, Swap;
            public double Mx, My, R;
        }

        public struct Command
        {
            public int Actor, Op;
            public double X, Y;
        }

        /// <summary>Vết đánh boss: cách dựng trận, để engine C# tự dựng lại từ đầu thay vì chép trạng thái của bản JS.</summary>
        public sealed class BossSetup
        {
            public string Boss, Difficulty, Hero;
            public int Seed;
            /// <summary>Người lái boss · nhân vật do bot cầm · nhân vật không gục.</summary>
            public bool Pilot, Bot, Immortal;
            public uint[] StartHash;
        }

        /// <summary>Lệnh thử nghiệm lên boss: 0 ép máu, 1 chặt một chân, 2 chặt cho rơi, 3 mọc lại hết, 4 ra đòn.</summary>
        public struct BossOp
        {
            public int Op;
            public double Value;
        }

        public sealed class PilotIntent
        {
            public double DirX, DirY, AimX, AimY, Radius;
            public int Buttons;
        }

        public sealed class Frame
        {
            public byte[][] Objects;
            public (int array, int[] at, double[] value)[] Cells;
            public Intent[] Intents;
            public Command[] Commands;
            public BossOp[] Ops = Array.Empty<BossOp>();
            public PilotIntent Pilot;
            /// <summary>Mã băm sau khung: 8 phần trạng thái, 12 mảng lưới (và phần boss). Vết boss gọn chỉ có một số gộp tất cả.</summary>
            public uint[] Hash;
        }

        public string Name;
        public Frame[] Frames;
        /// <summary>Chỉ có ở vết đánh boss.</summary>
        public BossSetup Boss;

        static uint[] ReadHashes(StateReader r, int n)
        {
            var h = new uint[n];
            for (int k = 0; k < n; k++) h[k] = (uint)r.I32();
            return h;
        }

        public static GoldenTrace Load(Stream gz)
        {
            byte[] raw;
            using (var z = new GZipStream(gz, CompressionMode.Decompress)) using (var ms = new MemoryStream())
            {
                z.CopyTo(ms);
                raw = ms.ToArray();
            }
            var r = new StateReader(raw);
            var magic = new string(new[] { (char)r.U8(), (char)r.U8(), (char)r.U8(), (char)r.U8() });
            if (magic != "BGT1" && magic != "BGB1") throw new InvalidDataException("không phải vết BGT1 hay BGB1");
            var t = new GoldenTrace { Name = r.Str() };
            t.Frames = new Frame[r.I32()];
            int hashes = 20;
            if (magic == "BGB1")
            {
                t.Boss = new BossSetup { Boss = r.Str(), Difficulty = r.Str(), Hero = r.Str(), Seed = r.I32() };
                int how = r.U8();
                t.Boss.Pilot = (how & 1) != 0;
                t.Boss.Bot = (how & 2) != 0;
                t.Boss.Immortal = (how & 4) != 0;
                hashes = (how & 8) != 0 ? 21 : 1;
                t.Boss.StartHash = ReadHashes(r, hashes);
            }
            for (int f = 0; f < t.Frames.Length; f++)
            {
                Frame F = t.Frames[f] = new Frame();
                int flags = r.U8();
                if ((flags & 1) != 0)
                {
                    F.Objects = new byte[8][];
                    for (int k = 0; k < 8; k++)
                    {
                        F.Objects[k] = new byte[r.I32()];
                        for (int b = 0; b < F.Objects[k].Length; b++) F.Objects[k][b] = r.U8();
                    }
                }
                if ((flags & 2) != 0)
                {
                    F.Cells = new (int, int[], double[])[r.U8()];
                    for (int k = 0; k < F.Cells.Length; k++)
                    {
                        int a = r.U8(), n = r.I32();
                        var at = new int[n];
                        var v = new double[n];
                        for (int q = 0; q < n; q++)
                        {
                            at[q] = r.I32();
                            v[q] = a == 4 ? r.U8() | r.U8() << 8 : a == 6 || a == 8 || a == 9 ? r.F32() : r.U8();
                        }
                        F.Cells[k] = (a, at, v);
                    }
                }
                F.Intents = new Intent[r.U8()];
                for (int k = 0; k < F.Intents.Length; k++)
                    F.Intents[k] = new Intent
                    {
                        Actor = r.U8(),
                        Move = r.U8(),
                        Mx = r.F64(),
                        My = r.F64(),
                        R = r.F64(),
                        Keys = r.U8(),
                        Swap = r.U8()
                    };
                F.Commands = Array.Empty<Command>();
                if ((flags & 4) != 0)
                {
                    F.Commands = new Command[r.U8()];
                    for (int k = 0; k < F.Commands.Length; k++)
                        F.Commands[k] = new Command { Actor = r.U8(), Op = r.U8(), X = r.F64(), Y = r.F64() };
                }
                if (t.Boss != null)
                {
                    F.Ops = new BossOp[r.U8()];
                    for (int k = 0; k < F.Ops.Length; k++) F.Ops[k] = new BossOp { Op = r.U8(), Value = r.F64() };
                    if (r.Bool())
                        F.Pilot = new PilotIntent
                        {
                            DirX = r.F64(),
                            DirY = r.F64(),
                            AimX = r.F64(),
                            AimY = r.F64(),
                            Radius = r.F64(),
                            Buttons = r.U8()
                        };
                }
                F.Hash = ReadHashes(r, hashes);
            }
            return t;
        }
    }

    /// <summary>Phát lại một vết trên engine C# và so mã băm từng phần sau mỗi khung.</summary>
    public sealed class GoldenReplay
    {
        public readonly Engine Engine;
        readonly MatterWorld _m;
        readonly Dictionary<string, IStateSection> _sections = new Dictionary<string, IStateSection>();
        readonly StateWriter _w = new StateWriter();
        public Action<GoldenTrace.Frame> Input = _ => { };
        public Action<int> OnStart;
        /// <summary>Những phần trạng thái ngoài 20 phần chung, đứng sau chúng trong danh sách mã băm (boss, cơ thể…).</summary>
        public readonly List<(string name, Action<StateWriter> write)> Extra = new List<(string, Action<StateWriter>)>();

        public GoldenReplay(Engine e)
        {
            Engine = e;
            _m = e.World.Resource<MatterWorld>();
            foreach (IStateSection s in e.Sections) _sections[s.Name] = s;
        }

        static void Patch<T>(T[] a, int[] at, double[] v, Func<double, T> cast)
        {
            for (int k = 0; k < at.Length; k++) a[at[k]] = cast(v[k]);
        }

        void PatchCells(GoldenTrace.Frame f)
        {
            CellGrid g = _m.Cells;
            foreach ((int a, int[] at, double[] v) in f.Cells)
                switch (a)
                {
                    case 0: Patch(g.Mat, at, v, x => (byte)x); break;
                    case 1: Patch(g.Life, at, v, x => (byte)x); break;
                    case 2: Patch(g.Heat, at, v, x => (byte)x); break;
                    case 3: Patch(g.Upd, at, v, x => (byte)x); break;
                    case 4: Patch(g.Dyn, at, v, x => (ushort)x); break;
                    case 5: Patch(g.Pocc, at, v, x => (byte)x); break;
                    case 6: Patch(g.Load, at, v, x => (float)x); break;
                    case 7: Patch(g.Stress, at, v, x => (byte)x); break;
                    case 8: Patch(g.Fatigue, at, v, x => (float)x); break;
                    case 9: Patch(g.Hang, at, v, x => (float)x); break;
                    case 10: Patch(g.Grounded, at, v, x => (byte)x); break;
                    case 11: Patch(g.Awake, at, v, x => (byte)x); break;
                }
            _w.Clear();
            _sections["cells"].Write(_w);
            _sections["cells"].Read(new StateReader(_w.ToArray()));     // dựng lại chỉ mục nền móng
        }

        /// <summary>Áp những gì bài test JS đã sửa từ bên ngoài trước khung này (khung đầu: toàn bộ trạng thái ban đầu).</summary>
        public void Restore(GoldenTrace.Frame f)
        {
            if (f.Objects != null)
            {
                Engine.World.Clear();
                for (int k = 0; k < 8; k++)
                    if (_sections.TryGetValue(GoldenTrace.Sections[k], out IStateSection s)) s.Read(new StateReader(f.Objects[k]));
            }
            if (f.Cells != null) PatchCells(f);
        }

        public sealed class Result
        {
            public string Name, Detail = "";
            public int Frames, FailFrame = -1;
            public List<string> Bad = new List<string>();
            public bool Ok => FailFrame < 0;
        }

        public Result Run(GoldenTrace t, HashSet<string> skip = null, Action<int> onFrame = null)
        {
            var res = new Result { Name = t.Name, Frames = t.Frames.Length };
            for (int f = 0; f < t.Frames.Length; f++)
            {
                GoldenTrace.Frame F = t.Frames[f];
                OnStart?.Invoke(f);
                Restore(F);
                Input(F);
                Engine.Tick();
                Engine.World.ClearEvents();
                onFrame?.Invoke(f);
                Compare(F.Hash, res.Bad, skip);
                if (res.Bad.Count > 0)
                {
                    res.FailFrame = f;
                    return res;
                }
            }
            return res;
        }

        uint[] Hashes()
        {
            CellGrid g = _m.Cells;
            var h = new List<uint>();
            foreach (string n in GoldenTrace.Sections)
            {
                _w.Clear();
                if (_sections.TryGetValue(n, out IStateSection s)) s.Write(_w);
                h.Add(_w.Hash());
            }
            h.AddRange(new[] { StateWriter.HashArray(g.Mat), StateWriter.HashArray(g.Life), StateWriter.HashArray(g.Heat),
                StateWriter.HashArray(g.Upd), StateWriter.HashArray(g.Dyn), StateWriter.HashArray(g.Pocc), StateWriter.HashArray(g.Load),
                StateWriter.HashArray(g.Stress), StateWriter.HashArray(g.Fatigue), StateWriter.HashArray(g.Hang),
                StateWriter.HashArray(g.Grounded), StateWriter.HashArray(g.Awake) });
            foreach ((string name, Action<StateWriter> write) in Extra)
            {
                _w.Clear();
                write(_w);
                h.Add(_w.Hash());
            }
            return h.ToArray();
        }

        string[] DumpCells(int array)
        {
            CellGrid g = _m.Cells;
            var all = new Array[] { g.Mat, g.Life, g.Heat, g.Upd, g.Dyn, g.Pocc, g.Load, g.Stress, g.Fatigue, g.Hang, g.Grounded, g.Awake };
            Array a = all[array];
            int w = a.Length == GridSpec.N ? GridSpec.GW : 1;
            var lines = new List<string>();
            for (int i = 0; i < a.Length; i++)
            {
                double v = Convert.ToDouble(a.GetValue(i));
                if (v != 0)
                    lines.Add((w > 1 ? i % w + "," + i / w : i.ToString()) + "="
                        + v.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
            return lines.ToArray();
        }

        string NameOf(int k) => k < 8 ? GoldenTrace.Sections[k] : k < 20 ? GoldenTrace.Arrays[k - 8] : Extra[k - 20].name;

        /// <summary>So mã băm; ghi tên những phần lệch vào <paramref name="bad"/>.</summary>
        public void Compare(uint[] want, List<string> bad, HashSet<string> skip = null)
        {
            uint[] h = Hashes();
            if (want.Length == 1)                                       // vết gọn: một số gộp tất cả, không biết lệch ở đâu
            {
                uint all = 2166136261;
                foreach (uint v in h) all = (all ^ v) * 16777619;
                if (all != want[0]) bad.Add("(ghi lại vết với DETAIL=1 để biết phần nào)");
                return;
            }
            for (int k = 0; k < want.Length; k++)
                if (h[k] != want[k] && (skip == null || !skip.Contains(NameOf(k))) && (k >= 8 || _sections.ContainsKey(NameOf(k))))
                    bad.Add(NameOf(k));
        }

        /// <summary>Trạng thái dạng chữ của một phần (mảng lưới: mỗi ô khác 0 một dòng), để so với file cùng tên của bản JS.</summary>
        public string[] Dump(string section)
        {
            int array = Array.IndexOf(GoldenTrace.Arrays, section);
            if (array >= 0) return DumpCells(array);
            var w = new StateWriter { Log = new List<string>() };
            int extra = Extra.FindIndex(x => x.name == section);
            if (extra >= 0) Extra[extra].write(w); else _sections[section].Write(w);
            return w.Log.ToArray();
        }
    }
}

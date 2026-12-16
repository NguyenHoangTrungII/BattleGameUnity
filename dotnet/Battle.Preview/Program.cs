using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Battle.Actors;
using Battle.Bosses;
using Battle.BossView;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;

/// <summary>
/// Xem trận đấu mà không cần Unity: chạy engine rồi ghi ảnh PNG (hoặc chuỗi khung RGBA + HUD dạng JSON để ghép phim).
///   dotnet run --project Battle.Preview -- duel 600 tran.png      đấu tay đôi, ảnh ở khung 600 (người chơi do kịch bản bấm)
///   dotnet run --project Battle.Preview -- bots 900 tran.png      bốn bot
///   dotnet run --project Battle.Preview -- boss 600 tran.png      đánh boss: --boss nhen-re-co-thu  --diff hard  --pilot 1 (lái boss)
///         --hp 0.5 (ép máu boss)  --move weave (cứ 90 khung ra đòn này một lần)  --immortal 1 (người chơi không gục)
///   thêm: --arena elem|arena|lab|bossCave  --me thach  --foe viem|lam|thach|phong|diep|bot3|dummy  --layer 0..4  --seed 7
///   nhiều ảnh: --every 12 ghi thêm ảnh tran.1.png, tran.2.png… mỗi 12 khung trong --last 60 khung cuối
///   ghép phim: --frames phim.rgba (960×512, 4 byte mỗi điểm) --hud phim.jsonl (mỗi dòng là danh sách hộp và chữ của một khung)
/// </summary>
static class Program
{
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string p = "") => Path.GetDirectoryName(p);

    static int Main(string[] a)
    {
        if (a.Length < 3)
        {
            Console.WriteLine("Battle.Preview <duel|bots|sandbox|boss> <khung> <ảnh.png> [--arena x] [--me x] [--foe x] [--layer n] [--seed n]"
                + " [--frames f.rgba --hud f.jsonl]");
            return 1;
        }
        var opt = new Dictionary<string, string>();
        for (int k = 3; k + 1 < a.Length; k += 2) opt[a[k].TrimStart('-')] = a[k + 1];
        string Opt(string k, string d) => opt.TryGetValue(k, out string v) ? v : d;
        string Content(string package) => Path.GetFullPath(Path.Combine(Here(), "../../Packages", package, "Resources/Battle"));
        Engine e = FullGame.Create(new DirectoryContentSource(Content("com.battlegame.model"), Content("com.battlegame.boss")));
        var bosses = e.World.Resource<BossWorld>();
        var match = e.World.Resource<Match>();
        var el = e.World.Resource<ElementsWorld>();
        e.World.Resource<MatterWorld>().Random.State = int.Parse(Opt("seed", "7"));
        BattleView view = BossOverlay.CreateView(e);
        view.PointerInside = true;
        view.Layer = (ViewLayer)int.Parse(Opt("layer", "0"));
        if (opt.ContainsKey("advances")) view.Hud.Meter = new TableMeter(opt["advances"]);
        var loop = new GameLoop(e, view);
        MatchSetup s = match.Setup;
        s.Mode = a[0] == "bots" ? MatchMode.BotArena : a[0] == "sandbox" ? MatchMode.Sandbox
            : a[0] == "boss" ? MatchMode.Boss : MatchMode.Duel;
        s.Boss = Opt("boss", "");
        s.Difficulty = Opt("diff", "normal");
        s.PilotBoss = opt.ContainsKey("pilot");
        s.Player = Opt("me", s.Player);
        string foe = Opt("foe", "viem");
        s.Foe = foe == "bot3" ? DuelFoe.ThreeBots : foe == "dummy" ? DuelFoe.Dummy : DuelFoe.Bot;
        if (s.Foe == DuelFoe.Bot) s.Bot = foe;
        s.Arena = s.BotArena = Opt("arena", a[0] == "bots" ? "arena" : "elem");
        s.Scene = Opt("arena", "range");
        match.Start();
        Entity boss = bosses.Bosses.Count > 0 ? bosses.Bosses[0] : Entity.None;
        var actors = e.World.Resource<ActorWorld>();
        if (opt.ContainsKey("immortal")) actors.Vitals.Get(e.World.Resource<StateRefs>().Body(1)).Immortal = true;
        if (opt.ContainsKey("hp")) actors.Vitals.Get(boss).Hp *= double.Parse(opt["hp"], CultureInfo.InvariantCulture);
        MoveDef show = opt.ContainsKey("move") ? bosses.Of(boss).Def.Move(opt["move"]) : null;
        int every = int.Parse(Opt("every", "0")), last = int.Parse(Opt("last", "60"));
        var pilot = new Pilot(el, match, view);
        loop.BeforeTick += pilot.Drive;
        int frames = int.Parse(a[1]);
        using FileStream raw = opt.ContainsKey("frames") ? File.Create(opt["frames"]) : null;
        using StreamWriter hud = opt.ContainsKey("hud") ? new StreamWriter(opt["hud"]) : null;
        var buffer = new byte[view.Canvas.Pixels.Length * 4];
        for (int f = 0; f < frames; f++)
        {
            if (show != null && f % 90 == 60 && bosses.Of(boss).Move?.Def != show) bosses.Trigger(boss, show);
            if (view.Fx.HitStop > 0) view.Fx.Freeze(Engine.TickSeconds); else loop.Step();
            bool extra = every > 0 && f >= frames - last && (frames - 1 - f) % every == 0;
            if (extra)
            {
                view.Draw();
                string path = Path.ChangeExtension(a[2], "." + (last - (frames - 1 - f)) / every + ".png");
                Png(path, view.Canvas);
                File.WriteAllText(Path.ChangeExtension(path, ".hud.json"), HudJson(view.Hud));
            }
            if (raw == null && f < frames - 1)
            {
                if (frames - f < 120) view.Draw();                      // vài thứ chỉ để nhìn (đàn trùng) tiến một nhịp mỗi lần vẽ
                continue;
            }
            view.Draw();
            if (raw != null)
            {
                Buffer.BlockCopy(view.Canvas.Pixels, 0, buffer, 0, buffer.Length);
                raw.Write(buffer, 0, buffer.Length);
                hud?.WriteLine(HudJson(view.Hud));
            }
        }
        Png(a[2], view.Canvas);
        hud?.Flush();
        if (hud == null) File.WriteAllText(Path.ChangeExtension(a[2], ".hud.json"), HudJson(view.Hud));
        Console.WriteLine($"{frames} khung · {view.SimulationMs:F2} ms/khung · {match.Banner}");
        return 0;
    }

    /// <summary>Người chơi do kịch bản điều khiển: rê chuột tới đối thủ, giữ rồi vẩy, thỉnh thoảng F, Shift, nhảy.</summary>
    sealed class Pilot
    {
        readonly ElementsWorld _e;
        readonly Match _m;
        readonly BattleView _v;
        readonly Random _r = new Random(5);
        double _x = 200, _y = 190, _tx = 200, _ty = 190;
        int _aim, _hold, _walk, _dir;
        HandButton _button;
        bool _down;

        public Pilot(ElementsWorld e, Match m, BattleView v)
        {
            _e = e;
            _m = m;
            _v = v;
        }

        public void Drive()
        {
            Entity p = _m.Player;
            if (p.IsNone || !_e.Inputs.Has(p) || !_e.Actors.IsAlive(p)) return;
            Entity foe = _e.Actors.Brains.Get(p).Opponent;
            Body b = _e.Actors.Bodies.Get(p);
            HandCommands cmd = _e.World.Resource<HandCommands>();
            if (!_e.Actors.IsAlive(foe)) foe = _e.Actors.PickTarget(p);
            if (--_aim <= 0)
            {
                Body o = foe.IsNone ? b : _e.Actors.Bodies.Get(foe);
                bool ground = _r.NextDouble() < .45;
                _tx = ground ? b.Cx + (_r.NextDouble() - .5) * 110 : o.Cx + (_r.NextDouble() - .5) * 18;
                _ty = ground ? b.Y + 20 + _r.NextDouble() * 6 : o.Cy - 6 + (_r.NextDouble() - .5) * 14;
                _aim = 14 + _r.Next(26);
            }
            _x += (_tx - _x) * .16;
            _y += (_ty - _y) * .16;
            if (--_walk <= 0)
            {
                _walk = 20 + _r.Next(50);
                _dir = _r.Next(4) - 1;
            }
            if (_down)
            {
                if (--_hold <= 0)
                {
                    _down = false;
                    cmd.Add(p, _button, false, _x, _y);
                    _hold = 10 + _r.Next(16);
                }
            }
            else if (--_hold <= 0)
            {
                _down = true;
                _button = _r.NextDouble() < .7 ? HandButton.Primary : HandButton.Secondary;
                cmd.Add(p, _button, true, _x, _y);
                _hold = 24 + _r.Next(50);
            }
            _e.Inputs.Get(p) = new PlayerInput
            {
                PointerX = _x,
                PointerY = _y,
                Radius = 12,
                Left = _dir < 0,
                Right = _dir == 1,
                Jump = _r.NextDouble() < .012,
                Melee = _r.NextDouble() < .03,
                Mobility = _r.NextDouble() < .01,
                SwapTo = -1,
                FastMana = true
            };
            _v.PointerX = _x;
            _v.PointerY = _y;
        }
    }

    sealed class TableMeter : ITextMeter
    {
        readonly Dictionary<string, double> _w = new Dictionary<string, double>();

        public TableMeter(string file)
        {
            foreach (string line in File.ReadAllLines(file))
            {
                string[] c = line.Split('\t');
                if (c.Length == 3) _w[c[0] + c[1]] = double.Parse(c[2], CultureInfo.InvariantCulture);
            }
        }

        public double Width(string text, HudFont font, double size)
        {
            double w = 0;
            foreach (char c in text) w += _w.TryGetValue((int)font + "" + (int)c, out double v) ? v : .5;
            return w * size;
        }
    }

    static string HudJson(Hud h)
    {
        var s = new StringBuilder("{\"rects\":[");
        string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        for (int k = 0; k < h.Rects.Count; k++)
        {
            HudRect r = h.Rects[k];
            s.Append(k > 0 ? "," : "").Append($"[{N(r.X)},{N(r.Y)},{N(r.W)},{N(r.H)},{r.Rgb},{N(r.Alpha)}]");
        }
        s.Append("],\"texts\":[");
        for (int k = 0; k < h.Texts.Count; k++)
        {
            HudText t = h.Texts[k];
            string text = t.Text.Replace("\\", "\\\\").Replace("\"", "\\\"");
            s.Append(k > 0 ? "," : "");
            s.Append($"[{N(t.X)},{N(t.Y)},\"{text}\",{N(t.Size)},{t.Rgb},{(int)t.Font},{t.Align},{N(t.Alpha)},{(t.Middle ? 1 : 0)}]");
        }
        return s.Append("]}").ToString();
    }

    static void Png(string file, Canvas c)
    {
        using FileStream f = File.Create(file);
        f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] Be(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        uint Crc(byte[] d)
        {
            uint r = 0xFFFFFFFF;
            foreach (byte b in d)
            {
                r ^= b;
                for (int k = 0; k < 8; k++) r = (r & 1) != 0 ? r >> 1 ^ 0xEDB88320 : r >> 1;
            }
            return ~r;
        }
        void Part(string type, byte[] data)
        {
            var body = new byte[data.Length + 4];
            Encoding.ASCII.GetBytes(type).CopyTo(body, 0);
            data.CopyTo(body, 4);
            f.Write(Be((uint)data.Length));
            f.Write(body);
            f.Write(Be(Crc(body)));
        }
        var head = new byte[13];
        Be((uint)c.W).CopyTo(head, 0);
        Be((uint)c.H).CopyTo(head, 4);
        head[8] = 8;
        head[9] = 6;
        Part("IHDR", head);
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
        {
            var row = new byte[c.W * 4 + 1];
            for (int y = 0; y < c.H; y++)
            {
                Buffer.BlockCopy(c.Pixels, y * c.W * 4, row, 1, c.W * 4);
                z.Write(row);
            }
        }
        Part("IDAT", ms.ToArray());
        Part("IEND", Array.Empty<byte>());
    }
}

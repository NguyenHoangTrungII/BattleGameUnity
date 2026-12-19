using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Battle.Actors;
using Battle.Anatomy;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Game;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;
using Battle.Weapons;
using Battle.Wield;

/// <summary>
/// Xem trận đấu mà không cần Unity: chạy engine rồi ghi ảnh PNG (hoặc chuỗi khung RGBA + HUD dạng JSON để ghép phim).
///   dotnet run --project Battle.Preview -- duel 600 tran.png      đấu tay đôi, ảnh ở khung 600 (người chơi do kịch bản bấm)
///   dotnet run --project Battle.Preview -- bots 900 tran.png      bốn bot
///   dotnet run --project Battle.Preview -- boss 600 tran.png      đánh boss: --boss nhen-re-co-thu  --diff hard  --pilot 1 (lái boss)
///         --hp 0.5 (ép máu boss)  --move weave (cứ 90 khung ra đòn này một lần)  --immortal 1 (người chơi không gục)
/// cơ thể: --body 0 (võ sĩ hộp như trước)  --act walk|run|punch|kick|climb|grab|cast|crouch|lie (người chơi làm gì bằng cơ thể,
/// mặc định: đổi luân phiên)
///         --cut arm|leg|head (chém đứt một phần của đối thủ ở khung 60)  --x 200 (chỗ người chơi đứng)
/// vũ khí: --weapon kiem_sat (nằm cạnh người chơi)  --act swing|thrust|hurl (nhặt rồi vung, đâm, ném)  --field 1 (bày đủ mọi món ra sân)
///         --supply 4 (rải sẵn đầu ván)
///   thêm: --arena elem|arena|lab|bossCave  --me thach  --foe viem|lam|thach|phong|diep|bot3|dummy  --layer 0..4  --seed 7
///   --close 3: chỉ lấy khoảng 80 × 64 ô quanh người chơi, phóng to thêm 3 lần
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
        Engine e = FullGame.Create(new DirectoryContentSource(Content("com.battlegame.model"), Content("com.battlegame.boss"),
            Content("com.battlegame.anatomy"), Content("com.battlegame.embody"), Content("com.battlegame.weapons")));
        var embody = e.World.Resource<EmbodyWorld>();
        if (Opt("body", "1") == "0") embody.Mode = AttachMode.Nobody;
        var bosses = e.World.Resource<BossWorld>();
        var match = e.World.Resource<Match>();
        var el = e.World.Resource<ElementsWorld>();
        e.World.Resource<MatterWorld>().Random.State = int.Parse(Opt("seed", "7"));
        BattleView view = FullGame.CreateView(e);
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
        var arms = e.World.Resource<WieldWorld>();
        arms.Supply = int.Parse(Opt("supply", "0"));
        match.Start();
        Entity boss = bosses.Bosses.Count > 0 ? bosses.Bosses[0] : Entity.None;
        var actors = e.World.Resource<ActorWorld>();
        if (opt.ContainsKey("immortal")) actors.Vitals.Get(e.World.Resource<StateRefs>().Body(1)).Immortal = true;
        if (opt.ContainsKey("hp")) actors.Vitals.Get(boss).Hp *= double.Parse(opt["hp"], CultureInfo.InvariantCulture);
        MoveDef show = opt.ContainsKey("move") ? bosses.Of(boss).Def.Move(opt["move"]) : null;
        int every = int.Parse(Opt("every", "0"));
        int last = int.Parse(Opt("last", "60"));
        if (opt.ContainsKey("x") && !match.Player.IsNone)
        {
            actors.Bodies.Get(match.Player).X = double.Parse(opt["x"], CultureInfo.InvariantCulture);
            match.StandOnGround(match.Player);
        }
        WeaponCatalog forge = arms.Weapons.Catalog;
        if (opt.ContainsKey("weapon")) arms.LayAt(forge.Recipe(opt["weapon"]), actors.Bodies.Get(match.Player).Cx + 6, 120);
        for (int k = 0; opt.ContainsKey("field") && k < forge.Recipes.Length; k++) arms.LayAt(forge.Recipes[k], 60 + k * 32, 120);
        var pilot = new Pilot(el, match, view);
        var limbs = new BodyPilot(embody, arms, match, view, Opt("act", ""));
        loop.BeforeTick += () => {
            if (embody.Mode == AttachMode.Nobody) pilot.Drive(); else limbs.Drive();
        };
        int frames = int.Parse(a[1]);
        using FileStream raw = opt.ContainsKey("frames") ? File.Create(opt["frames"]) : null;
        using StreamWriter hud = opt.ContainsKey("hud") ? new StreamWriter(opt["hud"]) : null;
        var buffer = new byte[view.Canvas.Pixels.Length * 4];
        Canvas Shot()
        {
            int k = int.Parse(Opt("close", "0"));
            return k < 1 || match.Player.IsNone ? view.Canvas : Close(view.Canvas, actors.Bodies.Get(match.Player), k);
        }
        for (int f = 0; f < frames; f++)
        {
            if (opt.ContainsKey("cut") && f == 60) Cut(embody, match, opt["cut"]);
            if (show != null && f % 90 == 60 && bosses.Of(boss).Move?.Def != show) bosses.Trigger(boss, show);
            if (view.Fx.HitStop > 0) view.Fx.Freeze(Engine.TickSeconds); else loop.Step();
            bool extra = every > 0 && f >= frames - last && (frames - 1 - f) % every == 0;
            if (extra)
            {
                view.Draw();
                string path = Path.ChangeExtension(a[2], "." + (last - (frames - 1 - f)) / every + ".png");
                Png(path, Shot());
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
        Png(a[2], Shot());
        hud?.Flush();
        if (hud == null) File.WriteAllText(Path.ChangeExtension(a[2], ".hud.json"), HudJson(view.Hud));
        Console.WriteLine($"{frames} khung · {view.SimulationMs:F2} ms/khung · {match.Banner}");
        return 0;
    }

    /// <summary>Chém đứt một phần cơ thể của đối thủ đầu tiên.</summary>
    static void Cut(EmbodyWorld w, Match match, string what)
    {
        for (int n = 0; n < w.Embodied.Count; n++)
        {
            if (w.Embodied[n] == match.Player) continue;
            LivingBody b = w.Embodied.Get(w.Embodied[n]).Body;
            BodyPart p = what == "head" ? b.Parts.Head : what == "leg" ? b.Parts.Shin.Front : b.Parts.Forearm.Front;
            double y = p.Wy + (what == "head" ? 2.6 : 0);
            for (int k = 0; k < 4; k++)
                w.Anatomy.Slash(b, new Slash { X0 = p.Wx - 8, Y0 = y - .4 + k * .3, X1 = p.Wx + 8, Y1 = y + .4 + k * .3, Force = 520 });
            return;
        }
    }

    /// <summary>Người chơi do kịch bản điều khiển, lái cả cơ thể: đi, chạy, đấm, đá, leo, bốc đất ném, niệm phép.</summary>
    sealed class BodyPilot
    {
        static readonly string[] Acts = { "walk", "punch", "cast", "climb", "grab", "run", "kick", "crouch" };
        readonly EmbodyWorld _w;
        readonly WieldWorld _arms;
        readonly Match _m;
        readonly BattleView _v;
        readonly string _act;
        readonly ControlLatch _latch = new ControlLatch();
        BodyKey _held;
        double _x = 240, _y = 150;
        int _f;

        public BodyPilot(EmbodyWorld w, WieldWorld arms, Match m, BattleView v, string act)
        {
            _w = w;
            _arms = arms;
            _m = m;
            _v = v;
            _act = act;
        }

        /// <summary>Chưa có gì trong tay thì tới nhặt món gần nhất; có rồi thì vung, đâm hay ném về phía đối thủ.</summary>
        BodyKey Arm(string act, Entity me, LivingBody b, int dir, double gap, int f, out double x, out double y)
        {
            BodyKey Toward(double far) => far < 0 ? BodyKey.Left : BodyKey.Right;
            x = b.X + dir * 10;
            y = b.Y;
            if (_arms.InHand(me, Side.Front) == null && _arms.InHand(me, Side.Back) == null)
            {
                Weapon near = null;
                foreach (Weapon w in _arms.Weapons.All)
                    if (w.Holder.IsNone && (near == null || Math.Abs(w.X - b.X) < Math.Abs(near.X - b.X))) near = w;
                if (near == null) return BodyKey.None;
                near.ToWorld(near.Front.Lx, near.Front.Ly, out x, out y);
                y -= .3;
                return Math.Abs(x - b.X) > 7 ? Toward(x - b.X) : f % 80 < 4 ? BodyKey.None : BodyKey.FrontHand;
            }
            BodyKey want = Math.Abs(gap) > 17 ? Toward(gap) : BodyKey.None;
            double k = f % 24 / 24.0;
            if (act == "thrust")
            {
                x = b.X + dir * (3 + 15 * Math.Abs(Math.Sin(k * Math.PI * 2)));
                y = b.Y - 3;
                return want | BodyKey.FrontHand;
            }
            double a = -1.9 + Math.Min(1, k * 1.8) * 2.9;               // từ sau đầu bổ xuống trước mặt
            x = b.X + Math.Cos(a) * 14 * dir;
            y = b.Y - 4 + Math.Sin(a) * 14;
            return act == "hurl" && f % 24 == 9 ? want : want | BodyKey.FrontHand;
        }

        public void Drive()
        {
            Entity p = _m.Player;
            if (p.IsNone || !_w.Elements.Inputs.Has(p) || !_w.Actors.IsAlive(p)) return;
            if (!_w.Controls.Has(p)) _w.Controls.Add(p, default);
            int f = _f++, t = f % 60;
            BodyKey want = BodyKey.None;
            double x = _x, y = _y;
            if (_w.Embodied.Has(p))
            {
                LivingBody b = _w.Embodied.Get(p).Body;
                Joint shoulder = b.Skeleton.Joints.Shoulder.Front;
                Entity foe = _w.Actors.Brains.Get(p).Opponent;
                if (foe.IsNone || !_w.Actors.IsAlive(foe)) foe = _w.Actors.PickTarget(p);
                Body o = foe.IsNone ? default : _w.Actors.Bodies.Get(foe);
                double gap = foe.IsNone ? 99 : o.Cx - b.X;
                int dir = gap < 0 ? -1 : 1;
                string act = _act != "" ? _act : Acts[f / 120 % Acts.Length];
                BodyKey ahead = dir < 0 ? BodyKey.Left : BodyKey.Right;
                switch (act)
                {
                    case "walk":
                        want = ahead;
                        x = b.X + dir * 40;
                        y = b.Y + 4;
                        break;
                    case "run":
                        want = ahead | BodyKey.Sprint;
                        x = b.X + dir * 40;
                        y = b.Y + 4;
                        break;
                    case "crouch":
                        want = BodyKey.Down;
                        x = b.X + dir * 30;
                        y = b.Y + 10;
                        break;
                    case "lie": want = BodyKey.None; break;
                    case "punch":
                        if (Math.Abs(gap) > 10) want |= ahead;
                        int c = t % 30;
                        x = c < 5 ? o.Cx : c < 15 ? shoulder.Wx - dir * 6 : o.Cx + dir * 5;
                        y = o.Y + 6;
                        if (c > 2 && c < 25) want |= BodyKey.FrontHand;
                        break;
                    case "kick":
                        if (Math.Abs(gap) > 9) want |= ahead;
                        x = o.Cx;
                        y = o.Y + 8;
                        if (t % 30 > 12) want |= BodyKey.FrontKick;
                        break;
                    case "climb":
                        double beat = t % 30 / 30.0;
                        want = ahead;
                        x = shoulder.Wx + dir * 4;
                        y = shoulder.Wy - 6 + beat * 14;
                        want |= t < 30 ? BodyKey.FrontHand : BodyKey.BackHand;
                        break;
                    case "grab":
                        want = t > 8 && t < 52 ? BodyKey.Grab : BodyKey.None;
                        x = t < 34 ? b.X + dir * 5 : t < 44 ? shoulder.Wx - dir * 6 : shoulder.Wx + dir * 14;
                        y = t < 34 ? b.Y + 19 : shoulder.Wy - 2;
                        break;
                    case "swing":
                    case "thrust":
                    case "hurl":
                        want = Arm(act, p, b, dir, gap, f, out x, out y);
                        break;
                    default:
                        x = o.Cx;
                        y = o.Cy - 4;
                        if (t > 6 && t < 48) want |= f / 60 % 2 == 0 ? BodyKey.FrontHand : BodyKey.BackHand;
                        break;
                }
                if (b.Down && act != "lie") want |= BodyKey.Up;
            }
            for (int k = 1; k <= (int)BodyKey.Sprint; k <<= 1)
            {
                var key = (BodyKey)k;
                if ((want & key) != 0 && (_held & key) == 0) _latch.Press(key, f / 60.0);
                if ((want & key) == 0 && (_held & key) != 0) _latch.Lift(key);
            }
            _held = want;
            _x += (x - _x) * .5;
            _y += (y - _y) * .5;
            _latch.AimX = _x;
            _latch.AimY = _y;
            _latch.AimInside = true;
            BodyControls now = _latch.Sample();
            _w.Controls.Get(p) = now;
            _w.Elements.Inputs.Get(p) = new PlayerInput
            {
                PointerX = _x,
                PointerY = _y,
                Radius = 12,
                Left = now.Is(BodyKey.Left),
                Right = now.Is(BodyKey.Right),
                Up = now.Is(BodyKey.Up),
                Jump = (now.Pressed & BodyKey.Up) != 0,
                SwapTo = -1,
                FastMana = true
            };
            _v.PointerX = _x;
            _v.PointerY = _y;
        }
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

    /// <summary>Khoảng quanh một người, phóng to từng điểm ảnh.</summary>
    static Canvas Close(Canvas from, in Body at, int k)
    {
        const int W = 160, H = 128;
        var to = new Canvas(W * k, H * k, 1);
        int x0 = Math.Clamp((int)(at.Cx * BattleView.Zoom) - W / 2, 0, from.W - W);
        int y0 = Math.Clamp((int)(at.Cy * BattleView.Zoom) - H / 2, 0, from.H - H);
        for (int y = 0; y < to.H; y++)
            for (int x = 0; x < to.W; x++) to.Pixels[y * to.W + x] = from.Pixels[(y0 + y / k) * from.W + x0 + x / k];
        return to;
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

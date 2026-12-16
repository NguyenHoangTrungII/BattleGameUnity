using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using static Battle.Matter.GridSpec;

namespace Battle.Modes
{
    public enum MatchMode : byte { Duel = 0, BotArena = 1, Sandbox = 2, Boss = 3 }
    public enum DuelFoe : byte { Bot = 0, ThreeBots = 1, Dummy = 2 }

    /// <summary>Lựa chọn trước trận (menu ghi vào đây rồi gọi <see cref="Match.RequestRestart"/>).</summary>
    public sealed class MatchSetup
    {
        public MatchMode Mode;
        /// <summary>Đấu tay đôi: bạn cầm ai, gặp ai, ở sân nào.</summary>
        public string Player = "thach", Bot = "viem", Arena = "elem";
        public DuelFoe Foe;
        /// <summary>Bốn bot: đội hình, chia đội 2 v 2 hay tự do, có chạy ván mới liên tục không.</summary>
        public string[] Fighters = { "viem", "lam", "thach", "phong" };
        public string BotArena = "arena";
        public bool Teams, Loop = true;
        /// <summary>Sandbox: cảnh mẫu. Duel dùng Arena = <see cref="Match.CustomArena"/> thì lấy cảnh vừa vẽ trong Sandbox.</summary>
        public string Scene = "range";
        /// <summary>Đánh boss: boss nào, độ khó nào, và ai cầm ai. PilotBoss = bạn lái boss, nhân vật bạn chọn do bot cầm.</summary>
        public string Boss = "", Difficulty = "";
        public bool PilotBoss;
    }

    /// <summary>Luật của một chế độ do module khác thêm vào. Đăng ký bằng <see cref="Match.Register"/>.</summary>
    public interface IMatchMode
    {
        /// <summary>Dựng sân, xếp người. World đã được dọn sạch.</summary>
        void Start(Match match);
        /// <summary>Gọi mỗi khung lúc đang đánh. Trả về câu báo khi ván đã ngã ngũ, null khi chưa.</summary>
        string Judge(Match match);
        /// <summary>Nghỉ bao lâu rồi vào ván mới.</summary>
        double RestartSeconds { get; }
    }

    /// <summary>Tên và màu chỗ ngồi để phân biệt ai với ai (hai người có thể cầm cùng nhân vật).</summary>
    public struct Nameplate
    {
        public string Label;
        public int Color;
    }

    /// <summary>Một cảnh pixel đã chụp lại (khối đang rơi được đóng băng vào lưới).</summary>
    public sealed class SceneShot { public byte[] Mat, Heat, Life; }

    /// <summary>
    /// TRẬN ĐẤU — dựng sân, xếp người, phân thắng bại, nghỉ rồi vào ván mới. Trận nào cũng chạy trên cùng một World: ván mới là
    /// xoá thực thể rồi dựng lại, không tạo engine khác.
    /// </summary>
    public sealed class Match
    {
        public const string CustomArena = "custom";
        readonly ElementsWorld _e;
        readonly ActorWorld _a;
        readonly MatterWorld _m;
        readonly GameModel _model;
        readonly ModeRules _r;
        public readonly MatchSetup Setup = new MatchSetup();
        public readonly ComponentPool<Nameplate> Names;
        public readonly Sandbox Sandbox;

        /// <summary>Nhân vật của người chơi (None trong 4 bot và Sandbox).</summary>
        public Entity Player;
        public string Banner = "";
        public double OverTime;
        public int RoundFrames, Rounds;
        public readonly int[] Wins = new int[4], TeamWins = new int[2];
        /// <summary>Tăng sau mỗi lần dựng ván: phần vẽ so số này để xoá hiệu ứng của ván cũ.</summary>
        public int Serial;
        public SceneShot Custom;
        internal bool Pending;
        readonly IMatchMode[] _modes = new IMatchMode[8];

        internal Match(ElementsWorld e)
        {
            _e = e;
            _a = e.Actors;
            _m = e.Matter;
            _model = e.Model;
            _r = _model.Modes;
            Names = e.World.Pool<Nameplate>();
            Sandbox = new Sandbox(this, e);
        }

        /// <summary>Thêm luật cho một chế độ mà module này không tự có.</summary>
        public void Register(MatchMode mode, IMatchMode rules) => _modes[(int)mode] = rules;
        public bool Offers(MatchMode mode) => mode <= MatchMode.Sandbox || _modes[(int)mode] != null;
        IMatchMode Plugged => _modes[(int)Setup.Mode];

        /// <summary>Ván mới ở đầu khung kế tiếp (an toàn khi gọi giữa khung).</summary>
        public void RequestRestart() => Pending = true;
        public bool Fighting => _a.Bout.Fighting;

        public string NameOf(Entity p)
        {
            if (!Names.Has(p)) return _a.Characters.Get(p).Def.Name;
            string label = Names.Get(p).Label;
            string name = _a.Characters.Get(p).Def.Name;
            return label == "" ? name : label + " · " + name;
        }

        public int ColorOf(Entity p) => Names.Has(p) ? Names.Get(p).Color : 0xe9eaf4;

        // ---------------------------------------------------------------- dựng ván
        /// <summary>Dựng ván theo <see cref="Setup"/> ngay lập tức. Chỉ gọi khi không ở giữa một khung.</summary>
        public void Start()
        {
            Pending = false;
            _e.World.Clear();
            Player = Entity.None;
            Banner = "";
            OverTime = 0;
            RoundFrames = 0;
            _a.Bout.Fighting = true;
            Sandbox.Forget();
            _m.Switches.Gravity = _m.Switches.Heat = _m.Switches.Structure = true;
            if (Plugged != null) Plugged.Start(this);
            else if (Setup.Mode == MatchMode.Duel) StartDuel();
            else if (Setup.Mode == MatchMode.BotArena) StartBotArena();
            else Build(Setup.Scene);
            Serial++;
        }

        /// <summary>Dựng sân theo tên trong arenas.json (hoặc cảnh vừa vẽ trong Sandbox).</summary>
        public void Build(string arena)
        {
            if (arena != CustomArena || Custom == null)
            {
                ArenaBuilder.Build(_m, _model, arena == CustomArena ? "arena" : arena);
                return;
            }
            ArenaBuilder.Build(_m, _model, "arena");
            Array.Copy(Custom.Mat, _m.Cells.Mat, N);
            Array.Copy(Custom.Heat, _m.Cells.Heat, N);
            Array.Copy(Custom.Life, _m.Cells.Life, N);
            _m.Cells.Finish();
        }

        void StartDuel()
        {
            Build(Setup.Arena);
            CharacterDef me = _model.Character(Setup.Player);
            PlacePlayer(_r.DuelPlayerX);
            switch (Setup.Foe)
            {
                case DuelFoe.Dummy:
                    Face(Player, Place(_model.Character("bia"), _r.DuelDummyX, -1, 1, 0, "", 0xe9eaf4, immortal: true));
                    break;
                case DuelFoe.ThreeBots:
                    var bots = new List<Entity>();
                    foreach (CharacterDef c in _model.Characters)
                        if (!c.Hidden && c != me && bots.Count < _r.DuelThreeX.Length)
                        {
                            int k = bots.Count;
                            bots.Add(Bot(c, _r.DuelThreeX[k], -1, k + 1, k + 1, "BOT", _r.SlotColors[(k + 1) % _r.SlotColors.Length]));
                        }
                    foreach (Entity b in bots) _a.PickTarget(b);
                    _a.Brains.Get(Player).Opponent = bots.Count > 0 ? bots[0] : Entity.None;
                    break;
                default: Face(Player, Bot(_model.Character(Setup.Bot), _r.DuelFoeX, -1, 1, 1, "BOT", _r.SlotColors[1])); break;
            }
        }

        void StartBotArena()
        {
            Build(Setup.BotArena);
            var all = new Entity[4];
            for (int k = 0; k < 4; k++)
            {
                int team = Setup.Teams ? k / 2 : k;
                string tag = Setup.Teams ? (team == 0 ? "A" : "B") + (k % 2 + 1) : "B" + (k + 1);
                all[k] = Bot(_model.Character(Setup.Fighters[k]), _r.ArenaX[k], _r.ArenaFace[k] < 0 ? -1 : 1, team, k, tag,
                    (Setup.Teams ? _r.TeamColors : _r.SlotColors)[k]);
            }
            foreach (Entity b in all) _a.PickTarget(b);
        }

        /// <summary>Nhân vật người chơi đang chọn, có bàn tay và nhận phím chuột.</summary>
        public Entity PlacePlayer(double x)
        {
            Player = Place(_model.Character(Setup.Player), x, 1, 0, 0, "BẠN", _r.SlotColors[0]);
            _e.GiveHand(Player);
            _e.Inputs.Add(Player, new PlayerInput { SwapTo = -1, Radius = 11 });
            return Player;
        }

        /// <summary>Hai bên nhắm nhau ngay từ đầu.</summary>
        public void Face(Entity a, Entity b)
        {
            _a.Brains.Get(a).Opponent = b;
            _a.Brains.Get(b).Opponent = a;
        }

        public Entity Bot(CharacterDef def, double x, int face, int team, int slot, string label, int color)
        {
            Entity b = Place(def, x, face, team, slot, label, color, bot: true);
            _e.GiveHand(b);
            return b;
        }

        internal Entity Place(CharacterDef def, double x, int face, int team, int slot, string label, int color, bool bot = false,
            bool immortal = false)
        {
            Entity p = _a.Spawn(def, x, face, team, slot, bot, immortal);
            Names.Add(p, new Nameplate { Label = label, Color = color });
            StandOnGround(p);
            return p;
        }

        // ---------------------------------------------------------------- chỗ đứng
        bool Wet(int x)
        {
            int y = _m.Cells.SurfaceBelow(x, 120);
            return _m.Cells.KindAt(x, y - 1) == MaterialKind.Liquid || _m.Cells.KindAt(x, y) == MaterialKind.Liquid;
        }

        bool Dry(int x) => x > 8 && x < GW - 9 && !Wet(x) && !Wet(x - 4) && !Wet(x + 4);

        /// <summary>Đặt chân xuống đất khô gần nhất (không đứng giữa hồ hay dung nham).</summary>
        public void StandOnGround(Entity p)
        {
            ref Body b = ref _a.Bodies.Get(p);
            int cx = DMath.Round(b.X + b.W / 2);
            if (!Dry(cx))
                for (int d = 4; d <= 120; d += 4)
                {
                    int x = Dry(cx + d) ? cx + d : Dry(cx - d) ? cx - d : -1;
                    if (x < 0) continue;
                    b.X = x - b.W / 2;
                    break;
                }
            b.Y = _m.Cells.SurfaceBelow(DMath.Round(b.X + b.W / 2), 120) - b.H;
            for (int n = 0; n < 40 && _m.Blocked(b, b.X, b.Y); n++) b.Y -= 1;
        }

        // ---------------------------------------------------------------- phân thắng bại
        internal void Judge(double dt)
        {
            if (Setup.Mode == MatchMode.Sandbox || (Setup.Mode == MatchMode.Duel && Setup.Foe == DuelFoe.Dummy)) return;
            IMatchMode plugged = Plugged;
            if (!Fighting)
            {
                if (Setup.Mode == MatchMode.BotArena && !Setup.Loop) return;
                OverTime += dt;
                double rest = plugged != null ? plugged.RestartSeconds
                    : Setup.Mode == MatchMode.Duel ? _r.DuelRestartSeconds : _r.ArenaRestartSeconds;
                if (OverTime > rest) Pending = true;
                return;
            }
            RoundFrames++;
            if (plugged != null)
            {
                string end = plugged.Judge(this);
                if (end != null) Finish(end);
            }
            else if (Setup.Mode == MatchMode.Duel) JudgeDuel();
            else JudgeBots();
        }

        void Finish(string banner)
        {
            _a.Bout.Fighting = false;
            OverTime = 0;
            Banner = banner;
            Rounds++;
        }

        void JudgeDuel()
        {
            bool foes = false;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (f != Player && _a.IsAlive(f)) foes = true;
            }
            if (!_a.IsAlive(Player)) Finish("Bạn đã bại");
            else if (!foes) Finish("Chiến thắng!");
        }

        void JudgeBots()
        {
            int alive = 0, teams = 0;
            bool many = false;
            int first = -1;
            Entity best = Entity.None;
            double bestHp = double.NegativeInfinity;
            double hpA = 0, hpB = 0;
            for (int n = 0; n < _a.Characters.Count; n++)
            {
                Entity f = _a.Characters[n];
                if (!_a.IsAlive(f)) continue;
                int t = _a.Sides.Get(f).Team;
                double hp = _a.Vitals.Get(f).Hp;
                alive++;
                if (first < 0)
                {
                    first = t;
                    teams = 1;
                }
                else if (t != first) many = true;
                if (hp > bestHp)
                {
                    bestHp = hp;
                    best = f;
                }
                if (t == 0) hpA += hp; else hpB += hp;
            }
            if (many) teams = 2;
            bool time = RoundFrames >= _r.ArenaMaxSeconds * 60;
            if (teams > 1 && !time) return;
            string how = time && teams > 1 ? " thắng hết giờ" : " thắng ván";
            if (alive == 0) Finish("Hoà — tất cả đều gục");
            else if (!Setup.Teams)
            {
                Finish(NameOf(best) + how);
                Wins[_a.Sides.Get(best).Slot & 3]++;
            }
            else if (hpA == hpB) Finish("Hoà giờ");
            else
            {
                int w = hpA > hpB ? 0 : 1;
                Finish((w == 0 ? "Đội A" : "Đội B") + how);
                TeamWins[w]++;
            }
        }

        public void ClearScore()
        {
            Rounds = 0;
            Array.Clear(Wins, 0, 4);
            Array.Clear(TeamWins, 0, 2);
        }
    }
}

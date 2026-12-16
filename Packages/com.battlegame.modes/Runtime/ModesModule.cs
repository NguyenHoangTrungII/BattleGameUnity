using System;
using System.Collections.Generic;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Matter;
using Battle.Modules;
using Battle.State;

namespace Battle.Modes
{
    /// <summary>MODULE CHẾ ĐỘ CHƠI — luật của một trận: dựng sân, xếp người, thắng thua, ván mới, Sandbox.</summary>
    public sealed class ModesModule : IEngineModule
    {
        public string Name => "modes";
        public IReadOnlyList<string> Requires { get; } = new[] { "elements" };

        public void Install(ModuleContext ctx)
        {
            Match m = ctx.Provide(new Match(ctx.Resource<ElementsWorld>()));
            ctx.Provide(m.Sandbox);
            ctx.Provide(m.Setup);
            ctx.AddSystem(Phase.Command, new RoundStartSystem(m), -1000);
            ctx.AddSystem(Phase.Rules, new JudgeSystem(m));
            ctx.AddState(StateOrder.Rules, new MatchSection(m, ctx.Resource<ElementsWorld>(), ctx.Resource<StateRefs>()));
        }
    }

    /// <summary>Đầu khung: vào ván mới nếu có yêu cầu, rồi chạy các nét cọ của Sandbox.</summary>
    sealed class RoundStartSystem : ISystem
    {
        readonly Match _m;
        public RoundStartSystem(Match m) { _m = m; }

        public void Update(in Tick tick)
        {
            if (_m.Pending) _m.Start();
            _m.Sandbox.Apply();
        }
    }

    sealed class JudgeSystem : ISystem
    {
        readonly Match _m;
        public JudgeSystem(Match m) { _m = m; }
        public void Update(in Tick tick) => _m.Judge(tick.Dt);
    }

    sealed class MatchSection : IStateSection
    {
        readonly Match _m;
        readonly ElementsWorld _e;
        readonly StateRefs _refs;

        public MatchSection(Match m, ElementsWorld e, StateRefs refs)
        {
            _m = m;
            _e = e;
            _refs = refs;
        }

        public string Name => "match";

        public void Write(StateWriter w)
        {
            MatchSetup s = _m.Setup;
            w.U8((int)s.Mode, "mode");
            w.Str(s.Player);
            w.Str(s.Bot);
            w.Str(s.Arena);
            w.U8((int)s.Foe, "foe");
            foreach (string f in s.Fighters) w.Str(f);
            w.Str(s.BotArena);
            w.Bool(s.Teams, "teams");
            w.Bool(s.Loop, "loop");
            w.Str(s.Scene);
            w.Str(s.Boss);
            w.Str(s.Difficulty);
            w.Bool(s.PilotBoss, "pilotBoss");
            w.I32(_refs.Body(_m.Player), "player");
            w.I32(_refs.Body(_m.Sandbox.Dummy), "dummy");
            w.Bool(_m.Fighting, "fighting");
            w.Bool(_m.Pending, "pending");
            w.Str(_m.Banner);
            w.F64(_m.OverTime, "over");
            w.I32(_m.RoundFrames, "roundF");
            w.I32(_m.Rounds, "rounds");
            foreach (int v in _m.Wins) w.I32(v, "wins");
            foreach (int v in _m.TeamWins) w.I32(v, "teamWins");
            ComponentPool<Character> all = _e.Actors.Characters;
            for (int n = 0; n < all.Count; n++)
            {
                Nameplate p = _m.Names.Has(all[n]) ? _m.Names.Get(all[n]) : new Nameplate { Label = "", Color = 0xe9eaf4 };
                w.Str(p.Label);
                w.I32(p.Color, "color");
            }
            w.Bool(_m.Custom != null, "custom");
            if (_m.Custom != null)
            {
                Pack(w, _m.Custom.Mat);
                Pack(w, _m.Custom.Heat);
                Pack(w, _m.Custom.Life);
            }
        }

        public void Read(StateReader r)
        {
            MatchSetup s = _m.Setup;
            s.Mode = (MatchMode)r.U8();
            s.Player = r.Str();
            s.Bot = r.Str();
            s.Arena = r.Str();
            s.Foe = (DuelFoe)r.U8();
            for (int k = 0; k < 4; k++) s.Fighters[k] = r.Str();
            s.BotArena = r.Str();
            s.Teams = r.Bool();
            s.Loop = r.Bool();
            s.Scene = r.Str();
            s.Boss = r.Str();
            s.Difficulty = r.Str();
            s.PilotBoss = r.Bool();
            _m.Player = _refs.Body(r.I32());
            _m.Sandbox.Forget();
            _m.Sandbox.Restore(_refs.Body(r.I32()));
            _e.Actors.Bout.Fighting = r.Bool();
            _m.Pending = r.Bool();
            _m.Banner = r.Str();
            _m.OverTime = r.F64();
            _m.RoundFrames = r.I32();
            _m.Rounds = r.I32();
            for (int k = 0; k < 4; k++) _m.Wins[k] = r.I32();
            for (int k = 0; k < 2; k++) _m.TeamWins[k] = r.I32();
            ComponentPool<Character> all = _e.Actors.Characters;
            for (int n = 0; n < all.Count; n++) _m.Names.Add(all[n], new Nameplate { Label = r.Str(), Color = r.I32() });
            _m.Custom = r.Bool() ? new SceneShot { Mat = Unpack(r), Heat = Unpack(r), Life = Unpack(r) } : null;
            if (!_m.Player.IsNone)
                // đầu vào không nằm trong bản chụp: người chơi đang bấm gì thì client ghi lại ngay khung sau
                _e.Inputs.Add(_m.Player,
                    new PlayerInput { SwapTo = -1, Radius = _e.HandPool.Has(_m.Player) ? _e.HandPool.Get(_m.Player).R : 11 });
            _m.Serial++;
        }

        // cảnh pixel phần lớn là dải dài giống nhau: ghi (giá trị, số lần)
        static void Pack(StateWriter w, byte[] a)
        {
            for (int k = 0; k < a.Length;)
            {
                int n = k + 1;
                while (n < a.Length && a[n] == a[k]) n++;
                w.U8(a[k], "rle");
                w.I32(n - k, "rle#");
                k = n;
            }
        }

        static byte[] Unpack(StateReader r)
        {
            var a = new byte[GridSpec.N];
            for (int k = 0; k < a.Length;)
            {
                byte v = r.U8();
                int n = r.I32();
                if (n <= 0 || k + n > a.Length) throw new InvalidOperationException("Cảnh trong bản chụp bị hỏng");
                for (int e = k + n; k < e; k++) a[k] = v;
            }
            return a;
        }
    }
}

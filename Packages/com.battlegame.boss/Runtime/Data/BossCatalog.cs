using System;
using System.Collections.Generic;
using Battle.Model;

namespace Battle.Bosses
{
    /// <summary>Sân và chỗ đứng của ván đánh boss.</summary>
    public sealed class FightRules
    {
        public string Arena;
        public double PlayerX, BossX, HangY, RestartSeconds;
    }

    /// <summary>
    /// Mọi boss của game: dữ liệu đọc từ Resources/Battle/Bosses, cơ chế ở các lớp BossScript. Nạp một lần, nhiều trận dùng chung.
    /// <para>Boss mới: viết một lớp BossScript, thêm nó vào <see cref="StandardScripts"/>, thêm file JSON và ghi id vào index.json.</para>
    /// </summary>
    public sealed class BossCatalog
    {
        public static BossScript[] StandardScripts() => new BossScript[] { new SpiderScript(), new CentipedeScript(), new ToadScript(),
            new WalkerScript(), new TitanScript(), new BladeSwarmScript(), new HornetSwarmScript(), new FurnaceScript() };

        /// <summary>Dữ liệu game đã thêm nhân vật và trạng thái riêng của các boss. Engine chạy với bản này.</summary>
        public readonly GameModel Model;
        public readonly BossDef[] Bosses;
        public readonly FightRules Fight;
        internal readonly Func<BossScript[]> Scripts;

        BossCatalog(GameModel model, BossDef[] bosses, FightRules fight, Func<BossScript[]> scripts)
        {
            Model = model;
            Bosses = bosses;
            Fight = fight;
            Scripts = scripts;
        }

        public static BossCatalog Load(IContentSource source, GameModel model, Func<BossScript[]> scripts = null)
        {
            scripts ??= StandardScripts;
            var byId = new Dictionary<string, BossScript>();
            foreach (BossScript s in scripts()) byId.Add(s.Id, s);
            Json root = Json.Parse(source.Read("Bosses/index"), "Bosses/index.json");
            var bosses = new List<BossDef>();
            var who = new List<CharacterDef>();
            var states = new List<StatusDef>();
            foreach (Json id in root["bosses"].Items)
            {
                if (!byId.TryGetValue(id.AsString(), out BossScript s))
                    throw id.Error("boss '" + id.AsString() + "' chưa có lớp BossScript (thêm vào BossCatalog.StandardScripts)");
                Json j = Json.Parse(source.Read("Bosses/" + s.Id), "Bosses/" + s.Id + ".json");
                BossDef d = BossReader.Read(j, model, model.Characters.Length + who.Count, model.Statuses.Length + states.Count, s.Numbers);
                if (d.Id != s.Id) throw j.Error("id trong file phải là '" + s.Id + "'");
                bosses.Add(d);
                who.Add(d.Character);
                states.AddRange(d.Statuses);
            }
            Json q = root["fight"];
            var fight = new FightRules
            {
                Arena = q.Str("arena"),
                PlayerX = q.Num("playerX"),
                BossX = q.Num("bossX"),
                HangY = q.Num("hangY"),
                RestartSeconds = q.Num("restartSeconds")
            };
            q.Done();
            root.Done();
            return new BossCatalog(model.With(who, states), bosses.ToArray(), fight, scripts);
        }

        public BossDef Find(string id)
        {
            foreach (BossDef d in Bosses)
                if (d.Id == id) return d;
            return null;
        }
    }
}

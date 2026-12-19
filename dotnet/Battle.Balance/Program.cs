using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Battle.Actors;
using Battle.Ecs;
using Battle.Elements;
using Battle.Embody;
using Battle.Game;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;

/// <summary>
/// Đo cân bằng: cho từng cặp nhân vật bot đấu tay đôi nhiều trận (đổi bên, nhiều sân, nhiều hạt giống) rồi in tỉ lệ thắng.
/// Bot chỉ là thước đo gần đúng: dùng để thấy một lần chỉnh số làm hệ nào lệch đi bao nhiêu, không phải để thay cảm giác chơi thật.
///   dotnet run -c Release --project Battle.Balance -- 6                       6 hạt giống mỗi cặp, mỗi sân, mỗi bên
///   dotnet run -c Release --project Battle.Balance -- 6 --body                bot có thân giải phẫu
///   dotnet run -c Release --project Battle.Balance -- 6 --arenas elem,lab     chọn sân
///   dotnet run -c Release --project Battle.Balance -- 6 --content ../thu      đọc JSON từ thư mục khác (để thử số mới)
/// </summary>
static class Program
{
    const int MaxSeconds = 75;

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string p = "") => Path.GetDirectoryName(p);

    struct Fight
    {
        public int A, B, Seed, Arena;
        public double Score, Seconds, DamageByA, DamageByB;
        public bool Timeout;
    }

    static int Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        int seeds = a.Length > 0 ? int.Parse(a[0]) : 4;
        string Opt(string key, string otherwise)
        {
            int k = Array.IndexOf(a, "--" + key);
            return k >= 0 && k + 1 < a.Length ? a[k + 1] : otherwise;
        }
        string[] arenas = Opt("arenas", "elem,arena,lab").Split(',');
        bool body = a.Contains("--body");
        string other = Opt("content", null);
        var folders = new List<string>();
        if (other != null) folders.Add(Path.GetFullPath(other));        // file nào không có ở đây thì lấy của game
        foreach (string package in new[] { "model", "boss", "anatomy", "embody", "weapons" })
            folders.Add(Path.GetFullPath(Path.Combine(Here(), "../../Packages/com.battlegame." + package + "/Resources/Battle")));
        GameContent Load() => GameContent.Load(new DirectoryContentSource(folders.ToArray()));
        Engine Create(GameContent c)                                    // mỗi trận một engine mới, nên chạy lại là ra đúng kết quả cũ
        {
            Engine e = FullGame.Create(c);
            e.World.Resource<EmbodyWorld>().Mode = body ? AttachMode.Everyone : AttachMode.Nobody;
            return e;
        }
        CharacterDef[] who = Load().Model.Characters.Where(c => !c.Hidden).ToArray();

        var fights = new List<Fight>();
        for (int x = 0; x < who.Length; x++)
            for (int y = 0; y < who.Length; y++)
                if (x != y)
                    for (int s = 0; s < seeds; s++)
                        for (int m = 0; m < arenas.Length; m++)
                            fights.Add(new Fight { A = x, B = y, Seed = 1000 + s * 37 + x * 5 + y, Arena = m });
        var done = new Fight[fights.Count];
        Parallel.For(0, fights.Count, Load, (k, _, c) => {
            done[k] = Run(Create(c), fights[k], who, arenas);
            return c;
        }, _ => {
        });

        string kind = body ? "thân giải phẫu" : "võ sĩ hộp";
        Console.WriteLine($"{done.Length} trận · {kind} · sân {string.Join(", ", arenas)} · tối đa {MaxSeconds} s mỗi trận");
        Console.WriteLine("\n" + "tỉ lệ thắng".PadRight(12) + string.Concat(who.Select(c => c.Name.PadLeft(8)))
            + "     chung   giây/trận   sát thương/trận");
        for (int x = 0; x < who.Length; x++)
        {
            string row = who[x].Name.PadRight(12);
            for (int y = 0; y < who.Length; y++)
                row += x == y ? "       ·" : $"{Share(done, x, y) * 100,7:F0}%";
            Fight[] mine = done.Where(f => f.A == x || f.B == x).ToArray();
            double wins = mine.Average(f => f.A == x ? f.Score : 1 - f.Score);
            double hurt = mine.Average(f => f.A == x ? f.DamageByA : f.DamageByB);
            Console.WriteLine($"{row}   {wins * 100,6:F1}%   {mine.Average(f => f.Seconds),8:F1}   {hurt,12:F0}");
        }
        Console.WriteLine($"\nhết giờ: {done.Count(f => f.Timeout) * 100.0 / done.Length:F0}% số trận (xử theo phần máu còn lại)");
        return 0;
    }

    static double Share(Fight[] all, int x, int y) =>
        all.Where(f => (f.A == x && f.B == y) || (f.A == y && f.B == x)).Average(f => f.A == x ? f.Score : 1 - f.Score);

    static Fight Run(Engine e, Fight f, CharacterDef[] who, string[] arenas)
    {
        var elements = e.World.Resource<ElementsWorld>();
        ActorWorld actors = elements.Actors;
        MatterWorld matter = elements.Matter;
        var match = e.World.Resource<Match>();
        match.Setup.Mode = MatchMode.Sandbox;                           // không để luật ván tự kết thúc hay tự dựng lại
        match.Setup.Scene = arenas[f.Arena];
        match.Start();
        matter.Random.State = f.Seed;
        Entity a = Bot(elements, match, who[f.A], 60, 1, 0);
        Entity b = Bot(elements, match, who[f.B], 406, -1, 1);
        actors.Brains.Get(a).Opponent = b;
        actors.Brains.Get(b).Opponent = a;
        int frame = 0;
        while (frame < MaxSeconds * 60 && actors.IsAlive(a) && actors.IsAlive(b))
        {
            e.Tick();
            e.World.ClearEvents();
            frame++;
        }
        ref Vitals va = ref actors.Vitals.Get(a);
        ref Vitals vb = ref actors.Vitals.Get(b);
        double left = va.Hp / va.MaxHp - vb.Hp / vb.MaxHp;
        f.Timeout = frame >= MaxSeconds * 60;
        f.Score = left > 0 ? 1 : left < 0 ? 0 : .5;
        f.Seconds = frame / 60.0;
        f.DamageByA = vb.Taken;
        f.DamageByB = va.Taken;
        return f;
    }

    static Entity Bot(ElementsWorld e, Match match, CharacterDef def, double x, int face, int slot)
    {
        Entity p = e.Actors.Spawn(def, x, face, slot, slot, true, false);
        match.StandOnGround(p);
        e.GiveHand(p);
        return p;
    }
}

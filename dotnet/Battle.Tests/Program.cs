using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Regex = System.Text.RegularExpressions.Regex;
using Battle.Actors;
using Battle.Bosses;
using Battle.Ecs;
using Battle.Embody;
using Battle.Game;
using Battle.Matter;
using Battle.Modes;
using Battle.Modules;
using Battle.Tests;
using Battle.View;
using NUnit.Framework;

/// <summary>
/// Chạy bộ kiểm thử không cần Unity:
///   dotnet run -c Release --project Battle.Tests                     tất cả
///   dotnet run -c Release --project Battle.Tests -- MatchTests       lọc theo tên (biểu thức chính quy)
///   dotnet run -c Release --project Battle.Tests -- bench            đo tốc độ từng phần
///   dotnet run -c Release --project Battle.Tests -- systems          in thứ tự chạy thật của một khung
///   dotnet run -c Release --project Battle.Tests -- dump bots-elem-1 thư_mục
///                                                                    vết bị lệch: ghi trạng thái C# ở khung lệch ra file chữ
/// </summary>
static class Program
{
    static int Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (a.Length > 0 && a[0] == "bench") return Bench();
        if (a.Length > 0 && a[0] == "systems") return Systems();
        if (a.Length > 2 && a[0] == "dump") return Dump(a[1], a[2]);
        return RunTests(a.Length > 0 ? a[0] : "");
    }

    static int RunTests(string filter)
    {
        int passed = 0, failed = 0;
        Stopwatch all = Stopwatch.StartNew();
        foreach (Type type in typeof(TestKit).Assembly.GetTypes().Where(t => t.IsClass && t.IsPublic && t.Name.EndsWith("Tests"))
            .OrderBy(t => t.Name.Contains("Golden")).ThenBy(t => t.Name))
        {
            foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var source = m.GetCustomAttribute<TestCaseSourceAttribute>();
                if (source == null && m.GetCustomAttribute<TestAttribute>() == null) continue;
                IEnumerable<object[]> cases = source == null
                    ? new[] { Array.Empty<object>() }
                    : ((IEnumerable<string>)type.GetMethod(source.Source).Invoke(null, null)).Select(x => new object[] { x });
                foreach (object[] args in cases)
                {
                    string name = type.Name + "." + m.Name + (args.Length > 0 ? "(" + args[0] + ")" : "");
                    if (!Regex.IsMatch(name, filter)) continue;
                    Stopwatch one = Stopwatch.StartNew();
                    try
                    {
                        m.Invoke(Activator.CreateInstance(type), args);
                        passed++;
                        Console.WriteLine($"  ✓ {name}  {one.Elapsed.TotalSeconds:F1} s");
                    }
                    catch (TargetInvocationException e)
                    {
                        failed++;
                        string why = e.InnerException is AssertionException ? e.InnerException.Message : e.InnerException.ToString();
                        Console.WriteLine($"  ✗ {name}\n      {why}");
                    }
                }
            }
        }
        Console.WriteLine($"{passed} đạt · {failed} hỏng · {all.Elapsed.TotalSeconds:F0} s");
        return failed == 0 && passed > 0 ? 0 : 1;
    }

    /// <summary>
    /// Bốn bot đánh nhau 60 giây (hộp thân, rồi thân giải phẫu), rồi từng boss 20 giây: thời gian trung bình mỗi khung của mô
    /// phỏng và của phần vẽ.
    /// </summary>
    static int Bench()
    {
        GameContent content = TestKit.LoadGame();
        foreach (AttachMode bodies in new[] { AttachMode.Nobody, AttachMode.Everyone })
        {
            Engine e = TestKit.NewFullGame(3, content);
            e.World.Resource<EmbodyWorld>().Mode = bodies;
            var match = e.World.Resource<Match>();
            match.Setup.Mode = MatchMode.BotArena;
            match.Start();
            SortedDictionary<int, double> phases = Measure(e, FullGame.CreateView(e), 600, 3600, out double draw, out double worst);
            Console.WriteLine(bodies == AttachMode.Nobody ? "Bốn bot, hộp thân" : "Bốn bot, thân giải phẫu");
            foreach (KeyValuePair<int, double> s in phases) Console.WriteLine($"  {PhaseName(s.Key),-12} {s.Value:F3} ms");
            Console.WriteLine($"  mô phỏng {phases.Values.Sum():F2} ms/khung (chậm nhất {worst:F1} ms) · vẽ {draw:F2} ms/khung");
        }
        foreach (BossDef boss in content.Bosses.Bosses)
        {
            Engine e = TestKit.NewFullGame(3, content);
            var match = e.World.Resource<Match>();
            match.Setup.Mode = MatchMode.Boss;
            match.Setup.Boss = boss.Id;
            match.Start();
            var actors = e.World.Resource<ActorWorld>();
            for (int k = 0; k < actors.Characters.Count; k++) actors.Vitals.Get(actors.Characters[k]).Immortal = true;
            SortedDictionary<int, double> phases = Measure(e, FullGame.CreateView(e), 120, 1200, out double draw, out double worst);
            Console.WriteLine($"{boss.Name,-20} mô phỏng {phases.Values.Sum():F2} ms/khung (chậm nhất {worst:F1} ms) · vẽ {draw:F2} ms/khung");
        }
        return 0;
    }

    /// <summary>Thời gian trung bình mỗi khung của từng pha (ms), của phần vẽ, và khung mô phỏng chậm nhất.</summary>
    static SortedDictionary<int, double> Measure(Engine e, BattleView view, int warmup, int frames, out double draw, out double worst)
    {
        var spent = new SortedDictionary<int, double>();
        var w = new Stopwatch();
        double last = 0;
        bool counting = false;
        draw = worst = 0;
        e.Schedule.Probe = (phase, system) => {
            double now = w.Elapsed.TotalMilliseconds;
            if (counting)
            {
                spent.TryGetValue(phase, out double v);
                spent[phase] = v + (now - last) / frames;
            }
            last = now;
        };
        for (int f = 0; f < warmup + frames; f++)
        {
            counting = f >= warmup;
            TestKit.Press(e, f);
            w.Restart();
            last = 0;
            e.Tick();
            if (counting) worst = Math.Max(worst, w.Elapsed.TotalMilliseconds);
            view.AfterTick();
            w.Restart();
            view.Draw();
            if (counting) draw += w.Elapsed.TotalMilliseconds / frames;
        }
        return spent;
    }

    static string PhaseName(int phase) => typeof(Phase).GetFields(BindingFlags.Public | BindingFlags.Static)
        .First(x => x.FieldType == typeof(int) && (int)x.GetValue(null) == phase).Name;

    static int Systems()
    {
        Engine e = TestKit.NewFullGame();
        foreach ((int phase, string owner, ISystem system) in e.Schedule.Items())
        {
            MethodInfo stages = system.GetType().GetMethod("Describe");    // dây chuyền theo thực thể: kể luôn các công đoạn
            string detail = stages == null ? "" : "  ⟶  " + string.Join(" → ", (IEnumerable<string>)stages.Invoke(system, null));
            string name = stages == null ? system.GetType().Name : "EntityPipeline<" + system.GetType().GetGenericArguments()[0].Name + ">";
            Console.WriteLine($"{PhaseName(phase),-11} {owner,-9} {name}{detail}");
        }
        return 0;
    }

    static int Dump(string name, string folder)
    {
        if (name.StartsWith("body-")) return DumpBody(name, folder);
        if (name.StartsWith("embody-")) return DumpEmbodied(name, folder);
        GoldenTrace trace = GoldenTests.Read(name);
        GoldenReplay replay = GoldenTests.For(trace);
        var start = new List<string>();
        if (trace.Boss != null) replay.Compare(trace.Boss.StartHash, start);
        GoldenReplay.Result r = start.Count > 0 ? new GoldenReplay.Result { Bad = start, FailFrame = -1 } : replay.Run(trace);
        if (r.Bad.Count == 0)
        {
            Console.WriteLine(name + " khớp, không có gì để ghi");
            return 0;
        }
        Directory.CreateDirectory(folder);
        foreach (string part in r.Bad.Where(b => b[0] != '('))
            File.WriteAllLines(Path.Combine(folder, name + "." + r.FailFrame + "." + part + ".cs.txt"), replay.Dump(part));
        Console.WriteLine($"{name} lệch ở khung {r.FailFrame}: {string.Join(" ", r.Bad)} — đã ghi vào {folder}");
        return 1;
    }

    static int DumpEmbodied(string name, string folder)
    {
        EmbodyTrace trace = EmbodyGoldenTests.Read(name);
        GoldenReplay replay = EmbodyGoldenTests.NewReplay(trace);
        var bad = new List<string>();
        int at = EmbodyGoldenTests.Run(trace, replay, bad);
        Console.WriteLine(at == -2
            ? name + " khớp, không có gì để ghi"
            : $"{name} lệch ở khung {at}: {string.Join(" ", bad)} — đã ghi vào {folder}");
        if (at == -2) return 0;
        Directory.CreateDirectory(folder);
        foreach (string part in bad.Where(b => b[0] != '('))
            File.WriteAllLines(Path.Combine(folder, name + "." + at + "." + part + ".cs.txt"), replay.Dump(part));
        return 1;
    }

    static int DumpBody(string name, string folder)
    {
        var log = new List<string>();
        int at = BodyGoldenTests.Read(name).Run(BodyGoldenTests.Def, log);
        Console.WriteLine(at < 0 ? name + " khớp, không có gì để ghi" : $"{name} lệch ở khung {at} — đã ghi vào {folder}");
        if (at < 0) return 0;
        Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder, name + ".cs.txt"), log);
        return 1;
    }
}

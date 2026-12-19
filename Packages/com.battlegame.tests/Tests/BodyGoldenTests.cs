using System;
using System.Collections.Generic;
using System.IO;
using Battle.Anatomy;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// So cơ thể với bản JS khi chạy một mình trên thế giới mẫu: đi, chạy, leo, đánh, nắm, ném, bị chém, cháy, gãy… Sau từng khung mọi vi
    /// điểm ảnh, khớp, phản xạ và vật đang cầm phải giống hệt.
    /// </summary>
    public class BodyGoldenTests
    {
        static BodyDef _def;
        public static BodyDef Def => _def = _def ?? TestKit.LoadFrozenBody();

        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(TestKit.GoldenFolder)) yield break;
            string[] files = Directory.GetFiles(TestKit.GoldenFolder, "body-*.trace.gz");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files) yield return Path.GetFileName(f).Replace(".trace.gz", "");
        }

        public static BodyTrace Read(string name)
        {
            using (FileStream s = File.OpenRead(Path.Combine(TestKit.GoldenFolder, name + ".trace.gz"))) return new BodyTrace(s);
        }

        [TestCaseSource(nameof(Names)), Category("Golden")]
        public void Replay_MatchesJavaScript(string name)
        {
            BodyTrace t = Read(name);
            int at = t.Run(Def);
            Assert.IsTrue(at < 0, name + " lệch ở khung " + at + "/" + t.Frames);
        }
    }
}

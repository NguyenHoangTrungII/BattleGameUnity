using System;
using System.Collections.Generic;
using System.IO;
using Battle.Weapons;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>
    /// So vũ khí với bản JS khi chạy một mình trên thế giới mẫu: rơi, bay, cắm, vung vào tường, vào người, vào nhau, mòn, gãy, vỡ vụn. Sau
    /// từng khung mọi ô vi, vận tốc, mảnh vụn và số ngẫu nhiên phải giống hệt.
    /// </summary>
    public class WeaponGoldenTests
    {
        static WeaponCatalog _catalog;
        public static WeaponCatalog Catalog => _catalog = _catalog ?? TestKit.LoadFrozenWeapons(TestKit.LoadFrozenModel());

        public static IEnumerable<string> Names()
        {
            if (!Directory.Exists(TestKit.GoldenFolder)) yield break;
            string[] files = Directory.GetFiles(TestKit.GoldenFolder, "weapon-*.trace.gz");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string f in files) yield return Path.GetFileName(f).Replace(".trace.gz", "");
        }

        public static WeaponTrace Read(string name)
        {
            using (FileStream s = File.OpenRead(Path.Combine(TestKit.GoldenFolder, name + ".trace.gz"))) return new WeaponTrace(s);
        }

        [TestCaseSource(nameof(Names)), Category("Golden")]
        public void Replay_MatchesJavaScript(string name)
        {
            WeaponTrace t = Read(name);
            int at = t.Run(Catalog);
            Assert.IsTrue(at < 0, name + " lệch ở khung " + at + "/" + t.Frames);
        }
    }
}

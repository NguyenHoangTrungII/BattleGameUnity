using Battle.Model;
using Battle.Modes;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Module Model: nội dung JSON nạp được, và gõ sai thì báo đúng chỗ.</summary>
    public class ModelTests
    {
        [Test]
        public void ShippedContent_IsValidAndFullyUsed()
        {
            GameModel m = TestKit.LoadModel();
            int playable = 0;
            foreach (CharacterDef c in m.Characters)
                if (!c.Hidden)
                {
                    playable++;
                    Assert.IsTrue(m.KitOf(c.Element) != null, c.Key + " chưa có bộ kỹ năng");
                }
            Assert.IsTrue(playable >= 2, "cần ít nhất hai nhân vật chơi được");
            BattleEngine.Create(m);    // ElementsModule kiểm: con số nào trong kits.json không ai đọc tới thì báo lỗi
        }

        static string ErrorWhen(string file, string find, string replace)
        {
            bool touched = false;
            string Edit(string name, string text)
            {
                if (name != file) return text;
                touched = text.Contains(find);
                return text.Replace(find, replace);
            }
            string message = Assert.Throws<ContentException>(() => BattleEngine.Create(TestKit.LoadModel(Edit))).Message;
            Assert.IsTrue(touched, "bài thử không tìm thấy '" + find + "' trong " + file);
            return message;
        }

        [Test]
        public void MistypedField_IsReportedByName() =>
            StringAssert.Contains("gravty", ErrorWhen("rules", "\"crushDamage\"", "\"gravty\": 1, \"crushDamage\""));

        [Test]
        public void UnknownMaterial_IsReportedByName() =>
            StringAssert.Contains("GRANITE", ErrorWhen("arenas", "\"GRAVEL\"", "\"GRANITE\""));

        [Test]
        public void KitNumberNobodyReads_IsReportedByName() =>
            StringAssert.Contains("maxHeldd", ErrorWhen("kits", "\"tuning\": {", "\"tuning\": { \"maxHeldd\": 90, "));

        [Test]
        public void BrokenJson_IsReportedWithItsLine() =>
            StringAssert.Contains("rules.json dòng", ErrorWhen("rules", "\"crushDamage\":", "\"crushDamage\""));
    }
}

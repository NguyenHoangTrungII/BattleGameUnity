using System.Text.RegularExpressions;
using Battle.Matter;
using Battle.Model;
using Battle.Modules;
using NUnit.Framework;

namespace Battle.Tests
{
    /// <summary>Module Vật chất: chạy được một mình, không cần võ sĩ hay chiêu.</summary>
    public class MatterTests
    {
        [Test]
        public void Gravel_FallsAndKeepsItsAmount()
        {
            Engine e = TestKit.NewWorldOnly();
            var m = e.World.Resource<MatterWorld>();
            TestKit.Fill(m, 200, 100, 219, 109, Mat.Gravel);
            TestKit.Run(e, 240);
            Assert.AreEqual(200, TestKit.Count(m, Mat.Gravel));
            for (int x = 200; x < 220; x++) Assert.AreEqual(0, m.Cells.Mat[110 * GridSpec.GW + x], "sỏi còn lơ lửng ở cột " + x);
        }

        [Test]
        public void UnsupportedSlab_BecomesAFallingChunk()
        {
            Engine e = TestKit.NewWorldOnly();
            var m = e.World.Resource<MatterWorld>();
            TestKit.Fill(m, 200, 120, 240, 130, Mat.Stone);
            bool fell = false;
            for (int k = 0; k < 60 && !fell; k++)
            {
                TestKit.Run(e, 1);
                fell = m.Chunks.Pool.Count > 0;
            }
            Assert.IsTrue(fell, "tấm đá giữa trời không rơi");
            TestKit.Run(e, 300);
            Assert.AreEqual(0, m.Chunks.Pool.Count, "khối rơi xong phải nhập lại vào địa hình");
            Assert.AreEqual(0, m.Cells.Mat[125 * GridSpec.GW + 220]);
        }

        [Test]
        public void Debris_IsWhatNothingHoldsUp()
        {
            CellGrid g = TestKit.NewWorldOnly().World.Resource<MatterWorld>().Cells;
            g.Fill(100, 100, 101, 102, Mat.Stone);
            Assert.IsTrue(g.IsDebris(100, 101), "sáu ô đá giữa trời phải là vụn");
            g.Fill(150, 100, 165, 100, Mat.Stone);
            Assert.IsFalse(g.IsDebris(157, 100), "dầm mỏng dài 16 ô vẫn là dầm");
            g.Fill(200, 60, 203, 75, Mat.Gravel);
            Assert.IsTrue(g.IsDebris(201, 61), "cột sỏi đang rơi phải là vụn");
            g.Fill(250, BodyRig.Floor - 6, 260, BodyRig.Floor - 1, Mat.Gravel);
            Assert.IsFalse(g.IsDebris(255, BodyRig.Floor - 5), "đống sỏi trên nền không phải vụn");
            Assert.IsFalse(g.IsDebris(255, BodyRig.Floor), "nền đất không phải vụn");
            g.Fill(300, 190, 303, BodyRig.Floor - 1, Mat.Stone);        // tường, và một người đứng sát cạnh với sỏi đọng trên đầu
            for (int x = 304; x < 312; x++) g.Pocc[200 * GridSpec.GW + x] = 1;
            g.Fill(304, 195, 311, 199, Mat.Gravel);
            Assert.IsTrue(g.IsDebris(304, 199), "sỏi đọng trên đầu người phải là vụn, dù nó chạm tường");
            Assert.IsFalse(g.IsDebris(303, 199), "tường không phải vụn");
        }

        [Test]
        public void OverloadedColumn_Collapses()
        {
            Engine e = TestKit.NewWorldOnly("tank");                    // bể nước trên MỘT cột gỗ
            var m = e.World.Resource<MatterWorld>();
            TestKit.Run(e, 30);
            Assert.AreEqual(0, m.Chunks.Pool.Count, "bể rỗng thì cột phải chịu được");
            TestKit.Fill(m, 209, 60, 270, 143, Mat.Iron);
            int before = TestKit.Count(m, Mat.Wood);
            bool broke = false;
            for (int k = 0; k < 900 && !broke; k++)
            {
                TestKit.Run(e, 1);
                broke = m.Chunks.Pool.Count > 0;
            }
            Assert.IsTrue(broke, "chất 5.000 px sắt lên mà cột gỗ (" + before + " px) vẫn đứng");
        }

        [Test]
        public void WaterAndLava_QuenchEachOther()
        {
            Engine e = TestKit.NewWorldOnly();
            var m = e.World.Resource<MatterWorld>();
            TestKit.Fill(m, 200, 215, 214, 221, Mat.Lava);
            TestKit.Fill(m, 200, 195, 214, 208, Mat.Water);
            int lava = TestKit.Count(m, Mat.Lava);
            int water = TestKit.Count(m, Mat.Water);
            TestKit.Run(e, 300);
            Assert.IsTrue(TestKit.Count(m, Mat.Lava) < lava / 2, "dung nham không nguội");
            Assert.IsTrue(TestKit.Count(m, Mat.Water) < water, "nước không bốc hơi");
        }

        /// <summary>Lỗi của bản JS được giữ lại có chủ ý: bán kính lẻ thì không khoét đất. Cờ jsParity = false là sửa.</summary>
        [Test]
        public void FractionalCrater_DependsOnTheParityFlag()
        {
            int Dug(bool parity)
            {
                GameModel model = TestKit.LoadModel((name, text) => name != "rules" ? text
                    : Regex.Replace(text, "\"jsParity\": *(true|false)", "\"jsParity\": " + (parity ? "true" : "false")));
                Engine e = TestKit.NewWorldOnly("empty", model);
                var m = e.World.Resource<MatterWorld>();
                int before = TestKit.Count(m, Mat.Dirt);
                m.Carve(240, 224, 7.5, 5, 0, 0);
                return before - TestKit.Count(m, Mat.Dirt);
            }
            Assert.AreEqual(0, Dug(true));
            Assert.IsTrue(Dug(false) > 20, "đã tắt jsParity mà vẫn không khoét được đất");
        }
    }
}

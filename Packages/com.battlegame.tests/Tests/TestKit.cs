using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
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
using Battle.Weapons;

namespace Battle.Tests
{
    /// <summary>
    /// Đồ dùng chung của bộ kiểm thử. Cùng một mã nguồn chạy ở hai nơi: Test Runner của Unity (Window ▸ General ▸ Test Runner) và
    /// <c>dotnet run --project dotnet/Battle.Tests</c> (có sẵn lớp NUnit tối giản, không cần tải gói nào).
    /// </summary>
    static class TestKit
    {
        /// <summary>Gốc dự án, suy ra từ chỗ đặt file này.</summary>
        public static readonly string Root = FindRoot();
        /// <summary>Thư mục vết mẫu; đặt biến môi trường GOLDEN để phát lại vết vừa ghi ở chỗ khác.</summary>
        public static readonly string GoldenFolder = Environment.GetEnvironmentVariable("GOLDEN") ?? Path.Combine(Root, "dotnet", "golden");

        static readonly string[] LiveContent =
        {
            Path.Combine(Root, "Packages", "com.battlegame.model", "Resources", "Battle"),
            Path.Combine(Root, "Packages", "com.battlegame.boss", "Resources", "Battle"),
            Path.Combine(Root, "Packages", "com.battlegame.anatomy", "Resources", "Battle"),
            Path.Combine(Root, "Packages", "com.battlegame.embody", "Resources", "Battle"),
            Path.Combine(Root, "Packages", "com.battlegame.weapons", "Resources", "Battle")
        };

        static readonly string[] FrozenContent = { Path.Combine(Root, "dotnet", "golden", "content") };

        static string FindRoot([CallerFilePath] string here = "")
        {
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));
        }

        /// <summary>Nội dung game đang dùng.</summary>
        /// <param name="edit">Sửa chữ trong file trước khi nạp: (tên file, nội dung) → nội dung mới. Dùng để thử dữ liệu sai.</param>
        public static GameModel LoadModel(Func<string, string, string> edit = null) => GameModel.Load(Live(edit));

        static IContentSource Live(Func<string, string, string> edit) =>
            new EditedContent { From = new DirectoryContentSource(LiveContent), Edit = edit ?? ((name, text) => text) };

        /// <summary>Dữ liệu boss cùng bản dữ liệu game đã thêm nhân vật và trạng thái của boss.</summary>
        public static BossCatalog LoadBosses(Func<string, string, string> edit = null) => BossCatalog.Load(Live(edit), LoadModel(edit));

        public static BossCatalog LoadFrozenBosses() => BossCatalog.Load(new DirectoryContentSource(FrozenContent), LoadFrozenModel());

        public static BodyDef LoadBody(Func<string, string, string> edit = null) => BodyDef.Load(Live(edit), LoadModel(edit));
        public static BodyDef LoadFrozenBody() => BodyDef.Load(new DirectoryContentSource(FrozenContent), LoadFrozenModel());

        /// <summary>Số liệu gắn thân, nạp bằng đúng bản dữ liệu game mà engine sẽ dùng.</summary>
        public static EmbodyDef LoadEmbody(GameModel model, Func<string, string, string> edit = null) => EmbodyDef.Load(Live(edit), model);
        public static EmbodyDef LoadFrozenEmbody(GameModel model) => EmbodyDef.Load(new DirectoryContentSource(FrozenContent), model);

        public static WeaponCatalog LoadWeapons(Func<string, string, string> edit = null) =>
            WeaponCatalog.Load(Live(edit), LoadModel(edit));

        public static WeaponCatalog LoadFrozenWeapons(GameModel model) =>
            WeaponCatalog.Load(new DirectoryContentSource(FrozenContent), model);

        /// <summary>
        /// Nội dung đóng băng đúng lúc ghi các vết mẫu. Nhờ vậy cân bằng lại số trong game không làm đỏ GoldenTests: chúng chỉ canh mã.
        /// </summary>
        public static GameModel LoadFrozenModel()
        {
            return GameModel.Load(new DirectoryContentSource(FrozenContent));
        }

        sealed class EditedContent : IContentSource
        {
            public IContentSource From;
            public Func<string, string, string> Edit;
            public string Read(string name) => Edit(name, From.Read(name).Replace("\r\n", "\n"));
        }

        /// <summary>Engine đủ bộ như trong game, hạt giống cố định.</summary>
        public static Engine NewGame(int seed = 7, GameModel model = null)
        {
            Engine e = BattleEngine.Create(model ?? LoadModel());
            e.World.Resource<MatterWorld>().Random.State = seed;
            return e;
        }

        /// <summary>Như trên, thêm boss và chế độ đánh boss.</summary>
        public static Engine NewBossGame(int seed = 7, BossCatalog bosses = null)
        {
            bosses = bosses ?? LoadBosses();
            Engine e = BattleEngine.Create(bosses.Model, new BossModule(bosses), new BossFightModule());
            e.World.Resource<MatterWorld>().Random.State = seed;
            return e;
        }

        /// <summary>Game đầy đủ như người chơi thấy: thêm boss và thân giải phẫu cho mọi võ sĩ.</summary>
        public static Engine NewFullGame(int seed = 7, GameContent content = null)
        {
            Engine e = FullGame.Create(content ?? LoadGame());
            e.World.Resource<MatterWorld>().Random.State = seed;
            return e;
        }

        public static GameContent LoadGame(Func<string, string, string> edit = null) => GameContent.Load(Live(edit));

        /// <summary>Chỉ có thế giới pixel, không võ sĩ.</summary>
        public static Engine NewWorldOnly(string arena = "empty", GameModel model = null)
        {
            model = model ?? LoadModel();
            Engine e = new EngineBuilder().Add(new MatterModule(model)).Build();
            ArenaBuilder.Build(e.World.Resource<MatterWorld>(), model, arena);
            return e;
        }

        public static void Run(Engine e, int frames)
        {
            for (int k = 0; k < frames; k++)
            {
                e.Tick();
                e.World.ClearEvents();
            }
        }

        public static int Count(MatterWorld m, byte material)
        {
            int n = 0;
            foreach (byte b in m.Cells.Mat)
                if (b == material) n++;
            ComponentPool<Chunk> chunks = m.Chunks.Pool;
            for (int k = 0; k < chunks.Count; k++)
            {
                ref Chunk c = ref chunks.Get(chunks[k]);
                for (int q = 0; q < c.N; q++)
                    if (c.Mats[q] == material) n++;
            }
            for (int k = 0; k < m.Grains.Count; k++)
                if (m.Grains.Items[k].Mat == material) n++;
            return n;
        }

        public static void Fill(MatterWorld m, int x0, int y0, int x1, int y1, byte material)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) m.Cells.Set(y * GridSpec.GW + x, material);
        }

        /// <summary>Người chơi giả: cùng số thứ tự khung thì luôn bấm cùng một thứ.</summary>
        public static void Press(Engine e, int frame)
        {
            Entity me = e.World.Resource<Match>().Player;
            var elements = e.World.Resource<ElementsWorld>();
            if (me.IsNone || !elements.Inputs.Has(me)) return;
            double x = 200 + 90 * Math.Sin(frame * .031);
            double y = 190 + 30 * Math.Cos(frame * .017);
            elements.Inputs.Get(me) = new PlayerInput
            {
                PointerX = x,
                PointerY = y,
                Radius = 12,
                Left = frame / 90 % 3 == 1,
                Right = frame / 90 % 3 == 0,
                Jump = frame % 120 == 60,
                Melee = frame % 50 == 25,
                Mobility = frame % 200 == 150,
                SwapTo = frame % 600 == 599 ? frame / 600 % 5 : -1,
                FastMana = true
            };
            var commands = e.World.Resource<HandCommands>();
            int beat = frame % 80;
            HandButton button = frame / 80 % 3 == 2 ? HandButton.Secondary : HandButton.Primary;
            if (beat == 10) commands.Add(me, button, true, x, y);
            if (beat == 60) commands.Add(me, button, false, x, y);
        }
    }
}

using Battle.Bosses;
using Battle.Game;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;
using Battle.View;
using UnityEngine;

namespace Battle.Client
{
    /// <summary>
    /// Điểm nối DUY NHẤT giữa Unity và engine. Mỗi khung hình: đọc phím chuột → cho mô phỏng chạy đủ số khung 60 Hz → chép ảnh và
    /// HUD lên màn hình. Không có luật chơi nào ở đây; mọi luật nằm trong các package Battle.* không dính tới Unity.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Battle/Battle Game")]
    public sealed class BattleGame : MonoBehaviour
    {
        [Tooltip("Chế độ khi vừa vào game.")]
        [SerializeField] MatchMode startMode = MatchMode.Duel;

        [Tooltip("Hạt giống ngẫu nhiên. Cùng hạt giống + cùng thao tác = cùng một trận. 0 = mỗi lần chơi một khác.")]
        [SerializeField] int seed = 0;

        [Tooltip("Trần khung hình mỗi giây khi không bật VSync. Mô phỏng luôn chạy 60 Hz nên vẽ dày hơn nữa chỉ tốn máy.")]
        [SerializeField] int frameRateCap = 120;

        public Engine Engine { get; private set; }
        public Match Match { get; private set; }
        public GameLoop Loop { get; private set; }
        public GameContent Content { get; private set; }
        public GameModel Model => Content.Model;
        public BossCatalog Bosses => Content.Bosses;

        BattleView _view;
        Stage _stage;
        HudView _hud;
        MenuBar _menu;
        PlayerController _player;
        ForgePanel _forge;

        void Awake()
        {
            try
            {
                Content = GameContent.Load(new ResourcesContent());
                Engine = FullGame.Create(Content);
            }
            catch (ContentException e)                                  // JSON gõ sai: báo đúng chỗ sai rồi dừng hẳn
            {
                Debug.LogError("Nội dung game có lỗi. " + e.Message, this);
                enabled = false;
                return;
            }
            Application.targetFrameRate = frameRateCap;
            Engine.World.Resource<MatterWorld>().Random.State = seed != 0 ? seed : System.Environment.TickCount;

            _view = FullGame.CreateView(Engine);
            Loop = new GameLoop(Engine, _view);
            Match = Loop.Match;
            Match.Setup.Mode = startMode;
            Match.Start();

            var fonts = new Fonts();
            IDevices devices = Devices.Create();
            _stage = new Stage(transform, _view, devices);
            _hud = new HudView(_stage.HudLayer, fonts);
            _view.Hud.Meter = _hud;
            _forge = new ForgePanel(this, _view, _stage.PanelLayer, fonts);
            _player = new PlayerController(this, _view, _stage, devices, _forge);
            _menu = new MenuBar(this, _view, _stage, fonts, _player, _forge);
            Loop.BeforeTick += _player.WriteInput;
        }

        void Update()
        {
            _stage.Layout();
            _player.ReadDevices();
            Loop.Advance(Time.unscaledDeltaTime);
            _view.Draw();
            _stage.Show(_view.Canvas);
            _hud.Show(_view.Hud);
            _menu.Refresh();
            _forge.Refresh();
        }

        /// <summary>Dựng lại ván với thiết lập hiện tại. Đang tạm dừng thì chạy đúng một khung để thấy ngay sân mới.</summary>
        public void Restart()
        {
            Match.RequestRestart();
            if (Loop.Paused) Loop.Step();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) _player?.ReleaseAll();
        }

        void OnDestroy()
        {
            _forge?.Dispose();
            _stage?.Dispose();
        }
    }
}

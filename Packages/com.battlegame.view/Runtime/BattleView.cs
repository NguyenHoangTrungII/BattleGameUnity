using Battle.Elements;
using Battle.Ecs;
using Battle.Matter;
using Battle.Model;
using Battle.Modes;
using Battle.Modules;

namespace Battle.View
{
    /// <summary>
    /// CỬA VÀO của phần hiển thị: đọc trạng thái mô phỏng (không bao giờ ghi, trừ cờ "cần vẽ lại") và cho ra một tấm ảnh 960×512
    /// cùng một danh sách HUD. Client gọi <see cref="AfterTick"/> sau mỗi khung mô phỏng và <see cref="Draw"/> mỗi lần lên hình.
    /// </summary>
    public sealed class BattleView
    {
        public const int Width = 960, Height = 512, Zoom = 2;
        public readonly Canvas Canvas = new Canvas(Width, Height, Zoom);
        public readonly Hud Hud = new Hud();
        public readonly FxState Fx;
        public ViewLayer Layer;
        // ---- client báo cho phần vẽ biết
        public double PointerX, PointerY;
        public bool PointerInside;
        public SandboxTool Tool;
        public int Brush = 6;
        public bool Erasing;
        public bool Paused;
        public double Speed = 1, SimulationMs;

        readonly Engine _engine;
        readonly Match _match;
        readonly TerrainPainter _terrain;
        readonly ActorPainter _actors;
        readonly OverlayPainter _over;
        readonly HudPainter _hud;
        readonly KitOverlay[] _kits;
        readonly ViewExtension[] _extra;
        readonly Pen _pen;
        int _serial = -1;

        public BattleView(Engine engine, params ViewExtension[] extra)
        {
            _extra = extra;
            _pen = new Pen(Canvas);
            _engine = engine;
            World w = engine.World;
            var e = w.Resource<ElementsWorld>();
            _match = w.Resource<Match>();
            Fx = new FxState(w, w.Resource<GameModel>());
            _kits = KitOverlay.For(e, _match);
            _terrain = new TerrainPainter(w.Resource<MatterWorld>(), Width, Height);
            _actors = new ActorPainter(e, _match, _extra);
            _over = new OverlayPainter(e, _match, Fx, _kits);
            _hud = new HudPainter(e, _match, Fx, _kits, _extra);
        }

        public static string LayerName(ViewLayer l) => l == ViewLayer.Load ? "Tải trọng"
            : l == ViewLayer.Heat ? "Nhiệt"
            : l == ViewLayer.Tiles ? "Vùng mô phỏng"
            : l == ViewLayer.Wind ? "Lực (gió)"
            : "Thường";

        public void NextLayer() => Layer = (ViewLayer)(((int)Layer + 1) % 5);

        /// <summary>Nhận sự kiện hiển thị của khung vừa chạy rồi xoá hàng đợi.</summary>
        public void AfterTick()
        {
            bool fresh = _serial != _match.Serial;
            _serial = _match.Serial;
            if (fresh) Fx.Clear();
            Fx.Step(Engine.TickSeconds);
            foreach (ViewExtension x in _extra) x.AfterTick(Engine.TickSeconds, fresh);
            _engine.World.ClearEvents();
        }

        public void Draw()
        {
            int frame = _engine.Clock.Frame;
            foreach (KitOverlay k in _kits) k?.At(frame);
            Canvas.OffsetX = Fx.Shake > 0 ? Numerics.DMath.Round((Fx.Next() - .5) * Fx.Shake) : 0;
            Canvas.OffsetY = Fx.Shake > 0 ? Numerics.DMath.Round((Fx.Next() - .5) * Fx.Shake) : 0;
            _terrain.Draw(Canvas, frame, Layer);
            if (Layer == ViewLayer.Tiles) _over.Tiles(Canvas);
            _over.Shots(Canvas);
            if (Layer == ViewLayer.Wind) _over.Wind(Canvas);
            foreach (ViewExtension x in _extra) x.DrawUnder(_pen, frame);
            _actors.Draw(Canvas, _pen, frame);
            _over.Sparks(Canvas);
            if (_match.Setup.Mode == MatchMode.Sandbox && PointerInside && Tool != null)
                _over.Brush(Canvas, Tool, Brush, PointerX, PointerY, Erasing);
            _over.Rings(Canvas);
            _over.Grips(Canvas, frame);
            _over.Hands(Canvas, PointerInside);
            foreach (ViewExtension x in _extra) x.DrawOver(_pen, frame, PointerInside);
            _over.Punches(Canvas);
            Canvas.OffsetX = Canvas.OffsetY = 0;
            Hud.Clear();
            _hud.Draw(Hud, this, Zoom);
        }
    }
}

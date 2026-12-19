using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Embody;
using Battle.Matter;
using Battle.Modules;
using Battle.State;
using Battle.Weapons;

namespace Battle.Wield
{
    /// <summary>
    /// MODULE VŨ KHÍ TRONG TRẬN — đặt engine vũ khí vào thế giới pixel và vào tay các cơ thể: nhặt, vung, đâm, ném, rút ra khỏi tường. Hai
    /// engine Weapons và Anatomy không biết nhau, chỉ gặp nhau ở đây. Bỏ module này thì game chạy như cũ, không có vũ khí.
    /// </summary>
    public sealed class WieldModule : IEngineModule
    {
        /// <summary>Vũ khí đọc trước cơ thể (tay phải trỏ được tới nó), phần "đang ở trong tay ai" đọc sau.</summary>
        const int WeaponsOrder = 74, CarryOrder = 76, SupplyOrder = 77;
        /// <summary>Vũ khí rời bước sau khi cả thế giới pixel đã bước xong.</summary>
        const int AfterMatter = 100;
        /// <summary>Ván mới dựng xong, võ sĩ đã có thân.</summary>
        const int AfterBodies = -5;
        readonly WeaponCatalog _catalog;
        public WieldModule(WeaponCatalog catalog) { _catalog = catalog; }
        public string Name => "wield";
        public IReadOnlyList<string> Requires { get; } = new[] { "embody" };

        public void Install(ModuleContext ctx)
        {
            var bodies = ctx.Resource<EmbodyWorld>();
            if (bodies.Actors.Model.Materials != _catalog.Model.Materials)
                throw new InvalidOperationException("WeaponCatalog phải được nạp bằng đúng bản dữ liệu game mà engine đang dùng");
            WieldWorld w = ctx.Provide(new WieldWorld(ctx.World, bodies, _catalog));
            ctx.Provide(w.Weapons);
            ctx.AddSystem(Phase.Command, new SupplySystem(w), AfterBodies);
            ctx.AddSystem(Phase.Commit, new WeaponSystem(w), AfterMatter);
            var refs = ctx.Resource<StateRefs>();
            ctx.AddState(WeaponsOrder, new WeaponSection(w, refs));
            ctx.AddState(CarryOrder, new CarrySection(w));
            ctx.AddState(SupplyOrder, new SupplySection(w));
        }
    }

    /// <summary>Đầu ván: rải vũ khí ra sân nếu thiết lập muốn thế.</summary>
    sealed class SupplySystem : ISystem
    {
        readonly WieldWorld _w;
        public SupplySystem(WieldWorld w) { _w = w; }
        public void Update(in Tick tick) => _w.Restock();
    }

    sealed class WeaponSystem : ISystem
    {
        readonly WieldWorld _w;
        public WeaponSystem(WieldWorld w) { _w = w; }
        public void Update(in Tick tick) => _w.Weapons.Step(tick.Dt);
    }

    sealed class WeaponSection : IStateSection
    {
        readonly WieldWorld _w;
        readonly StateRefs _refs;

        public WeaponSection(WieldWorld w, StateRefs refs)
        {
            _w = w;
            _refs = refs;
        }

        public string Name => "weapons";
        public void Write(StateWriter w) => _w.Weapons.Sync(new StateSync(w), _refs.Body);
        public void Read(StateReader r) => _w.Weapons.Sync(new StateSync(r), _refs.Body);
    }

    sealed class CarrySection : IStateSection
    {
        readonly WieldWorld _w;
        public CarrySection(WieldWorld w) { _w = w; }
        public string Name => "wield";
        public void Write(StateWriter w) => _w.SyncCarries(new StateSync(w));
        public void Read(StateReader r) => _w.SyncCarries(new StateSync(r));
    }

    sealed class SupplySection : IStateSection
    {
        readonly WieldWorld _w;
        public SupplySection(WieldWorld w) { _w = w; }
        public string Name => "supply";
        public void Write(StateWriter w) => _w.SyncSupply(new StateSync(w));
        public void Read(StateReader r) => _w.SyncSupply(new StateSync(r));
    }
}

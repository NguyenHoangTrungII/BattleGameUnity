using System;
using System.Collections.Generic;
using Battle.Ecs;
using Battle.Model;
using Battle.Modules;

namespace Battle.Matter
{
    /// <summary>
    /// MODULE VẬT CHẤT — thế giới pixel: lưới, hạt bay, khối rắn, gió, nhiệt, phản ứng, kết cấu.
    /// Chạy được một mình. Tầng trên cài <see cref="MatterPorts"/> để có võ sĩ, chiêu, luật.
    /// </summary>
    public sealed class MatterModule : IEngineModule
    {
        readonly GameModel _model;
        public MatterModule(GameModel model) { _model = model; }
        public string Name => "matter";
        public IReadOnlyList<string> Requires => Array.Empty<string>();

        public void Install(ModuleContext ctx)
        {
            ctx.Provide(_model);
            MatterWorld m = ctx.Provide(new MatterWorld(ctx.World, _model));
            StateRefs refs = ctx.Provide(new StateRefs(m));
            ctx.Provide(m.Ports);
            ctx.Provide(m.Fx);
            ctx.Provide(m.Stats);

            ctx.AddSystem(Phase.Ability, new OccupancySystem(m), 1000);    // sau khi mọi tay đã xong việc
            ctx.AddSystem(Phase.Field, new WindCellSystem(m), FieldOrder.OnCells);
            ctx.AddSystem(Phase.Field, new WindGrainSystem(m), FieldOrder.OnGrains);
            ctx.AddSystem(Phase.Field, new WindBodySystem(m), FieldOrder.OnBodies);
            ctx.AddSystem(Phase.Field, new WindChunkSystem(m), FieldOrder.OnChunks);
            ctx.AddSystem(Phase.Field, new WindDecaySystem(m), FieldOrder.Decay);
            ctx.AddSystem(Phase.Rigid, new ChunkSystem(m));
            ctx.AddSystem(Phase.Rigid, new OccupancySystem(m), 1000);    // khối vừa đẩy/chở thân đi
            ctx.AddSystem(Phase.Grain, new GrainSystem(m));
            ctx.AddSystem(Phase.Cell, new CellSystem(m));
            ctx.AddSystem(Phase.Structure, new StructureSystem(m));
            ctx.AddSystem(Phase.Commit, new SettleSystem(m));

            ctx.AddState(StateOrder.Clock, new ClockSection(m, ctx.Resource<SimClock>()));
            ctx.AddState(StateOrder.Cells, new CellsSection(m));
            ctx.AddState(StateOrder.Chunks, new ChunksSection(m, refs));
            ctx.AddState(StateOrder.Force, new ForceSection(m));
            ctx.AddState(StateOrder.Grains, new GrainsSection(m, refs));
        }
    }
}

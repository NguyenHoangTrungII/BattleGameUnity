using System;

namespace Battle.Model
{
    public enum SandboxToolKind { Pour, Erase, Heat, Weight, Dummy }

    /// <summary>Một công cụ của Sandbox. Pour: tô/rót vật chất · Weight: thả một khối nặng · Dummy: đặt bia tập.</summary>
    public sealed class SandboxTool
    {
        public string Key, Name;
        public SandboxToolKind Kind;
        public byte Material;
        public int Color;
    }

    /// <summary>Luật của các chế độ chơi (modes.json): ai đứng đâu, màu chỗ ngồi, giới hạn giờ, nghỉ bao lâu giữa hai ván.</summary>
    public sealed class ModeRules
    {
        public int[] SlotColors, TeamColors;
        public double DuelPlayerX, DuelFoeX, DuelDummyX, DuelRestartSeconds;
        public double[] DuelThreeX = Array.Empty<double>();
        public double[] ArenaX, ArenaFace;
        public double ArenaMaxSeconds, ArenaRestartSeconds;
        public SandboxTool[] Tools = Array.Empty<SandboxTool>();
    }
}

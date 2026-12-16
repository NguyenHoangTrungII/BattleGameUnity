using System;
using Battle.Actors;
using Battle.Ecs;
using Battle.Fx;
using Battle.Matter;
using Battle.Model;
using Battle.Numerics;
using Battle.State;

namespace Battle.Elements
{
    /// <summary>Từ tâm người tới tay: khoảng cách và hướng.</summary>
    public struct Aim { public double Px, Py, Dx, Dy, D, Ux, Uy; }

    /// <summary>Aim + hộp phía trước mặt mà đòn cận chiến quét qua.</summary>
    public struct MeleeFrame
    {
        public Aim Aim;
        public double X0, Y0, X1, Y1;
        public double Cx => (X0 + X1) / 2;
    }

    /// <summary>Lúc tay buông: vẩy nhanh cỡ nào, bị đánh bật hay tự thả, và bao nhiêu hạt mỗi chất vừa bay đi.</summary>
    public struct Release
    {
        public double Vx, Vy, Speed, ThrowMul;
        public bool Interrupted;
        public int[] Flung;
    }

    /// <summary>Thứ đang lao vào bot.</summary>
    public struct Threat
    {
        public bool Any, IsChunk;
        public double X, Y, Distance;
    }

    public struct BotView
    {
        public double Px, Py, Ox, Oy, Distance, Reach;
        public int Dir;
        public Entity Foe;
        public Threat Threat;
    }

    /// <summary>
    /// BỘ KỸ NĂNG của một hệ: mỗi nút làm gì, và bot dùng nó ra sao. Cơ chế viết ở lớp con, con số nằm trong kits.json.
    /// Thêm hệ mới = một lớp con + một mục trong kits.json + một dòng đăng ký ở ElementsModule.
    /// </summary>
    public abstract class ElementKit
    {
        public readonly Element Element;
        public readonly KitDef Def;
        protected readonly ElementsWorld E;
        protected readonly ActorWorld A;
        protected readonly MatterWorld M;
        protected readonly CellGrid G;
        protected readonly SimRandom Rnd;
        protected readonly FxEmitter Fx;
        protected readonly Effects Do;
        protected readonly HandOps Hands;
        protected readonly BotOps Bot;

        protected ElementKit(ElementsWorld e, Element element)
        {
            E = e;
            Element = element;
            Def = e.Model.KitOf(element) ?? throw new ContentException("kits.json", "thiếu kit của hệ " + element);
            A = e.Actors;
            M = e.Matter;
            G = M.Cells;
            Rnd = M.Random;
            Fx = M.Fx;
            Do = A.Effects;
            Hands = e.Hands;
            Bot = e.Bots;
        }

        // ---- vòng đời
        /// <summary>Gắn component riêng của hệ khi nhân vật cầm kit này; gỡ khi đổi sang hệ khác.</summary>
        public abstract void Attach(Entity p);
        public abstract void Detach(Entity p);
        /// <summary>Bị đánh bật khỏi thế: xoá mọi thứ đang tích.</summary>
        public abstract void Reset(Entity p);
        public abstract void WriteState(StateWriter w, Entity p);
        public abstract void ReadState(StateReader r, Entity p);

        // ---- nút bấm
        public virtual void PrimaryDown(Entity p, ref Hand h) { }
        /// <summary>Trả về true nếu cú bấm đã dùng xong (không chuyển sang giữ).</summary>
        public virtual bool SecondaryDown(Entity p, ref Hand h) => false;
        public virtual void SecondaryUp(Entity p, ref Hand h, bool live) { }
        /// <summary>Chạy mỗi khung.</summary>
        public virtual void Hold(Entity p, ref Hand h, in Tick tick) { }
        public virtual void LetGo(Entity p, ref Hand h, in Release g) { }
        public virtual void Melee(Entity p, ref Hand h, in MeleeFrame m) { }
        public virtual void Mobility(Entity p, ref Hand h, in Aim m) { }

        // ---- vật đang cầm
        /// <summary>Trả về true nếu kit tự giải quyết khối đang cầm khi buông tay.</summary>
        public virtual bool KeepChunkOnLetGo(Entity p, ref Hand h, in Release g) => false;
        /// <summary>Vẫn lái hạt này dù không giữ nút trái.</summary>
        public virtual bool HoldsGrain(Entity p, in Grain g) => false;
        /// <summary>Hạt này không bay đi khi buông tay.</summary>
        public virtual bool KeepGrainOnLetGo(Entity p, in Grain g) => false;

        /// <summary>Chỗ riêng cho hạt; false = theo dải tay như thường.</summary>
        public virtual bool GrainTarget(Entity p, in Grain g, int frame, out double x, out double y)
        {
            x = y = 0;
            return false;
        }

        /// <summary>Một khối vừa vỡ hoặc đáp đất: bỏ mọi tham chiếu tới nó.</summary>
        public virtual void ChunkGone(Entity chunk) { }

        // ---- bot
        /// <summary>Cơ hội tốt: áp sát là đánh ngay.</summary>
        public virtual bool BotEager(Entity p, Entity foe) => false;
        /// <summary>Phản xạ khi đang rảnh (đỡ, chụp, phản đòn). True = đã hành động.</summary>
        public virtual bool BotReact(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick) => false;
        public virtual void BotChoose(Entity p, ref Hand h, ref BotMind a, in BotView c, double roll, in Tick tick) { }
        public virtual void BotRun(Entity p, ref Hand h, ref BotMind a, in BotView c, in Tick tick) { }
        /// <summary>Sắp thua giằng co thì bot có cách phá thế không.</summary>
        public virtual bool BotBreaksTug => false;
        public virtual void BotLosingTug(Entity p) { }

        // ---- tiện ích cho lớp con
        protected static double Clamp(double v, double a, double b) => DMath.Clamp(v, a, b);
        protected ref Body BodyOf(Entity p) => ref A.Bodies.Get(p);
        protected ref Energy EnergyOf(Entity p) => ref A.Energies.Get(p);
        protected ref Motor MotorOf(Entity p) => ref A.Motors.Get(p);
        protected int FrameNow => E.Clock.Frame;
    }
}

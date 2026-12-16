using Battle.Ecs;
using Battle.Matter;
using Battle.Model;

namespace Battle.Actors
{
    /// <summary>Cổng bàn tay: khi bị đánh bật khỏi thế thì buông mọi thứ đang cầm. Module Elements cài.</summary>
    public interface IHandPort { void KnockedLoose(Entity actor); }
    class DefaultHandPort : IHandPort { public void KnockedLoose(Entity actor) { } }

    /// <summary>Sát thương đang được tính, bên lái có thể sửa trước khi trừ máu.</summary>
    public struct HitResult
    {
        public double Damage, Knock;
        public bool CanStun;
    }

    /// <summary>Hợp đồng cho engine thân thể ghép thêm. Trả về false = "việc này để Actors lo như võ sĩ thường".</summary>
    public interface IActorDriver
    {
        /// <summary>Lo trọn khung của nhân vật (boss). True thì Actors không làm gì thêm cho khung này.</summary>
        bool UpdateAll(Entity e, in Tick tick);
        /// <summary>Chỉ lo chuyển động (thân giải phẫu).</summary>
        bool Move(Entity e, in Tick tick, in MoveIntent intent, bool canAct);
        void TakeHit(Entity e, in Blow blow, ref HitResult result);
        void TakeChip(Entity e, Element element, ref double damage);
        void AfterHit(Entity e, in Blow blow, double damage, Element element);
        /// <summary>Nhân vật gục hoặc bị gỡ khỏi trận.</summary>
        void Release(Entity e);
    }

    /// <summary>Việc riêng mỗi khung của một trạng thái do module khác thêm vào (ví dụ bị bọc kén).</summary>
    public interface IStatusTick { void Tick(Entity e, ref StatusSet s, in Tick tick); }

    public sealed class ActorPorts
    {
        public IHandPort Hand = new DefaultHandPort();
        /// <summary>Đánh theo mã trạng thái.</summary>
        public readonly IStatusTick[] StatusTicks = new IStatusTick[GameModel.MaxStatuses];
    }

    /// <summary>
    /// Các bước có sẵn của một võ sĩ, cho engine lái trọn khung (boss) gọi lại: hồi chỉ số, đếm trạng thái, đi và va chạm, chạm môi trường.
    /// </summary>
    public sealed class ActorSteps
    {
        internal IEntityStage Recover, Status, Collide, Ground;
        public void Regen(Entity e, in Tick tick) => Recover.Run(e, tick);
        public void TickStatuses(Entity e, in Tick tick) => Status.Run(e, tick);
        public void MoveBody(Entity e, in Tick tick) => Collide.Run(e, tick);
        public void TouchGround(Entity e, in Tick tick) => Ground.Run(e, tick);
    }

    /// <summary>Đang đánh hay đang nghỉ giữa hai hiệp. Ngoài lúc đánh thì không ai mất máu, không chiêu nào chạy.</summary>
    public sealed class Bout { public bool Fighting = true; }
}

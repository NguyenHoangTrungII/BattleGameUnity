using Battle.Ecs;

namespace Battle.View
{
    /// <summary>
    /// Phần hiển thị của một module ghép thêm (boss, cơ thể, vũ khí…). Đưa vào lúc tạo <see cref="BattleView"/>; view gọi lại ở
    /// đúng lớp vẽ. Chỉ viết đè những hàm cần dùng.
    /// </summary>
    public abstract class ViewExtension
    {
        /// <summary>
        /// Sau mỗi khung mô phỏng: nhận sự kiện hiển thị của module mình. fresh = vừa sang ván mới, xoá hiệu ứng của ván cũ.
        /// </summary>
        public virtual void AfterTick(double dt, bool fresh) { }
        /// <summary>Vẽ dưới chân mọi nhân vật (vật rơi trên đất…).</summary>
        public virtual void DrawUnder(Pen pen, int frame) { }
        /// <summary>Tự vẽ nhân vật này thay cho hình võ sĩ. False = để view vẽ như thường.</summary>
        public virtual bool DrawActor(Pen pen, Entity actor, int frame) => false;
        /// <summary>Vẽ đè lên mọi nhân vật (tay người lái, vùng ngắm…).</summary>
        public virtual void DrawOver(Pen pen, int frame, bool pointerInside) { }
        /// <summary>Tự lo thẻ máu của nhân vật này, mép phải ở <paramref name="right"/>. False = để view vẽ như thường.</summary>
        public virtual bool DrawCard(Hud hud, Entity actor, double right, double y) => false;
        /// <summary>Thẻ bên trái khi người chơi không cầm võ sĩ nào (đang lái boss), và dòng nhắc phím ("" = mặc định).</summary>
        public virtual string DrawPilot(Hud hud, BattleView view) => "";
        /// <summary>
        /// Thêm vào HUD: chữ nổi, bảng riêng. Trả về dòng nhắc phím thay cho dòng mặc định của người chơi ("" = giữ nguyên).
        /// </summary>
        public virtual string DrawHud(Hud hud, BattleView view) => "";
    }
}

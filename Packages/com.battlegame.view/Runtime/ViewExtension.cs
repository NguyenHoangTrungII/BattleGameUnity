using Battle.Ecs;

namespace Battle.View
{
    /// <summary>
    /// Phần hiển thị của một module ghép thêm (boss, vũ khí…). Đưa vào lúc tạo <see cref="BattleView"/>; view gọi lại ở đúng lớp vẽ.
    /// </summary>
    public interface IViewExtension
    {
        /// <summary>Tự vẽ nhân vật này thay cho hình võ sĩ. False = để view vẽ như thường.</summary>
        bool DrawActor(Pen pen, Entity actor, int frame);
        /// <summary>Vẽ đè lên mọi nhân vật (tay người lái, vùng ngắm…).</summary>
        void DrawOver(Pen pen, int frame, bool pointerInside);
        /// <summary>Tự lo thẻ máu của nhân vật này, mép phải ở <paramref name="right"/>. False = để view vẽ như thường.</summary>
        bool DrawCard(Hud hud, Entity actor, double right, double y);
        /// <summary>Thẻ bên trái khi người chơi không cầm võ sĩ nào (đang lái boss), và dòng nhắc phím ("" = mặc định).</summary>
        string DrawPilot(Hud hud, BattleView view);
    }
}

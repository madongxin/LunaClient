using Luna.UI;
using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// 战斗 HUD 引导宿主（向后兼容原有挂载入口）：
    /// 正式玩家界面已全面升级至 FANTASTIC UI uGUI（LunaGameHud + LunaWorldOverlay），
    /// 避免出现旧 IMGUI 与新 uGUI 两套 HUD 重叠。
    /// </summary>
    public sealed class CombatHud : MonoBehaviour
    {
        void OnEnable()
        {
            LunaUiRoot.Ensure();
            LunaGameHud.Ensure();
            LunaWorldOverlay.Ensure();
        }
    }
}

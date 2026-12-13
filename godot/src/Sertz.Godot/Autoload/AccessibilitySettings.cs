using Godot;
using Sertz.Core.Combat;

namespace Sertz.Godot.Autoload;

/// <summary>
/// 접근성 설정 Autoload: 화면 흔들림 강도, 섬광 강도, 히트스톱 온/오프.
/// 모든 전투 연출은 이 노드의 Config를 거쳐 출력된다.
/// </summary>
public partial class AccessibilitySettings : Node
{
    public static AccessibilitySettings? Instance { get; private set; }

    [Signal]
    public delegate void SettingsChangedEventHandler();

    public double ScreenShakeScale { get; private set; } = 1.0;
    public double FlashIntensityScale { get; private set; } = 1.0;
    public bool HitstopEnabled { get; private set; } = true;

    public AccessibilityConfig Current => new(ScreenShakeScale, FlashIntensityScale, HitstopEnabled);

    public override void _EnterTree()
    {
        Instance = this;
    }

    public void Apply(double shakeScale, double flashScale, bool hitstopEnabled)
    {
        ScreenShakeScale = Math.Clamp(shakeScale, 0.0, 1.0);
        FlashIntensityScale = Math.Clamp(flashScale, 0.0, 1.0);
        HitstopEnabled = hitstopEnabled;
        EmitSignal(SignalName.SettingsChanged);
    }
}

using Godot;
using Sertz.Core.Relics;

namespace Sertz.Godot.Autoload;

/// <summary>
/// 런 단위 진행 상태(보유 유물, 현재 웨이브, 빌드 프로필, 시드)를 보관하는 Autoload.
/// 자동사냥·숙제·가챠·광고·유료재화 상태를 일절 두지 않는다.
/// </summary>
public partial class GameState : Node
{
    public static GameState? Instance { get; private set; }

    [Signal]
    public delegate void RelicProfileUpdatedEventHandler();

    [Signal]
    public delegate void SynergyTriggeredEventHandler(string displayName, string subtitle, int bonusDamage);

    [Signal]
    public delegate void WaveChangedEventHandler(int waveNumber, string waveTitle);

    public int RunSeed { get; private set; } = 20261213;
    public int CurrentWave { get; private set; } = 1;
    public List<RelicDefinition> EquippedRelics { get; } = [];
    public RelicBuildProfile BuildProfile { get; private set; } = RelicCatalog.BuildProfile([]);

    public override void _EnterTree()
    {
        Instance = this;
    }

    public void StartNewRun(int? seed = null)
    {
        RunSeed = seed ?? (int)(Time.GetUnixTimeFromSystem() % int.MaxValue);
        CurrentWave = 1;
        EquippedRelics.Clear();
        BuildProfile = RelicCatalog.BuildProfile(EquippedRelics);
        EmitSignal(SignalName.RelicProfileUpdated);
        EmitSignal(SignalName.WaveChanged, CurrentWave, "에델리오나 외곽 — 사념체 습격");
    }

    public void AdvanceWave(int waveNumber, string title)
    {
        CurrentWave = waveNumber;
        EmitSignal(SignalName.WaveChanged, CurrentWave, title);
    }

    public void EquipRelic(RelicDefinition relic)
    {
        if (EquippedRelics.Any(r => r.Id == relic.Id)) return;
        EquippedRelics.Add(relic);
        BuildProfile = RelicCatalog.BuildProfile(EquippedRelics);
        EmitSignal(SignalName.RelicProfileUpdated);
    }

    public void NotifySynergy(string displayName, string subtitle, int bonusDamage)
    {
        EmitSignal(SignalName.SynergyTriggered, displayName, subtitle, bonusDamage);
    }
}

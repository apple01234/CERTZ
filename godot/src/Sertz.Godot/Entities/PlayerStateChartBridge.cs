using Godot;
using GodotStateCharts;
using Sertz.Core.Combat;

namespace Sertz.Godot.Entities;

/// <summary>
/// 주인공 하루(HaruPlayer2D)의 전투 상태와 GodotStateCharts를 연결하는 직교 HFSM 브리지.
/// - ActionRegion: Idle / Move / Attack / Dodge / Stagger / Defeated
/// - StanceRegion: Swordsman / Berserker
/// - Expression Properties(hp_ratio, sword_aura, resonance, shield, combo_step, berserker, just_dodged)를
///   실시간 동기화해 Godot 에디터 디버거 및 외부 VFX·오디오 트리거에서 바로 구독할 수 있게 한다.
/// </summary>
public sealed class PlayerStateChartBridge
{
    private const string StateChartScriptPath = "res://addons/godot_state_charts/state_chart.gd";
    private const string ParallelStateScriptPath = "res://addons/godot_state_charts/parallel_state.gd";
    private const string CompoundStateScriptPath = "res://addons/godot_state_charts/compound_state.gd";
    private const string AtomicStateScriptPath = "res://addons/godot_state_charts/atomic_state.gd";
    private const string TransitionScriptPath = "res://addons/godot_state_charts/transition.gd";

    private readonly StateChart _chart;
    private string _lastAction = "Idle";
    private bool _lastBerserker;
    private bool _defeated;
    private bool _dodgePulse;
    private (double Hp, double Aura, double Resonance, int Shield, int Combo, bool Rage)? _snapshot;

    public string ActiveActionState => _defeated ? "Defeated" : _lastAction;
    public string ActiveStanceState => _lastBerserker ? "Berserker" : "Swordsman";

    private PlayerStateChartBridge(StateChart chart)
    {
        _chart = chart;
    }

    public static PlayerStateChartBridge? Attach(Node playerNode)
    {
        if (!ResourceLoader.Exists(StateChartScriptPath)
            || !ResourceLoader.Exists(ParallelStateScriptPath)
            || !ResourceLoader.Exists(CompoundStateScriptPath)
            || !ResourceLoader.Exists(AtomicStateScriptPath)
            || !ResourceLoader.Exists(TransitionScriptPath))
        {
            return null;
        }

        var existing = playerNode.GetNodeOrNull("PlayerStateChart");
        if (existing is not null)
        {
            return new PlayerStateChartBridge(StateChart.Of(existing));
        }

        var chartScript = ResourceLoader.Load<GDScript>(StateChartScriptPath);
        var parallelScript = ResourceLoader.Load<GDScript>(ParallelStateScriptPath);
        var compoundScript = ResourceLoader.Load<GDScript>(CompoundStateScriptPath);
        var atomicScript = ResourceLoader.Load<GDScript>(AtomicStateScriptPath);
        var transitionScript = ResourceLoader.Load<GDScript>(TransitionScriptPath);

        if (chartScript is null || parallelScript is null || compoundScript is null
            || atomicScript is null || transitionScript is null)
        {
            return null;
        }

        var chartNode = CreateScriptNode("PlayerStateChart", chartScript);
        var rootParallel = CreateScriptNode("HaruRoot", parallelScript);
        chartNode.AddChild(rootParallel);

        // 1) Action Region
        var actionRegion = CreateScriptNode("ActionRegion", compoundScript);
        actionRegion.Set("initial_state", new NodePath("Idle"));

        string[] actions = ["Idle", "Move", "Attack", "Dodge", "Stagger", "Defeated"];
        var actionNodes = new Dictionary<string, Node>(actions.Length);
        foreach (string stateName in actions)
        {
            var sNode = CreateScriptNode(stateName, atomicScript);
            actionNodes[stateName] = sNode;
            actionRegion.AddChild(sNode);
        }

        foreach (var (fromName, fromNode) in actionNodes)
        {
            if (fromName == "Defeated")
            {
                AddTransition(fromNode, transitionScript, "Revive", "../../Idle", "player_revived");
                continue;
            }
            foreach (string toName in actions)
            {
                if (fromName == toName) continue;
                AddTransition(fromNode, transitionScript, $"To{toName}", $"../../{toName}", ActionEvent(toName));
            }
        }
        rootParallel.AddChild(actionRegion);

        // 2) Stance Region (Swordsman <-> Berserker)
        var stanceRegion = CreateScriptNode("StanceRegion", compoundScript);
        stanceRegion.Set("initial_state", new NodePath("Swordsman"));
        var swordsman = CreateScriptNode("Swordsman", atomicScript);
        var berserker = CreateScriptNode("Berserker", atomicScript);
        AddTransition(swordsman, transitionScript, "ToBerserker", "../../Berserker", "stance_berserker");
        AddTransition(berserker, transitionScript, "ToSwordsman", "../../Swordsman", "stance_swordsman");
        stanceRegion.AddChild(swordsman);
        stanceRegion.AddChild(berserker);
        rootParallel.AddChild(stanceRegion);

        playerNode.AddChild(chartNode);

        var wrapper = StateChart.Of(chartNode);
        wrapper.SetExpressionProperty("hp_ratio", 1.0);
        wrapper.SetExpressionProperty("sword_aura", 0.0);
        wrapper.SetExpressionProperty("resonance", 0.0);
        wrapper.SetExpressionProperty("shield", 0);
        wrapper.SetExpressionProperty("combo_step", 0);
        wrapper.SetExpressionProperty("berserker", false);
        wrapper.SetExpressionProperty("just_dodged", false);
        return new PlayerStateChartBridge(wrapper);
    }

    public void Sync(
        CombatPhase combatPhase,
        bool isMoving,
        bool berserkerActive,
        double hpRatio,
        double swordAura,
        double resonance,
        int shield,
        int comboStep)
    {
        if (_defeated) return;

        if (_dodgePulse)
        {
            _chart.SetExpressionProperty("just_dodged", false);
            _dodgePulse = false;
        }
        // Avoid crossing the C# / GDScript boundary for unchanged values on every physics tick.
        var previous = _snapshot;
        if (previous?.Hp != hpRatio) _chart.SetExpressionProperty("hp_ratio", Math.Clamp(hpRatio, 0.0, 1.0));
        if (previous?.Aura != swordAura) _chart.SetExpressionProperty("sword_aura", swordAura);
        if (previous?.Resonance != resonance) _chart.SetExpressionProperty("resonance", resonance);
        if (previous?.Shield != shield) _chart.SetExpressionProperty("shield", shield);
        if (previous?.Combo != comboStep) _chart.SetExpressionProperty("combo_step", comboStep);
        if (previous?.Rage != berserkerActive) _chart.SetExpressionProperty("berserker", berserkerActive);
        _snapshot = (hpRatio, swordAura, resonance, shield, comboStep, berserkerActive);

        if (berserkerActive != _lastBerserker)
        {
            _lastBerserker = berserkerActive;
            _chart.SendEvent(berserkerActive ? "stance_berserker" : "stance_swordsman");
        }

        string nextAction = combatPhase switch
        {
            CombatPhase.Dashing => "Dodge",
            CombatPhase.Staggered => "Stagger",
            CombatPhase.AttackStartup or CombatPhase.AttackActive or CombatPhase.AttackRecovery => "Attack",
            _ => isMoving ? "Move" : "Idle",
        };

        if (nextAction != _lastAction)
        {
            _lastAction = nextAction;
            _chart.SendEvent(ActionEvent(nextAction));
        }
    }

    public void NotifyPerfectDodge()
    {
        if (_defeated) return;
        _chart.SetExpressionProperty("just_dodged", true);
        _dodgePulse = true;
    }

    public void NotifyDefeated()
    {
        if (_defeated) return;
        _defeated = true;
        _chart.SetExpressionProperty("hp_ratio", 0.0);
        _chart.SendEvent(ActionEvent("Defeated"));
    }

    public void NotifyRevived()
    {
        if (!_defeated) return;
        _defeated = false;
        _lastAction = "Idle";
        _snapshot = null;
        _chart.SendEvent("player_revived");
    }

    private static Node CreateScriptNode(string name, GDScript script)
    {
        var node = new Node { Name = name };
        node.SetScript(script);
        return node;
    }

    private static void AddTransition(Node fromState, GDScript transitionScript, string name, string targetPath, string eventName)
    {
        var tr = CreateScriptNode(name, transitionScript);
        tr.Set("to", new NodePath(targetPath));
        tr.Set("event", new StringName(eventName));
        fromState.AddChild(tr);
    }

    private static string ActionEvent(string stateName) => stateName switch
    {
        "Move" => "player_move",
        "Attack" => "player_attack",
        "Dodge" => "player_dodge",
        "Stagger" => "player_stagger",
        "Defeated" => "player_defeated",
        _ => "player_idle",
    };
}

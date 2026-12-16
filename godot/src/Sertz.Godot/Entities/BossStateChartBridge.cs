using Godot;
using GodotStateCharts;

namespace Sertz.Godot.Entities;

/// <summary>
/// SERTZ 보스(BossDio2D, StoryBoss2D)와 GodotStateCharts 플러그인을 연결하는 HFSM 브리지.
/// - ParallelState("BossRoot") 하위에 PhaseRegion(Phase1/2/3/Defeated)과
///   ActionRegion(Chase/Telegraph/Executing/CounterWindow/PhaseTransition)을 직교 구성한다.
/// - Sertz.Core.Ai의 결정론적 전투 틱 결과를 StateChart 이벤트 및 Expression Property로 동기화해
///   Godot 에디터 StateChart 디버거 및 외부 VFX/오디오/Beehave 확장에서 즉시 구독할 수 있게 한다.
/// </summary>
public sealed class BossStateChartBridge
{
    private const string StateChartScriptPath = "res://addons/godot_state_charts/state_chart.gd";
    private const string ParallelStateScriptPath = "res://addons/godot_state_charts/parallel_state.gd";
    private const string CompoundStateScriptPath = "res://addons/godot_state_charts/compound_state.gd";
    private const string AtomicStateScriptPath = "res://addons/godot_state_charts/atomic_state.gd";
    private const string TransitionScriptPath = "res://addons/godot_state_charts/transition.gd";

    private readonly StateChart _chart;
    private int _lastPhase = 1;
    private string _lastAction = "Chase";
    private bool _defeated;

    public int ActivePhase => _lastPhase;
    public string ActiveActionState => _defeated ? "Defeated" : _lastAction;

    private BossStateChartBridge(StateChart chart)
    {
        _chart = chart;
    }

    public static BossStateChartBridge? Attach(Node bossNode)
    {
        if (!ResourceLoader.Exists(StateChartScriptPath)
            || !ResourceLoader.Exists(ParallelStateScriptPath)
            || !ResourceLoader.Exists(CompoundStateScriptPath)
            || !ResourceLoader.Exists(AtomicStateScriptPath)
            || !ResourceLoader.Exists(TransitionScriptPath))
        {
            return null;
        }

        var existing = bossNode.GetNodeOrNull("BossStateChart");
        if (existing is not null)
        {
            return new BossStateChartBridge(StateChart.Of(existing));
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

        var chartNode = CreateScriptNode("BossStateChart", chartScript);
        var rootParallel = CreateScriptNode("BossRoot", parallelScript);
        chartNode.AddChild(rootParallel);

        // 1) Phase Region (Phase1 -> Phase2 -> Phase3 -> Defeated)
        var phaseRegion = CreateScriptNode("PhaseRegion", compoundScript);
        phaseRegion.Set("initial_state", new NodePath("Phase1"));
        var p1 = CreateScriptNode("Phase1", atomicScript);
        var p2 = CreateScriptNode("Phase2", atomicScript);
        var p3 = CreateScriptNode("Phase3", atomicScript);
        var defeated = CreateScriptNode("Defeated", atomicScript);

        AddTransition(p1, transitionScript, "ToPhase2", "../../Phase2", "phase_2");
        AddTransition(p1, transitionScript, "ToPhase3", "../../Phase3", "phase_3");
        AddTransition(p1, transitionScript, "ToDefeated", "../../Defeated", "defeated");
        AddTransition(p2, transitionScript, "ToPhase3", "../../Phase3", "phase_3");
        AddTransition(p2, transitionScript, "ToDefeated", "../../Defeated", "defeated");
        AddTransition(p3, transitionScript, "ToDefeated", "../../Defeated", "defeated");

        phaseRegion.AddChild(p1);
        phaseRegion.AddChild(p2);
        phaseRegion.AddChild(p3);
        phaseRegion.AddChild(defeated);
        rootParallel.AddChild(phaseRegion);

        // 2) Action Region (Chase / Telegraph / Executing / CounterWindow / PhaseTransition)
        var actionRegion = CreateScriptNode("ActionRegion", compoundScript);
        actionRegion.Set("initial_state", new NodePath("Chase"));

        string[] actionStates = ["Chase", "Telegraph", "Executing", "CounterWindow", "PhaseTransition"];
        var stateNodes = new Dictionary<string, Node>(actionStates.Length);
        foreach (string stateName in actionStates)
        {
            var sNode = CreateScriptNode(stateName, atomicScript);
            stateNodes[stateName] = sNode;
            actionRegion.AddChild(sNode);
        }

        foreach (var (fromName, fromNode) in stateNodes)
        {
            foreach (string toName in actionStates)
            {
                if (fromName == toName) continue;
                AddTransition(fromNode, transitionScript, $"To{toName}", $"../../{toName}", ActionEventName(toName));
            }
        }

        rootParallel.AddChild(actionRegion);

        // AddChild 이후 _ready()가 실행되면서 initial_state 및 Transition이 자동 초기화된다.
        bossNode.AddChild(chartNode);

        var wrapper = StateChart.Of(chartNode);
        wrapper.SetExpressionProperty("hp_ratio", 1.0);
        wrapper.SetExpressionProperty("phase", 1);
        wrapper.SetExpressionProperty("counter_open", false);
        wrapper.SetExpressionProperty("pattern_name", "");
        return new BossStateChartBridge(wrapper);
    }

    public void Sync(int phase, string actionState, double hpRatio, bool counterOpen, string patternName)
    {
        if (_defeated) return;

        int normalizedPhase = Math.Clamp(phase, 1, 3);
        _chart.SetExpressionProperty("hp_ratio", Math.Clamp(hpRatio, 0.0, 1.0));
        _chart.SetExpressionProperty("phase", normalizedPhase);
        _chart.SetExpressionProperty("counter_open", counterOpen);
        _chart.SetExpressionProperty("pattern_name", patternName ?? "");

        if (normalizedPhase != _lastPhase)
        {
            _lastPhase = normalizedPhase;
            if (normalizedPhase == 2) _chart.SendEvent("phase_2");
            else if (normalizedPhase >= 3) _chart.SendEvent("phase_3");
        }

        if (!string.IsNullOrEmpty(actionState) && actionState != _lastAction)
        {
            _lastAction = actionState;
            _chart.SendEvent(ActionEventName(actionState));
        }
    }

    public void NotifyDefeated()
    {
        if (_defeated) return;
        _defeated = true;
        _chart.SetExpressionProperty("hp_ratio", 0.0);
        _chart.SetExpressionProperty("counter_open", false);
        _chart.SendEvent("defeated");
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

    private static string ActionEventName(string actionState) => actionState switch
    {
        "Telegraph" => "act_telegraph",
        "Executing" => "act_executing",
        "CounterWindow" => "act_counter",
        "PhaseTransition" => "act_phase_transition",
        _ => "act_chase",
    };
}

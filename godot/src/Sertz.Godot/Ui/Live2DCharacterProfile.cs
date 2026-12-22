using Godot;
using Sertz.Core.Narrative;

namespace Sertz.Godot.Ui;

/// <summary>
/// Sertz.Core의 Live2DCharacterSpec에 Godot Color 헬퍼를 결합한 UI 어댑터.
/// </summary>
internal sealed class Live2DCharacterProfile
{
    public Live2DCharacterSpec Spec { get; }
    public string Id => Spec.Id;
    public string ModelPath => Spec.ModelPath;
    public float BreathSpeed => Spec.BreathSpeed;
    public float RhythmTempo => Spec.RhythmTempo;
    public float RhythmAmplitude => Spec.RhythmAmplitude;
    public float GazeResponsiveness => Spec.GazeResponsiveness;
    public float HairPhysicsGain => Spec.HairPhysicsGain;
    public float BlinkMinSeconds => Spec.BlinkMinSeconds;
    public float BlinkMaxSeconds => Spec.BlinkMaxSeconds;
    public Color RimColor { get; }

    private Live2DCharacterProfile(Live2DCharacterSpec spec)
    {
        Spec = spec;
        RimColor = new Color(spec.RimHex);
    }

    public static Live2DCharacterProfile For(string id) => new(Live2DProfileCatalog.For(id));

    public static Live2DReaction InferFromDialogue(string text) => Live2DProfileCatalog.InferFromDialogue(text);

    public static string MotionGroupFor(Live2DReaction reaction) => Live2DProfileCatalog.MotionGroupFor(reaction);

    public static string ExpressionIdFor(Live2DReaction reaction) => Live2DProfileCatalog.ExpressionIdFor(reaction);
}

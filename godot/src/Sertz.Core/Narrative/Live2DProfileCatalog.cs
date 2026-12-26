namespace Sertz.Core.Narrative;

/// <summary>
/// PLATiNA :: LAB 스타일 Live2D 캐릭터 연출 리액션 프리셋.
/// GDCubism 모델(.moc3)의 모션/표정 그룹과 2.5D 셰이더 연출 양쪽에 동일하게 매핑된다.
/// </summary>
public enum Live2DReaction
{
    Idle,
    Talk,
    Happy,
    Surprise,
    Focus,
    Sad,
    Tap,
    Awaken,
    Hurt,
}

/// <summary>
/// Live2D Cubism 4/5 표준 파라미터 시맨틱을 따르는 통합 프레임 상태.
/// </summary>
public struct Live2DParameters
{
    public float Breath;        // 0..1      (ParamBreath)
    public float AngleX;        // -30..30   (ParamAngleX)
    public float AngleY;        // -30..30   (ParamAngleY)
    public float AngleZ;        // -30..30   (ParamAngleZ)
    public float BodyAngleX;    // -10..10   (ParamBodyAngleX)
    public float EyeBallX;      // -1..1     (ParamEyeBallX)
    public float EyeBallY;      // -1..1     (ParamEyeBallY)
    public float EyeOpen;       // 0..1      (ParamEyeLOpen / ParamEyeROpen)
    public float MouthOpen;     // 0..1      (ParamMouthOpenY)
    public float HairSway;      // -1..1     (ParamHairFront / Side / Back)
    public float RhythmSway;    // -1..1     (PLATiNA :: LAB 스타일 리듬 바운스)
    public float TalkBounce;    // 0..1      (대사 발화 리듬 반동)
    public float ReactionPulse; // 0..1      (터치/감정/각성/피격 하이라이트)
}

/// <summary>
/// 캐릭터별 Live2D SDK 모델 경로, 호흡/리듬 템포, 시선 반응성, 림라이트 색상 프로필.
/// </summary>
public sealed record Live2DCharacterSpec(
    string Id,
    string ModelPath,
    float BreathSpeed,
    float RhythmTempo,
    float RhythmAmplitude,
    float GazeResponsiveness,
    float HairPhysicsGain,
    float BlinkMinSeconds,
    float BlinkMaxSeconds,
    string RimHex);

/// <summary>
/// 엔진 비의존 Live2D 프로필 카탈로그, 대화 감정 추론기, 전투 HUD 리액션 판정기.
/// </summary>
public static class Live2DProfileCatalog
{
    private static readonly Dictionary<string, Live2DCharacterSpec> Specs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lilac"] = new(
            Id: "lilac",
            ModelPath: "res://assets/live2d/lilac/lilac.model3.json",
            BreathSpeed: 1.55f,
            RhythmTempo: 1.35f,
            RhythmAmplitude: 0.72f,
            GazeResponsiveness: 0.92f,
            HairPhysicsGain: 1.05f,
            BlinkMinSeconds: 2.8f,
            BlinkMaxSeconds: 5.2f,
            RimHex: "e2bcff"),
        ["vellica"] = new(
            Id: "vellica",
            ModelPath: "res://assets/live2d/vellica/vellica.model3.json",
            BreathSpeed: 1.32f,
            RhythmTempo: 1.05f,
            RhythmAmplitude: 0.48f,
            GazeResponsiveness: 0.78f,
            HairPhysicsGain: 0.85f,
            BlinkMinSeconds: 3.4f,
            BlinkMaxSeconds: 6.1f,
            RimHex: "84e7ff"),
        ["lucy"] = new(
            Id: "lucy",
            ModelPath: "res://assets/live2d/lucy/lucy.model3.json",
            BreathSpeed: 1.92f,
            RhythmTempo: 1.88f,
            RhythmAmplitude: 1.05f,
            GazeResponsiveness: 1.12f,
            HairPhysicsGain: 1.25f,
            BlinkMinSeconds: 2.1f,
            BlinkMaxSeconds: 4.3f,
            RimHex: "c1ffb2"),
        ["scarlet"] = new(
            Id: "scarlet",
            ModelPath: "res://assets/live2d/scarlet/scarlet.model3.json",
            BreathSpeed: 1.48f,
            RhythmTempo: 1.22f,
            RhythmAmplitude: 0.64f,
            GazeResponsiveness: 0.96f,
            HairPhysicsGain: 1.15f,
            BlinkMinSeconds: 3.0f,
            BlinkMaxSeconds: 5.6f,
            RimHex: "ff99ab"),
        ["haru"] = new(
            Id: "haru",
            ModelPath: "res://assets/live2d/haru/haru.model3.json",
            BreathSpeed: 1.68f,
            RhythmTempo: 1.50f,
            RhythmAmplitude: 0.80f,
            GazeResponsiveness: 1.00f,
            HairPhysicsGain: 0.95f,
            BlinkMinSeconds: 2.5f,
            BlinkMaxSeconds: 4.9f,
            RimHex: "92d4ff"),
    };

    public static IReadOnlyCollection<Live2DCharacterSpec> All => Specs.Values;

    public static Live2DCharacterSpec For(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && Specs.TryGetValue(id, out var spec))
            return spec;
        return Specs["lilac"];
    }

    /// <summary>
    /// 대사 문장의 문장부호·감정 어휘로부터 Live2D 리액션 프리셋을 추론한다.
    /// </summary>
    public static Live2DReaction InferFromDialogue(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Live2DReaction.Talk;

        if (text.Contains("?!") || text.Contains("!?") || text.Contains("뭐") || text.Contains("설마") || text.Contains("어라") ||
            text.Contains("잠식될 수도") || text.Contains("세차게 떨렸다") || text.Contains("연기가 솟구쳤다"))
            return Live2DReaction.Surprise;

        if (text.Contains('♪') || text.Contains('★') || text.Contains("좋아") || text.Contains("고마워") || text.Contains("기뻐") || text.Contains("반가") ||
            text.Contains("되었으면 좋겠어") || text.Contains("같이 가자") || text.Contains("여정이 이어질 거야"))
            return Live2DReaction.Happy;

        if (text.Contains("미안") || text.Contains("슬퍼") || text.Contains("죄송") || text.Contains("살리지 못했다") ||
            text.Contains("두려움에 도망치는") || text.Contains("죽음의 문턱") || text.Contains("사람을 죽였다"))
            return Live2DReaction.Sad;

        // A pause before a promise ("…… 해 보겠습니다") is resolve, not grief.
        if (text.Contains('!') || text.Contains("각오") || text.Contains("서약") || text.Contains("지켜") || text.Contains("간다") ||
            text.Contains("지킨다") || text.Contains("보호할게") || text.Contains("보겠습니다") || text.Contains("막겠습니다") ||
            text.Contains("도망치지 않겠") || text.Contains("힘을 모아") || text.Contains("열겠어"))
            return Live2DReaction.Focus;

        return text.Contains('…') || text.Contains("...") ? Live2DReaction.Sad : Live2DReaction.Talk;
    }

    /// <summary>
    /// 전투 이벤트(피격·각성·시너지·콤보/치명타)에 따른 HUD Live2D 리액션을 결정한다.
    /// 기본공격 단일 타격에는 과도한 연출을 피하고 치명타 및 5단위 마일스톤에만 강한 리액션을 부여한다.
    /// </summary>
    public static Live2DReaction SelectCombatReaction(int comboCount, bool isCritical, bool synergyTriggered, bool tookDamage, bool awakened)
    {
        if (awakened) return Live2DReaction.Awaken;
        if (tookDamage) return Live2DReaction.Hurt;
        if (synergyTriggered) return Live2DReaction.Happy;
        if (comboCount >= 25 && comboCount % 5 == 0) return Live2DReaction.Happy;
        if (isCritical || (comboCount > 0 && comboCount % 5 == 0)) return Live2DReaction.Focus;
        return Live2DReaction.Idle;
    }

    public static string MotionGroupFor(Live2DReaction reaction) => reaction switch
    {
        Live2DReaction.Idle => "Idle",
        Live2DReaction.Talk => "Talk",
        Live2DReaction.Happy => "Happy",
        Live2DReaction.Surprise => "Surprise",
        Live2DReaction.Focus => "Focus",
        Live2DReaction.Sad => "Sad",
        Live2DReaction.Tap => "TapBody",
        Live2DReaction.Awaken => "Awaken",
        Live2DReaction.Hurt => "Hurt",
        _ => "Idle",
    };

    public static string ExpressionIdFor(Live2DReaction reaction) => reaction switch
    {
        Live2DReaction.Happy => "exp_happy",
        Live2DReaction.Surprise => "exp_surprise",
        Live2DReaction.Focus => "exp_focus",
        Live2DReaction.Sad => "exp_sad",
        Live2DReaction.Tap => "exp_smile",
        Live2DReaction.Awaken => "exp_awaken",
        Live2DReaction.Hurt => "exp_hurt",
        _ => "exp_normal",
    };
}

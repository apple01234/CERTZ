using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.World;

namespace Sertz.Godot.World;

/// <summary>
/// 언더테일 감성의 시각 분위기·파티클·기억의 별/메아리 꽃 문구 컨트롤러.
/// </summary>
public partial class StoryAtmosphere : CanvasLayer
{
    private ColorRect _vignette = null!;
    private ShaderMaterial _vignetteMat = null!;
    private CpuParticles2D _particles = null!;

    public override void _Ready()
    {
        Layer = 4;

        var shader = GD.Load<Shader>("res://assets/story/AtmosphereVignette.gdshader");
        _vignetteMat = new ShaderMaterial { Shader = shader };
        _vignette = new ColorRect
        {
            Name = "Vignette",
            Material = _vignetteMat,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorsPreset = (int)Control.LayoutPreset.FullRect,
        };
        _vignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_vignette);

        _particles = new CpuParticles2D
        {
            Name = "MoodParticles",
            Position = new Vector2(640, 360),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(680, 380),
            Amount = 28,
            Lifetime = 6.5f,
            Preprocess = 3.0f,
            Gravity = new Vector2(0, -8),
            InitialVelocityMin = 6f,
            InitialVelocityMax = 18f,
            Direction = new Vector2(0.25f, -1f),
            Spread = 55f,
            ScaleAmountMin = 2.2f,
            ScaleAmountMax = 4.6f,
        };
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(1, 1, 1, 0f));
        ramp.AddPoint(0.25f, new Color(1, 1, 1, 0.72f));
        ramp.AddPoint(0.75f, new Color(1, 1, 1, 0.55f));
        ramp.SetColor(ramp.GetPointCount() - 1, new Color(1, 1, 1, 0f));
        _particles.ColorRamp = ramp;
        AddChild(_particles);

    }

    public static string ResolveMood(StageDefinition stage)
    {
        if (stage.IsBoss) return "boss";
        if (stage.IsVillage) return "village";
        return stage.Terrain switch
        {
            "snow" => "snow",
            "astral" or "machine" => "astral",
            "castle" or "ruin" => "waterfall",
            "forest" or "earth" or "wood" => "ruins",
            _ => "meadow",
        };
    }

    public static string ResolveBgmPath(StageDefinition stage)
    {
        if (stage.IsBoss)
        {
            return stage.Terrain switch
            {
                "forest" or "grass" => "res://assets/audio/bgm_forest_boss.ogg",
                "astral" or "ruin" => "res://assets/audio/bgm_abyss_boss.ogg",
                _ => "res://assets/audio/bgm_kingdom_boss.ogg",
            };
        }
        if (stage.IsVillage) return "res://assets/audio/bgm_ut_village.ogg";
        return stage.Terrain switch
        {
            "forest" or "grass" => "res://assets/audio/bgm_forest_2.ogg",
            "rock" or "earth" => "res://assets/audio/bgm_cave_1.ogg",
            "volcano" or "sand" => "res://assets/audio/bgm_emberland_1.ogg",
            "astral" => "res://assets/audio/bgm_abyss_1.ogg",
            "ruin" => "res://assets/audio/bgm_duskrealm_1.ogg",
            "snow" or "water" => "res://assets/audio/bgm_fairyglade_1.ogg",
            "machine" or "castle" => "res://assets/audio/bgm_forgehall_1.ogg",
            _ => "res://assets/audio/bgm_ut_ruins.ogg",
        };
    }

    public void ApplyMood(string mood)
    {
        switch (mood)
        {
            case "village":
                SetVignette(new Color(0.14f, 0.08f, 0.04f, 0.30f), new Color(1.0f, 0.86f, 0.62f, 0.09f), 0.46f, 0.5f);
                ConfigureParticles(new Color("ffe69c"), 24, new Vector2(4, -10), 2.5f, 4.5f);
                LitLightingHelper.EnsureAmbient(this, new Color("f0e2ce"), 1.0f);
                break;
            case "snow":
                SetVignette(new Color(0.05f, 0.09f, 0.18f, 0.36f), new Color(0.84f, 0.93f, 1.0f, 0.08f), 0.50f, 0.6f);
                ConfigureParticles(new Color("ebf6ff"), 44, new Vector2(-12, 26), 2.0f, 4.2f);
                LitLightingHelper.EnsureAmbient(this, new Color("cfe0f5"), 1.0f);
                break;
            case "astral":
                SetVignette(new Color(0.06f, 0.04f, 0.18f, 0.44f), new Color(0.68f, 0.72f, 1.0f, 0.07f), 0.58f, 0.9f);
                ConfigureParticles(new Color("b8d8ff"), 38, new Vector2(0, -6), 2.0f, 4.8f);
                LitLightingHelper.EnsureAmbient(this, new Color("b0b6e4"), 1.0f);
                break;
            case "waterfall":
                SetVignette(new Color(0.05f, 0.05f, 0.16f, 0.42f), new Color(0.62f, 0.84f, 1.0f, 0.07f), 0.56f, 0.75f);
                ConfigureParticles(new Color("9ee4ff"), 30, new Vector2(6, -12), 2.2f, 4.4f);
                LitLightingHelper.EnsureAmbient(this, new Color("b8cce8"), 1.0f);
                break;
            case "boss":
                SetVignette(new Color(0.18f, 0.03f, 0.09f, 0.48f), new Color(1.0f, 0.76f, 0.52f, 0.05f), 0.62f, 1.6f);
                ConfigureParticles(new Color("ffbe78"), 34, new Vector2(0, -24), 2.2f, 4.6f);
                LitLightingHelper.EnsureAmbient(this, new Color("c8a4b2"), 1.0f);
                break;
            case "ruins":
                SetVignette(new Color(0.10f, 0.05f, 0.14f, 0.38f), new Color(0.92f, 0.78f, 1.0f, 0.06f), 0.52f, 0.65f);
                ConfigureParticles(new Color("e8c4ff"), 26, new Vector2(8, -10), 2.2f, 4.2f);
                LitLightingHelper.EnsureAmbient(this, new Color("d4c4e4"), 1.0f);
                break;
            default: // meadow
                SetVignette(new Color(0.08f, 0.05f, 0.14f, 0.32f), new Color(1.0f, 0.90f, 0.76f, 0.07f), 0.45f, 0.55f);
                ConfigureParticles(new Color("f4d0ff"), 28, new Vector2(10, -8), 2.4f, 4.5f);
                LitLightingHelper.EnsureAmbient(this, new Color("ece4f4"), 1.0f);
                break;
        }

    }

    private void SetVignette(Color tint, Color warmth, float strength, float pulse)
    {
        _vignetteMat.SetShaderParameter("tint_color", tint);
        _vignetteMat.SetShaderParameter("warmth_color", warmth);
        _vignetteMat.SetShaderParameter("vignette_strength", strength);
        _vignetteMat.SetShaderParameter("pulse_speed", pulse);
    }

    private void ConfigureParticles(Color color, int amount, Vector2 gravity, float minScale, float maxScale)
    {
        _particles.Color = color;
        _particles.Amount = amount;
        _particles.Gravity = gravity;
        _particles.ScaleAmountMin = minScale;
        _particles.ScaleAmountMax = maxScale;
    }

    public static IReadOnlyList<DialogueLine> BuildSaveStarLines(StageDefinition stage, bool saved, Vector2? flowerDirection)
    {
        string opening = stage.Id switch
        {
            "lilacworld1x1" => "라일락 향기가 섞인 저녁 바람이 뺨을 스친다. 아직 이름은 선명하지 않지만, 이 길의 온기만큼은 낯설지 않다.",
            "lilacworld1x4" => "바위 틈에 잠들어 있던 검이 조용히 숨을 고르고 있다. 펜던트의 빛이 손끝까지 전해진다.",
            "lilacworld2x4" => "석조 회랑 너머로 차가운 검기가 흐른다. 두려움보다 먼저, 누군가를 지키고 싶다는 마음이 가슴에 차오른다.",
            "lilacworld3v" => "따뜻한 등불과 사람들의 웃음소리가 먼 여정의 피로를 녹여준다. 잠시 숨을 골라도 괜찮을 것 같다.",
            "village" => "모닥불 소리와 오래된 노래가 마을 광장을 감싼다. 돌아올 곳이 있다는 사실이 발걸음을 가볍게 만든다.",
            _ when stage.IsBoss => $"{stage.Name}의 공기가 팽팽하게 떨린다. 끝까지 맞서겠다는 조용한 약속이 가슴속에서 빛난다.",
            _ when stage.IsVillage => $"{stage.Name}의 평온한 불빛이 지친 어깨를 감싸 안는다.",
            _ when stage.Region == "snorika" => "눈송이가 손등 위에서 소리 없이 녹아내린다. 차가운 침묵 속에서도 작은 별빛은 꺼지지 않는다.",
            _ when stage.ChapterKey == "dlcstargate" => "별빛 속에서 장미 향이 난다. 문 너머에서 불어온 바람이다.",
            _ when stage.ChapterKey == "dlcprisma" => "기억의 별 하나가 수정에 비쳐 수백 개로 늘어난다. 손바닥에 닿는 온기는 하나다.",
            _ when stage.ChapterKey == "dlcreverse" => "안개 속에서 길을 잃지 않도록 별이 기찻길을 한 칸씩 밝힌다.",
            _ when stage.ChapterKey == "dlcneocity" => "지도를 펴도 찾을 수 없는 좌표. 기억의 별은 그 자리에 작은 점을 남긴다.",
            _ => $"{stage.Name}의 고요한 바람 사이로 희미한 기억의 조각이 반짝인다.",
        };

        if (flowerDirection is Vector2 delta)
        {
            string[] dirs = ["동", "남동", "남", "남서", "서", "북서", "북", "북동"];
            string way = dirs[Mathf.PosMod(Mathf.RoundToInt(delta.Angle() / (Mathf.Pi / 4)), 8)];
            opening += $"\n{way}쪽에서 메아리 꽃이 응답한다. ‘기억’에서 길을 찾을 수 있다.";
        }
        return
        [
            new DialogueLine("기억의 별", PortraitId: "", Text: opening),
            new DialogueLine("기억의 별", PortraitId: "", Text: saved
                ? "작은 펜던트의 온기가 당신을 결의로 채웠다. 체력과 검기가 회복되고 기록이 저장되었다."
                : "체력과 검기는 회복됐지만 기록을 저장하지 못했어요. 저장 공간을 확인한 뒤 별을 다시 눌러 주세요."),
        ];
    }
}

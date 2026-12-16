using Godot;
using Sertz.Core.Narrative;
using Sertz.Core.World;

namespace Sertz.Godot.World;

/// <summary>
/// 언더테일 감성의 시각 분위기·파티클·지역 타이틀 카드·기억의 별/메아리 꽃 문구 컨트롤러.
/// </summary>
public partial class StoryAtmosphere : CanvasLayer
{
    private ColorRect _vignette = null!;
    private ShaderMaterial _vignetteMat = null!;
    private CpuParticles2D _particles = null!;
    private PanelContainer _titleCard = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private Tween? _cardTween;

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

        // Fantasy Action RPG zone title banner
        var cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.065f, 0.13f, 0.90f),
            BorderColor = new Color("d8b26a"),
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 10,
        };
        cardStyle.SetBorderWidthAll(2);
        cardStyle.SetCornerRadiusAll(8);
        cardStyle.ContentMarginLeft = 26;
        cardStyle.ContentMarginRight = 26;
        cardStyle.ContentMarginTop = 10;
        cardStyle.ContentMarginBottom = 10;

        _titleCard = new PanelContainer
        {
            Name = "RoomTitleCard",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
        };
        _titleCard.AddThemeStyleboxOverride("panel", cardStyle);
        _titleCard.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _titleCard.OffsetTop = 26;
        _titleCard.OffsetLeft = -240;
        _titleCard.OffsetRight = 240;

        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 2);
        _titleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 20);
        _titleLabel.AddThemeColorOverride("font_color", new Color("fff3c4"));

        _subtitleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _subtitleLabel.AddThemeFontSizeOverride("font_size", 14);
        _subtitleLabel.AddThemeColorOverride("font_color", new Color("d6d8ea"));

        box.AddChild(_titleLabel);
        box.AddChild(_subtitleLabel);
        _titleCard.AddChild(box);
        AddChild(_titleCard);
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

    public void ApplyMood(string mood, string title, string subtitle)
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

        ShowTitleCard(title, subtitle);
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

    private void ShowTitleCard(string title, string subtitle)
    {
        _cardTween?.Kill();
        _titleLabel.Text = $"✦  {title}  ✦";
        _subtitleLabel.Text = string.IsNullOrWhiteSpace(subtitle) ? "라일락의 기억을 따라 걷는 길" : subtitle;
        _titleCard.Modulate = new Color(1, 1, 1, 0);

        _cardTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
        _cardTween.TweenProperty(_titleCard, "modulate:a", 1.0f, 0.45f);
        _cardTween.TweenInterval(2.4f);
        _cardTween.TweenProperty(_titleCard, "modulate:a", 0.0f, 0.65f);
    }

    public static IReadOnlyList<DialogueLine> BuildSaveStarLines(StageDefinition stage)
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
            _ when stage.Region == "grand_planet" => "은하의 파편들이 발밑으로 잔잔히 흐른다. 멀리서 들려오는 오래된 선율이 당신을 부른다.",
            _ => $"{stage.Name}의 고요한 바람 사이로 희미한 기억의 조각이 반짝인다.",
        };

        return
        [
            new DialogueLine("기억의 별", opening, ""),
            new DialogueLine("기억의 별", "작은 펜던트의 온기가 당신을 결의로 채웠다. (체력과 검기가 완전히 회복되고 기록이 저장되었다.)", ""),
        ];
    }

    public static IReadOnlyList<DialogueLine> BuildMemoryFlowerLines(StageDefinition stage)
    {
        string whisper = stage.Id switch
        {
            "lilacworld1x1" => "푸른 꽃잎이 바람에 흔들리며 속삭인다. \"……잊지 마. 네가 검을 쥔 건 누군가를 다치게 하기 위해서가 아니야.\"",
            "lilacworld1x2" => "메아리 꽃이 오래된 웃음소리를 되풀이한다. \"오늘 수련 끝나면 같이 라일락 언덕에 올라가자.\"",
            "lilacworld1x3" => "꽃잎 끝에서 희미한 이슬이 떨어진다. \"길을 잃더라도, 별빛이 가장 낮게 뜨는 쪽으로 걸어가면 돼.\"",
            "lilacworld2x1" => "돌틈에 핀 꽃이 조용히 울린다. \"누군가 이곳에서 오랫동안 돌아오지 않는 친구를 기다렸던 것 같다.\"",
            "lilacworld2x3" => "차가운 회랑의 벽면에 작은 낙서가 남아 있다. \"무서워도 한 걸음만 더. 그 너머엔 분명 답이 있어.\"",
            "lilacworld3x1" => "꽃이 들려주는 목소리가 아득하다. \"칼리야로 향하는 길목엔 언제나 노을빛 안개가 깔리지.\"",
            "lilacworld3x3" => "메아리 꽃이 부드럽게 빛난다. \"리엘이 남긴 작은 쪽지: '혹시 지치면, 여기 잠시 앉아 숨을 고르세요.'\"",
            _ when stage.IsBoss => "전투의 흔적 옆에 피어난 작은 꽃이 속삭인다. \"강함은 꺾이지 않는 마음이 아니라, 다시 일어나는 다정함이야.\"",
            _ when stage.Region == "snorika" => "서리가 내려앉은 꽃잎이 맑게 울린다. \"눈이 그치면, 우리가 약속했던 봄이 올 거야.\"",
            _ when stage.Region == "grand_planet" => "별빛을 머금은 꽃이 나지막이 노래한다. \"수많은 세계를 건너왔지만, 결국 가장 그리운 건 처음의 그 언덕이었다.\"",
            _ => $"푸른 메아리 꽃이 {stage.Name}의 오래된 기억을 나지막이 되뇌인다. \"……괜찮아. 너는 이미 잘 해내고 있어.\"",
        };

        return [new DialogueLine("메아리 꽃", whisper, "")];
    }
}

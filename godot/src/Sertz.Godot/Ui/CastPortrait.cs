using Godot;
using Sertz.Core.Narrative;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// Live2D Cubism SDK(GDCubism) + 2.5D 셰이더 듀얼 백엔드 캐릭터 초상화 컨트롤러.
/// - `res://assets/live2d/{id}/{id}.model3.json`과 GDCubism 애드온이 있으면 실제 Live2D 모델로 자동 전환한다.
/// - 모델이 없는 캐릭터는 현재 `.webp` 일러스트에 PLATiNA :: LAB 스타일 2.5D Live2D 연출
///   (호흡·리듬 스웨이·마우스 시선 추적·2차 물리 머리카락 흔들림·자연 깜빡임·립싱크·감정/터치 리액션)을 적용한다.
/// </summary>
internal partial class CastPortrait : Sprite2D
{
    private const float CanvasHeight = 880f;
    private const float ArtPixel = 4f; // pixelate-art.py CAST_GRID
    private const string ShaderPath = "res://assets/shaders/live2d_portrait.gdshader";

    private readonly Sprite2D _blink = new() { Centered = false, Position = new(195, 207), Visible = false };
    private readonly GDCubismBridge _cubism = new();
    private readonly RandomNumberGenerator _rng = new();

    private ShaderMaterial? _bodyMat;
    private bool _hasExpressions;
    private int _faceFrame = -1;
    private BattleLook? _look;
    private Live2DCharacterProfile _profile = Live2DCharacterProfile.For("lilac");
    private Tween? _entrance;

    // 기준 배치 좌표 (리액션 바운스/틸트 오프셋을 기준 좌표 위에 누적)
    private Vector2 _basePosition;
    private Vector2 _baseScale = Vector2.One;
    private float _dot = 1;

    // Live2D 통합 파라미터 & 스프링 물리 상태
    private Live2DParameters _params;
    private float _elapsed;
    private float _blinkTimer = 2.8f;
    private float _blinkPhase;
    private bool _doubleBlinkQueued;

    // 시선 추적 + 2차 물리 스프링
    private Vector2 _gazeCurrent;
    private float _hairPos;
    private float _hairVel;
    private float _prevAngleX;

    // 발화(립싱크) 및 감정/터치 리액션 상태
    private bool _speaking;
    private float _mouthTarget;
    private float _talkBounce;
    private float _reactionPulse;
    private float _hopOffset;
    private float _hopVel;
    private float _tiltBias;
    private float _tiltVel;

    public bool EnableGazeTracking { get; set; } = PlatformUiProfile.For(VirtualTouchControls.Enabled).EnableMouseGazeTracking;
    public bool IsCubismActive => _cubism.IsActive;
    public BattleLook? CurrentLook => _look;

    public override void _Ready()
    {
        _rng.Randomize();
        Centered = false;
        TextureFilter = TextureFilterEnum.Nearest;
        ProcessMode = ProcessModeEnum.Always; // 일시정지 중인 대화 오버레이에서도 Live2D 연출 유지

        SetupShaders();
        AddChild(_blink);
        _blinkTimer = _rng.RandfRange(_profile.BlinkMinSeconds, _profile.BlinkMaxSeconds);
    }

    public override void _ExitTree()
    {
        _cubism.Unmount();
    }

    public void Pose(BattleLook look, Live2DReaction entranceReaction = Live2DReaction.Idle)
    {
        Show();
        bool changed = _look != look;
        _look = look;
        _profile = Live2DCharacterProfile.For(look.Id);

        if (changed)
        {
            _blinkPhase = 0;
            _doubleBlinkQueued = false;
            _blink.Visible = false;
            bool usingCubism = _cubism.TryMount(this, _profile);
            if (usingCubism)
            {
                Texture = null;
                SelfModulate = Colors.White;
            }
            else
            {
                Texture = GD.Load<Texture2D>($"res://assets/illustrations/{look.Id}.webp");
                string sheet = $"res://assets/illustrations/{look.Id}-expressions.webp";
                _hasExpressions = _bodyMat is not null && ResourceLoader.Exists(sheet);
                if (_hasExpressions) _bodyMat!.SetShaderParameter("expression_sheet", GD.Load<Texture2D>(sheet));
                else _blink.Texture = GD.Load<Texture2D>($"res://assets/illustrations/{look.Id}-blink.webp");
                ApplyProfileRimColor();
            }

            _blinkTimer = _rng.RandfRange(_profile.BlinkMinSeconds * 0.6f, _profile.BlinkMaxSeconds);
            _entrance?.Kill();
            Modulate = new Color(1, 1, 1, 0.35f);
            _hopOffset = 14f;
            _hopVel = -65f;
            _entrance = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _entrance.TweenProperty(this, "modulate:a", 1f, 0.20);
        }

        // Only a new line/pose changes the expression. Ending the typewriter keeps it on screen.
        _faceFrame = entranceReaction switch
        {
            Live2DReaction.Happy => 1,
            Live2DReaction.Surprise => 3,
            Live2DReaction.Focus => 5,
            Live2DReaction.Sad => 7,
            _ => -1,
        };
        UpdateFace();
        if (entranceReaction != Live2DReaction.Idle)
        {
            PlayReaction(entranceReaction);
        }
    }

    public void Place(float center, float bottom, float height)
    {
        // Whole screen pixels per art pixel. A fraction would leave uneven dots in the face.
        float zoom = GetViewportTransform().Scale.Y;
        _dot = Mathf.Max(1, Mathf.Round(height * ArtPixel / CanvasHeight * zoom)) / zoom;
        float scale = _dot / ArtPixel;
        _baseScale = Vector2.One * scale;
        _basePosition = new Vector2(center - 365f * scale, bottom - CanvasHeight * scale).Round();
        Scale = _baseScale;
        Position = _basePosition;
    }

    /// <summary>
    /// 대화창 타이핑 상태를 전달해 립싱크와 말하기 바운스를 제어한다.
    /// </summary>
    public void SetSpeaking(bool active)
    {
        _speaking = active;
        if (!active)
        {
            _mouthTarget = 0f;
        }
    }

    /// <summary>
    /// 대사 한 글자가 출력될 때 호출되어 음성 블립과 동기화된 립싱크 펄스를 발생시킨다.
    /// </summary>
    public void PulseSpeech(char ch)
    {
        if (char.IsWhiteSpace(ch) || ch is '.' or ',' or '…' or '·')
        {
            _mouthTarget = 0.08f;
            return;
        }

        _speaking = true;
        _mouthTarget = ch is '!' or '?' ? 1.0f : _rng.RandfRange(0.45f, 0.92f);
        _talkBounce = Mathf.Min(1f, _talkBounce + 0.42f);
    }

    /// <summary>
    /// PLATiNA :: LAB 스타일 감정·터치·각성 리액션을 재생한다.
    /// </summary>
    public void PlayReaction(Live2DReaction reaction)
    {
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);

        switch (reaction)
        {
            case Live2DReaction.Happy:
            case Live2DReaction.Tap:
                _hopVel = -165f;
                _tiltVel += _rng.RandfRange(-2.6f, 2.6f);
                _hairVel += _rng.RandfRange(-3.2f, 3.2f);
                _reactionPulse = Mathf.Max(_reactionPulse, 0.95f * Mathf.Max(0.25f, flashScale));
                break;
            case Live2DReaction.Surprise:
                _hopVel = -220f;
                _tiltVel += -2.2f;
                _hairVel += 4.0f;
                _reactionPulse = Mathf.Max(_reactionPulse, 0.75f * Mathf.Max(0.25f, flashScale));
                break;
            case Live2DReaction.Focus:
                _hopVel = -75f;
                _tiltVel += 1.4f;
                _reactionPulse = Mathf.Max(_reactionPulse, 0.65f * Mathf.Max(0.25f, flashScale));
                break;
            case Live2DReaction.Sad:
                _hopVel = 55f;
                _tiltVel -= 1.8f;
                break;
            case Live2DReaction.Hurt:
                _hopVel = 95f;
                _tiltVel -= 4.2f;
                _hairVel -= 5.0f;
                _reactionPulse = Mathf.Max(_reactionPulse, 0.85f * Mathf.Max(0.25f, flashScale));
                break;
            case Live2DReaction.Awaken:
                _hopVel = -260f;
                _hairVel += 5.5f;
                _reactionPulse = Mathf.Max(_reactionPulse, 1.0f * Mathf.Max(0.3f, flashScale));
                break;
        }

        _cubism.TriggerReaction(reaction);
    }

    /// <summary>
    /// 타이틀 화면 등에서 캐릭터 영역을 클릭/터치했는지 판정하고 리액션을 트리거한다.
    /// </summary>
    public bool TryTap(Vector2 globalPosition)
    {
        if (!Visible) return false;
        Vector2 local = (globalPosition - GlobalPosition) / new Vector2(Mathf.Max(Scale.X, 0.01f), Mathf.Max(Scale.Y, 0.01f));
        var hitRect = new Rect2(140f, 70f, 620f, 790f);
        if (!hitRect.HasPoint(local)) return false;

        PlayReaction(Live2DReaction.Tap);
        return true;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = Mathf.Clamp((float)delta, 0.001f, 0.05f);
        _elapsed += dt;

        UpdateGaze(dt);
        UpdateBlink(dt);
        UpdatePhysicsAndReactions(dt);
        BuildUnifiedParameters();

        if (_cubism.IsActive)
        {
            _cubism.ApplyParameters(_params);
        }
        else
        {
            ApplyShaderParameters();
        }

        // 기준 좌표 위에 미세한 Live2D 리듬 바운스·리액션 점프를 반영한다.
        float rhythmLift = Mathf.Sin(_elapsed * _profile.RhythmTempo * 2f) * 2.4f * _profile.RhythmAmplitude;
        // 도트 한 칸 단위로만 움직인다. 숨쉬기와 말하기 변형은 셰이더가 같은 칸에 맞춰 처리한다.
        Position = _basePosition + new Vector2(0f, Mathf.Round((_hopOffset + rhythmLift) * _baseScale.Y / _dot) * _dot);
    }

    private void SetupShaders()
    {
        if (!ResourceLoader.Exists(ShaderPath)) return;
        var shader = GD.Load<Shader>(ShaderPath);
        if (shader is null) return;

        _bodyMat = new ShaderMaterial { Shader = shader };
        Material = _bodyMat;

        ApplyProfileRimColor();
    }

    private void ApplyProfileRimColor()
    {
        if (_bodyMat is null) return;
        float flashScale = (float)(AccessibilitySettings.Instance?.FlashIntensityScale ?? 1.0);
        _bodyMat.SetShaderParameter("rim_color", _profile.RimColor);
        _bodyMat.SetShaderParameter("rim_strength", 0.28f * Mathf.Clamp(flashScale, 0.2f, 1.0f));
    }

    private void UpdateGaze(float dt)
    {
        Vector2 target = Vector2.Zero;
        if (EnableGazeTracking && GetViewport() is Viewport vp)
        {
            Vector2 mouse = vp.GetMousePosition();
            Vector2 headCenter = _basePosition + new Vector2(365f, 290f) * _baseScale;
            Vector2 norm = (mouse - headCenter) / Mathf.Max(vp.GetVisibleRect().Size.X * 0.45f, 240f);
            target = new Vector2(Mathf.Clamp(norm.X, -1f, 1f), Mathf.Clamp(norm.Y, -1f, 1f));
        }

        // 미세한 자율 시선 유영을 섞어 마우스가 정지해 있어도 살아 있는 느낌 유지
        target.X += Mathf.Sin(_elapsed * 0.72f) * 0.14f;
        target.Y += Mathf.Cos(_elapsed * 0.54f) * 0.09f;

        float follow = 1f - Mathf.Exp(-6.5f * _profile.GazeResponsiveness * dt);
        _gazeCurrent = _gazeCurrent.Lerp(target, follow);
    }

    private void UpdateFace()
    {
        if (_cubism.IsActive) return;
        bool closed = _blinkPhase > 0f;
        _blink.Visible = !_hasExpressions && closed;
        // Frame 0 is the neutral blink; all other closed eyes follow their open eyes.
        _bodyMat?.SetShaderParameter("face_frame", _hasExpressions ? _faceFrame + (closed ? 1 : 0) : -1);
    }

    private void UpdateBlink(float dt)
    {
        if (_blinkPhase > 0f)
        {
            _blinkPhase -= dt;
            if (_blinkPhase <= 0f)
            {
                UpdateFace();
                if (_doubleBlinkQueued)
                {
                    _doubleBlinkQueued = false;
                    _blinkTimer = 0.14f;
                }
                else
                {
                    _blinkTimer = _rng.RandfRange(_profile.BlinkMinSeconds, _profile.BlinkMaxSeconds);
                }
            }
            return;
        }

        _blinkTimer -= dt;
        if (_blinkTimer <= 0f)
        {
            _blinkPhase = 0.115f;
            _doubleBlinkQueued = _rng.Randf() < 0.22f; // 22% 확률로 자연스러운 두 번 깜빡임
            UpdateFace();
        }
    }

    private void UpdatePhysicsAndReactions(float dt)
    {
        // 수직 탄성 점프 스프링
        float hopForce = -110f * _hopOffset - 13f * _hopVel;
        _hopVel += hopForce * dt;
        _hopOffset += _hopVel * dt;

        // 고개 기울임 스프링
        float tiltForce = -42f * _tiltBias - 7.5f * _tiltVel;
        _tiltVel += tiltForce * dt;
        _tiltBias += _tiltVel * dt;

        // 2차 물리(머리카락/옷자락) 감쇠 스프링
        float angleXNow = _gazeCurrent.X * 22f;
        float headImpulse = (angleXNow - _prevAngleX) / dt;
        _prevAngleX = angleXNow;

        float hairAccel = -28f * _hairPos - 4.8f * _hairVel - headImpulse * 0.022f * _profile.HairPhysicsGain;
        _hairVel += hairAccel * dt;
        _hairPos = Mathf.Clamp(_hairPos + _hairVel * dt, -1.25f, 1.25f);

        // 립싱크 & 리액션 펄스 감쇠
        float mouthDecay = _speaking ? 12f : 18f;
        _params.MouthOpen = Mathf.Lerp(_params.MouthOpen, _mouthTarget, 1f - Mathf.Exp(-mouthDecay * dt));
        _mouthTarget = Mathf.MoveToward(_mouthTarget, 0f, dt * 3.8f);
        _talkBounce = Mathf.MoveToward(_talkBounce, 0f, dt * 4.5f);
        _reactionPulse = Mathf.MoveToward(_reactionPulse, 0f, dt * 1.45f);
    }

    private void BuildUnifiedParameters()
    {
        float breathWave = 0.5f + 0.5f * Mathf.Sin(_elapsed * _profile.BreathSpeed);
        float rhythmWave = Mathf.Sin(_elapsed * _profile.RhythmTempo) * _profile.RhythmAmplitude;

        _params.Breath = breathWave;
        _params.RhythmSway = rhythmWave;
        _params.AngleX = Mathf.Clamp(_gazeCurrent.X * 24f + rhythmWave * 4.5f, -30f, 30f);
        _params.AngleY = Mathf.Clamp(-_gazeCurrent.Y * 18f + (breathWave - 0.5f) * 3.2f, -30f, 30f);
        _params.AngleZ = Mathf.Clamp(_gazeCurrent.X * 7f + rhythmWave * 5.5f + _tiltBias * 9f, -30f, 30f);
        _params.BodyAngleX = Mathf.Clamp(_gazeCurrent.X * 6.5f + rhythmWave * 3.2f, -10f, 10f);
        _params.EyeBallX = Mathf.Clamp(_gazeCurrent.X, -1f, 1f);
        _params.EyeBallY = Mathf.Clamp(-_gazeCurrent.Y, -1f, 1f);
        _params.EyeOpen = _blinkPhase > 0f ? 0f : 1f;
        _params.HairSway = Mathf.Clamp(_hairPos, -1f, 1f);
        _params.TalkBounce = _talkBounce;
        _params.ReactionPulse = _reactionPulse;
    }

    private void ApplyShaderParameters()
    {
        if (_bodyMat is not { } mat) return;
        mat.SetShaderParameter("time_sec", _elapsed);
        mat.SetShaderParameter("breath", _params.Breath);
        mat.SetShaderParameter("angle_x", _params.AngleX / 30f);
        mat.SetShaderParameter("angle_y", _params.AngleY / 30f);
        mat.SetShaderParameter("angle_z", _params.AngleZ / 30f);
        mat.SetShaderParameter("body_angle_x", _params.BodyAngleX / 10f);
        mat.SetShaderParameter("rhythm_sway", _params.RhythmSway);
        mat.SetShaderParameter("hair_sway", _params.HairSway);
        mat.SetShaderParameter("mouth_open", _params.MouthOpen);
        mat.SetShaderParameter("talk_bounce", _params.TalkBounce);
        mat.SetShaderParameter("reaction_pulse", _params.ReactionPulse);
    }
}

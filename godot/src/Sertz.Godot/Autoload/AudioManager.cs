using Godot;

namespace Sertz.Godot.Autoload;

/// <summary>
/// SERTZ 사운드트랙·보이스 블립·효과음 재생기.
/// - 설치된 nathanhoad/godot_sound_manager(/root/SoundManager) 플러그인과 자동 연동되며,
///   헤드리스·테스트 환경에서 플러그인이 없을 경우 내장 듀얼 BGM / SFX 풀로 안전하게 폴백한다.
/// - 판타지 액션 RPG 화자별 보이스 블립(PlayVoiceBlip) 및 기억의 별 차임 지원.
/// </summary>
public partial class AudioManager : Node
{
    public static AudioManager? Instance { get; private set; }

    private Node? _soundManagerNode;
    private AudioStreamPlayer _bgmA = null!;
    private AudioStreamPlayer _bgmB = null!;
    private bool _usingA = true;
    private Tween? _fadeTween;
    private readonly List<AudioStreamPlayer> _sfxPool = [];
    private int _sfxCursor;
    private string _currentBgmPath = "";

    public bool Muted { get; private set; }
    public bool UsingSoundManagerPlugin => _soundManagerNode is not null;

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        _soundManagerNode = GetNodeOrNull("/root/SoundManager");

        _bgmA = new AudioStreamPlayer { Name = "BgmPlayerA" };
        _bgmB = new AudioStreamPlayer { Name = "BgmPlayerB" };
        AddChild(_bgmA);
        AddChild(_bgmB);

        for (int i = 0; i < 10; i++)
        {
            var p = new AudioStreamPlayer { Name = $"SfxPlayer{i}" };
            AddChild(p);
            _sfxPool.Add(p);
        }
    }

    public void SetMuted(bool muted)
    {
        Muted = muted;
        int masterBus = AudioServer.GetBusIndex("Master");
        if (masterBus >= 0)
        {
            AudioServer.SetBusMute(masterBus, muted);
        }
    }

    public void PlayBgm(string resPath, float volumeDb = -8f, float fadeSeconds = 0.75f)
    {
        if (!ResourceLoader.Exists(resPath)) return;

        var stream = ResourceLoader.Load<AudioStream>(resPath);
        if (stream is null) return;
        if (stream is AudioStreamOggVorbis ogg)
        {
            ogg.Loop = true;
        }

        if (_soundManagerNode is not null && _soundManagerNode.HasMethod("play_music"))
        {
            if (_currentBgmPath == resPath && _soundManagerNode.HasMethod("is_music_playing")
                && _soundManagerNode.Call("is_music_playing", stream).AsBool())
            {
                return;
            }
            _currentBgmPath = resPath;
            var variant = _soundManagerNode.Call("play_music", stream, fadeSeconds);
            if (variant.Obj is AudioStreamPlayer smPlayer)
            {
                smPlayer.VolumeDb = volumeDb;
            }
            return;
        }

        var active = _usingA ? _bgmA : _bgmB;
        if (_currentBgmPath == resPath && active.Playing) return;

        _currentBgmPath = resPath;
        _fadeTween?.Kill();

        if (!active.Playing || fadeSeconds <= 0.05f)
        {
            active.Stream = stream;
            active.VolumeDb = volumeDb;
            active.Play();
            return;
        }

        var incoming = _usingA ? _bgmB : _bgmA;
        _usingA = !_usingA;

        incoming.Stream = stream;
        incoming.VolumeDb = -42f;
        incoming.Play();

        _fadeTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process).SetParallel(true);
        _fadeTween.TweenProperty(incoming, "volume_db", volumeDb, fadeSeconds);
        _fadeTween.TweenProperty(active, "volume_db", -42f, fadeSeconds);
        var outgoing = active;
        _fadeTween.Chain().TweenCallback(Callable.From(() => outgoing.Stop()));
    }

    public void StopBgm(float fadeSeconds = 0.5f)
    {
        _currentBgmPath = "";
        if (_soundManagerNode is not null && _soundManagerNode.HasMethod("stop_music"))
        {
            _soundManagerNode.Call("stop_music", fadeSeconds);
            return;
        }
        _fadeTween?.Kill();
        _bgmA.Stop();
        _bgmB.Stop();
    }

    public void PlaySfx(string resPath, float volumeDb = -4f, float pitchJitter = 0.06f, float basePitch = 1f)
    {
        if (Muted || !ResourceLoader.Exists(resPath)) return;
        var stream = ResourceLoader.Load<AudioStream>(resPath);
        if (stream is null) return;

        float pitch = Mathf.Max(0.4f, basePitch + (float)GD.RandRange(-pitchJitter, pitchJitter));

        if (_soundManagerNode is not null && _soundManagerNode.HasMethod("play_sound_with_pitch"))
        {
            var variant = _soundManagerNode.Call("play_sound_with_pitch", stream, pitch);
            if (variant.Obj is AudioStreamPlayer smPlayer)
            {
                smPlayer.VolumeDb = volumeDb;
            }
            return;
        }

        var player = _sfxPool[_sfxCursor % _sfxPool.Count];
        _sfxCursor++;
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch;
        player.Play();
    }

    public void PlayUiSfx(string resPath, float volumeDb = -5f, float pitch = 1f)
    {
        if (Muted || !ResourceLoader.Exists(resPath)) return;
        var stream = ResourceLoader.Load<AudioStream>(resPath);
        if (stream is null) return;

        if (_soundManagerNode is not null && _soundManagerNode.HasMethod("play_ui_sound_with_pitch"))
        {
            var variant = _soundManagerNode.Call("play_ui_sound_with_pitch", stream, pitch);
            if (variant.Obj is AudioStreamPlayer smPlayer)
            {
                smPlayer.VolumeDb = volumeDb;
            }
            return;
        }

        PlaySfx(resPath, volumeDb, pitchJitter: 0.01f, basePitch: pitch);
    }

    public void PlayVoiceBlip(string speaker)
    {
        if (Muted) return;
        string s = speaker ?? "";
        string path;
        float pitch;

        if (s.Contains("디오") || s.Contains("해롤드") || s.Contains("페르온") || s.Contains("데스크니스")
            || s.Contains("라시온") || s.Contains("스칼렛") || s.Contains("파비안") || s.Contains("스노리카"))
        {
            path = "res://assets/audio/sfx_voice_deep.ogg";
            pitch = 0.96f;
        }
        else if (s.Contains("별") || s.Contains("기억") || s.Contains("시스템") || s.Contains("파수꾼")
            || s.Contains("코어") || s.Contains("리틀스타") || s.Contains("나레이션") || string.IsNullOrWhiteSpace(s))
        {
            path = "res://assets/audio/sfx_voice_astral.ogg";
            pitch = 1.02f;
        }
        else if (s.Contains("레지스터") || s.Contains("카르텔") || s.Contains("딘") || s.Contains("제이드")
            || s.Contains("기록관") || s.Contains("주막") || s.Contains("병사"))
        {
            path = "res://assets/audio/sfx_voice_warm.ogg";
            pitch = 0.98f;
        }
        else
        {
            path = "res://assets/audio/sfx_voice_soft.ogg";
            pitch = s.Contains("라일락") ? 1.08f : s.Contains("리엘") || s.Contains("아리") ? 1.12f : 1.0f;
        }

        PlaySfx(path, volumeDb: -13f, pitchJitter: 0.045f, basePitch: pitch);
    }

    public void PlaySaveStarChime()
    {
        PlayUiSfx("res://assets/audio/sfx_save_star.ogg", volumeDb: -6f, pitch: 1f);
    }

    public void StopAll()
    {
        _currentBgmPath = "";
        _fadeTween?.Kill();
        if (IsInstanceValid(_soundManagerNode) && _soundManagerNode!.IsInsideTree())
        {
            if (_soundManagerNode.HasMethod("stop_music"))
                _soundManagerNode.Call("stop_music", 0.0f);
            foreach (var child in _soundManagerNode.FindChildren("*", "AudioStreamPlayer", true, false))
            {
                if (child is AudioStreamPlayer asp)
                {
                    asp.Stop();
                    asp.Stream = null;
                }
            }
        }
        if (_bgmA is not null) { _bgmA.Stop(); _bgmA.Stream = null; }
        if (_bgmB is not null) { _bgmB.Stop(); _bgmB.Stream = null; }
        foreach (var p in _sfxPool)
        {
            p.Stop();
            p.Stream = null;
        }
    }

    public override void _ExitTree()
    {
        StopAll();
    }
}

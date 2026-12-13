using Godot;

namespace Sertz.Godot.Autoload;

/// <summary>
/// 검증된 CC-BY 4.0 / CC0 / SoundEffect-Lab 오디오 전용 재생기.
/// </summary>
public partial class AudioManager : Node
{
    public static AudioManager? Instance { get; private set; }

    private AudioStreamPlayer _bgmPlayer = null!;
    private readonly List<AudioStreamPlayer> _sfxPool = [];
    private int _sfxCursor;
    private string _currentBgmPath = "";

    public bool Muted { get; private set; }

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        _bgmPlayer = new AudioStreamPlayer { Name = "BgmPlayer" };
        AddChild(_bgmPlayer);

        for (int i = 0; i < 8; i++)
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

    public void PlayBgm(string resPath, float volumeDb = -8f)
    {
        if (_currentBgmPath == resPath && _bgmPlayer.Playing) return;
        if (!ResourceLoader.Exists(resPath)) return;

        var stream = ResourceLoader.Load<AudioStream>(resPath);
        if (stream is null) return;

        _currentBgmPath = resPath;
        _bgmPlayer.Stream = stream;
        _bgmPlayer.VolumeDb = volumeDb;
        _bgmPlayer.Play();
    }

    public void PlaySfx(string resPath, float volumeDb = -4f, float pitchJitter = 0.06f)
    {
        if (Muted || !ResourceLoader.Exists(resPath)) return;
        var stream = ResourceLoader.Load<AudioStream>(resPath);
        if (stream is null) return;

        var player = _sfxPool[_sfxCursor % _sfxPool.Count];
        _sfxCursor++;
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.PitchScale = 1f + (float)GD.RandRange(-pitchJitter, pitchJitter);
        player.Play();
    }
}

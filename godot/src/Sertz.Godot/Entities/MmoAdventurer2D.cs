using Godot;
using Sertz.Godot.Autoload;
using Sertz.Godot.World;

namespace Sertz.Godot.Entities;

/// <summary>
/// MMORPG 월드 아바타 노드:
/// 1) 실시간 멀티플레이어 원격 플레이어
/// 2) 마을/거점의 라이브 모험가(길드 태그·레벨·말풍선)
/// 3) 파티로 영입한 AI 동료(하루를 따라다니며 함께 전투·힐 지원)
/// </summary>
public partial class MmoAdventurer2D : Node2D
{
    public bool IsPartyCompanion { get; private set; }
    public string CompanionRole { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public int DisplayLevel { get; private set; } = 1;

    private Sprite2D _sprite = null!;
    private Label _nameLabel = null!;
    private Label _bubbleLabel = null!;
    private Vector2 _targetPos;
    private Vector2 _facing = Vector2.Down;
    private CastAnimation _cast = null!;
    private float _actionTimer;
    private float _bubbleTimer;
    private float _wanderTimer;
    private Vector2 _homePos;
    private bool _isRemotePeer;
    private bool _isAmbient;

    public void Configure(
        string name,
        string guild,
        int level,
        string spriteFile,
        Vector2 startPos,
        bool isPartyCompanion = false,
        string role = "",
        bool isRemotePeer = false,
        bool isAmbient = false)
    {
        DisplayName = name;
        DisplayLevel = level;
        IsPartyCompanion = isPartyCompanion;
        CompanionRole = role;
        _isRemotePeer = isRemotePeer;
        _isAmbient = isAmbient;
        Position = startPos;
        _targetPos = startPos;
        _homePos = startPos;

        string id = Path.GetFileNameWithoutExtension(spriteFile);
        if (id is not ("arin" or "yuna" or "seren" or "sion" or "luna" or "kai" or "lilac" or "haru"
            or "lucy" or "fiona" or "harold" or "riel" or "navigator")) id = "union_guide";
        _sprite = new Sprite2D();
        _cast = new CastAnimation(_sprite, id);
        AddChild(_sprite);
        StoryWorld.AddShadow(this);

        string tag = string.IsNullOrWhiteSpace(guild) ? "" : $"<{guild}>\n";
        _nameLabel = new Label
        {
            Text = $"{tag}Lv.{level} {name}",
            Position = new Vector2(-120, -102),
            Size = new Vector2(240, 38),
            HorizontalAlignment = HorizontalAlignment.Center,
            ZIndex = 4,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _nameLabel.AddThemeFontSizeOverride("font_size", 13);
        _nameLabel.AddThemeColorOverride("font_color",
            isPartyCompanion ? new Color("92e4ff") : isRemotePeer ? new Color("ffe478") : new Color("d8f4d0"));
        _nameLabel.AddThemeColorOverride("font_outline_color", new Color("100e1c"));
        _nameLabel.AddThemeConstantOverride("outline_size", 4);
        AddChild(_nameLabel);

        _bubbleLabel = new Label
        {
            Visible = false,
            Position = new Vector2(-130, -144),
            Size = new Vector2(260, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            ZIndex = 6,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _bubbleLabel.AddThemeFontSizeOverride("font_size", 13);
        _bubbleLabel.AddThemeColorOverride("font_color", new Color("ffffff"));
        _bubbleLabel.AddThemeColorOverride("font_outline_color", new Color("0a0a14"));
        _bubbleLabel.AddThemeConstantOverride("outline_size", 5);
        AddChild(_bubbleLabel);
    }

    public void UpdateRemoteTarget(Vector2 pos, bool flipH, int level, string guild)
    {
        _targetPos = pos;
        _sprite.FlipH = flipH;
        if (level != DisplayLevel)
        {
            DisplayLevel = level;
            string tag = string.IsNullOrWhiteSpace(guild) ? "" : $"<{guild}>\n";
            _nameLabel.Text = $"{tag}Lv.{level} {DisplayName}";
        }
    }

    public void ShowSpeechBubble(string text, float duration = 3.2f)
    {
        _bubbleLabel.Text = $"「{text}」";
        _bubbleLabel.Visible = true;
        _bubbleTimer = duration;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Vector2 prevPos = Position;

        if (_bubbleTimer > 0f)
        {
            _bubbleTimer -= dt;
            if (_bubbleTimer <= 0f) _bubbleLabel.Visible = false;
        }

        if (_isRemotePeer)
        {
            Position = Position.Lerp(_targetPos, Mathf.Clamp(dt * 12f, 0f, 1f));
        }
        else if (_isAmbient)
        {
            _wanderTimer -= dt;
            if (_wanderTimer <= 0f)
            {
                _wanderTimer = (float)GD.RandRange(3.5, 7.5);
                var offset = new Vector2((float)GD.RandRange(-64.0, 64.0), (float)GD.RandRange(-42.0, 42.0));
                _targetPos = _homePos + offset;
                if (GD.Randf() < 0.25f)
                {
                    string[] chatter = ["파티 구해요~", "칼리야 보스 같이 가실 분?", "오늘 브금 너무 좋다...", "거래소 물약 싸네요!", "기억의 별 찾으셨나요?"];
                    ShowSpeechBubble(chatter[GD.Randi() % chatter.Length], 3.0f);
                }
            }
            var deltaPos = _targetPos - Position;
            if (deltaPos.Length() > 6f)
            {
                Position += deltaPos.Normalized() * 52f * dt;
            }
        }
        else if (IsPartyCompanion)
        {
            TickPartyCompanion(dt);
        }

        Vector2 moved = Position - prevPos;
        bool moving = moved.LengthSquared() > 0.04f;
        if (moving) _facing = moved.Normalized();

        if (!_cast.Recover(dt)) _cast.Move(dt, _facing, moving);
    }

    private void TickPartyCompanion(float dt)
    {
        var player = GetTree().GetFirstNodeInGroup("player") as HaruPlayer2D;
        if (player is null || !IsInstanceValid(player)) return;

        var enemy = GetTree().GetNodesInGroup("enemies")
            .OfType<IDamageableActor>()
            .Where(e => e.IsAlive)
            .MinBy(e => e.ActorPosition.DistanceSquaredTo(Position));

        Vector2 followGoal = player.GlobalPosition + new Vector2(CompanionRole == "탱커" ? 64 : -68, CompanionRole == "힐러" ? -46 : 44);
        Vector2 moveGoal = (enemy is not null && CompanionRole != "힐러") ? enemy.ActorPosition : followGoal;
        float stopDist = enemy is not null ? (CompanionRole == "원거리" ? 190f : 68f) : 48f;

        Vector2 toGoal = moveGoal - GlobalPosition;
        if (toGoal.Length() > stopDist)
        {
            GlobalPosition += toGoal.Normalized() * 210f * dt;
            _sprite.FlipH = toGoal.X < 0;
        }

        _actionTimer -= dt;
        if (_actionTimer > 0f) return;

        if (CompanionRole == "힐러" && player.CurrentHp < player.MaxHp)
        {
            _actionTimer = 4.2f;
            _cast.Strike(CastPose.Skill2, player.GlobalPosition - GlobalPosition);
            player.HealAmount(28);
            if (GetParent() is Node p)
            {
                FloatingPopup2D.Spawn(p, player.GlobalPosition, "+28 파티 치유", new Color("86ffb8"), 16);
            }
            ShowSpeechBubble("빛의 가호!", 1.8f);
            return;
        }

        if (enemy is not null && enemy.ActorPosition.DistanceTo(GlobalPosition) <= (CompanionRole == "원거리" ? 250f : 105f))
        {
            _actionTimer = CompanionRole == "원거리" ? 1.35f : 1.15f;
            _facing = (enemy.ActorPosition - GlobalPosition).Normalized();
            _cast.Strike(CastPose.Attack, _facing);
            int dmg = Math.Max(10, (GameState.Instance?.Progression.Level ?? 1) * 4 + (CompanionRole == "원거리" ? 14 : 10));
            enemy.ApplyCombatHit(dmg, _facing * 60f, enemy.CurrentStatuses, null, false);
        }
    }
}

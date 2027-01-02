using Godot;
using Sertz.Core.Combat;

namespace Sertz.Godot.Ui;

// Shared by the two input layouts. A blocked skill still accepts buffered input.
internal readonly record struct SkillFace(Texture2D Art, string Label, string Value, string Overlay, bool Ready)
{
    internal static string Aura(HaruSkillSpec spec, int cost) => cost == 0 ? $"+{spec.SwordAuraGain}" : $"−{cost}";
    internal Color Tint => !Ready ? new("ffb595") : Value.StartsWith('+') ? new("85f9db") : OathUi.Gold;

    internal void Paint(Control owner, Rect2 rect, Color edge, int fontSize)
    {
        owner.DrawStyleBox(PixelBox.Shared(new("100d26"), edge, 3), rect.Grow(5));
        owner.DrawTextureRect(Art, rect, false, Ready ? Colors.White : new Color("9995ad"));
        if (Overlay.Length == 0) return;
        owner.DrawRect(rect, new Color("090820aa"));
        var at = new Vector2(rect.Position.X - 12, rect.GetCenter().Y + fontSize * .36f);
        var font = owner.GetThemeDefaultFont();
        owner.DrawStringOutline(font, at, Overlay, HorizontalAlignment.Center, rect.Size.X + 24, fontSize, 5, OathUi.Ink);
        owner.DrawString(font, at, Overlay, HorizontalAlignment.Center, rect.Size.X + 24, fontSize, Colors.White);
    }
}

public partial class CombatHudController
{
    public event Action<string>? HotkeyPressed;
    private static readonly string[] Actions = ["skill_1", "skill_2", "skill_3", "skill_4", "dash", "awaken"];
    private static readonly string[] Keys = ["Q", "E", "R", "F", "Space", "V"];
    private static readonly Color[] Edges = [new("ff8e91"), new("79dfff"), new("d6a4ff"), new("ffdc83"), new("97e3ff"), new("ffac79")];
    private readonly Button[] _sockets = new Button[6];
    private readonly Texture2D?[] _bindings = new Texture2D?[6];
    private readonly SkillFace[] _faces = new SkillFace[6];
    private readonly Texture2D[] _arts = new Texture2D[6];
    private readonly (int Time, int Amount, bool Ready, bool Miss)?[] _lastFace = new (int, int, bool, bool)?[6];
    private FamilyStyle? _shownStyle;
    private HaruSkillId _missedSkill;
    private double _missTimer;

    private void BuildHotbar()
    {
        var belt = new TextureRect
        {
            Name = "BottomCenter", Texture = GD.Load<Texture2D>("res://assets/ui/crossguard.png"),
            TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(belt);
        belt.SetAnchorsPreset(LayoutPreset.CenterBottom);
        belt.OffsetLeft = -546;
        belt.OffsetRight = 546;
        belt.OffsetTop = -182;
        belt.OffsetBottom = -20;

        for (int i = 0; i < Actions.Length; i++)
        {
            int slot = i;
            int column = i == 4 ? 0 : i == 5 ? 5 : i + 1;
            var button = _sockets[i] = new Button
            {
                Name = Actions[i], Flat = true, FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                Position = new(84 + column * 156, 0), Size = new(144, 144),
                ActionMode = BaseButton.ActionModeEnum.Press,
            };
            button.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            button.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
            button.Pressed += () => HotkeyPressed?.Invoke(Actions[slot]);
            button.Draw += () => DrawSocket(button, slot);
            belt.AddChild(button);
        }
    }

    private void DrawSocket(Button button, int slot)
    {
        var face = _faces[slot];
        if (face.Art == null) return;
        var font = button.GetThemeDefaultFont();
        bool hover = button.IsHovered();
        var edge = hover ? Colors.White : face.Ready ? Edges[slot] : new Color("857a9c");
        int y = button.ButtonPressed ? 14 : hover ? 4 : 9;
        face.Paint(button, new Rect2(24, y, 96, 96), edge, face.Overlay == "대상 없음" ? 21 : 31);
        if (_bindings[slot] is { } icon)
            button.DrawTextureRect(icon, new Rect2(0, y - 9, 48, 48), false);
        else
        {
            int width = slot == 4 ? 76 : 38;
            button.DrawStyleBox(PixelBox.Shared(OathUi.Ink, edge, 3), new Rect2(5, y - 8, width, 36));
            button.DrawString(font, new Vector2(5, y + 19), Keys[slot], HorizontalAlignment.Center, width, slot == 4 ? 20 : 24, Colors.White);
        }
        float nameWidth = font.GetStringSize(face.Label, fontSize: 22).X;
        float valueWidth = face.Value.Length == 0 ? 0 : 8 + font.GetStringSize(face.Value, fontSize: 22).X;
        float x = Mathf.Round((144 - nameWidth - valueWidth) * .5f);
        button.DrawString(font, new Vector2(x, 137), face.Label, fontSize: 22, modulate: Colors.White);
        button.DrawString(font, new Vector2(x + nameWidth + 8, 137), face.Value, fontSize: 22, modulate: face.Tint);
    }

    private void RefreshControllerIcons(bool gamepad = false)
    {
        if (OathUi.Touch) return;
        for (int i = 0; i < Actions.Length; i++)
        {
            _bindings[i] = gamepad ? ControllerIconHelper.ResolveIcon(this, Actions[i]) : null;
            _sockets[i].QueueRedraw();
        }
        ControllerIconHelper.ApplyToButton(_portalButton, "key/g", 34);
    }

    public void ShowNoSkillTarget(HaruSkillId skill)
    {
        _missedSkill = skill;
        _missTimer = .95;
    }

    public void UpdateSkillCooldowns(HaruSwordsmanship sword, int dashCooldownMs)
    {
        if (_shownStyle != sword.Style)
        {
            _shownStyle = sword.Style;
            _missTimer = 0;
            Array.Clear(_lastFace);
            for (int i = 0; i < 4; i++) _arts[i] = ItemArt.Skill(_shownStyle.Family, i);
            _arts[4] ??= ItemArt.Skill("common", 0);
            _arts[5] ??= ItemArt.Skill("common", 1);
        }
        for (int i = 0; i < 4; i++)
        {
            var id = (HaruSkillId)i;
            int cost = sword.AuraCost(id);
            int time = sword.GetCooldownMs(id);
            bool ready = time == 0 && sword.SwordAura >= cost;
            Update(i, time, cost, ready, ready && _missTimer > 0 && _missedSkill == id);
        }
        Update(4, dashCooldownMs, 0, dashCooldownMs == 0);
        Update(5, sword.BerserkerRemainingMs, (int)sword.Resonance, sword.IsBerserkerActive || sword.Resonance >= HaruSwordsmanship.MaxResonance);
    }

    private void Update(int slot, int ms, int amount, bool ready, bool miss = false)
    {
        int time = (ms + 99) / 100;
        if (_lastFace[slot] == (time, amount, ready, miss)) return;
        _lastFace[slot] = (time, amount, ready, miss);
        var spec = slot < 4 ? _shownStyle!.Skill((HaruSkillId)slot) : null;
        string label = spec?.Label ?? (slot == 4 ? "회피" : time > 0 ? "폭주" : "각성");
        string value = spec != null ? SkillFace.Aura(spec, amount) : slot == 4 || time > 0 ? "" : ready ? "가능" : $"{amount}%";
        string overlay = time > 0 ? $"{time / 10.0:0.0}" : miss ? "대상 없음" : "";
        var face = _faces[slot] = new SkillFace(_arts[slot], label, value, overlay, ready);
        if (_pad != null) { _pad.SetFace(Actions[slot], face); return; }
        var button = _sockets[slot];
        string detail = spec != null ? $"{spec.Name}  ·  {spec.RoleTag}  ·  검기 {value}" : slot == 4 ? "회피  ·  적의 공격 직전에 사용" : "각성  ·  공명 100에서 9초간 폭주";
        button.TooltipText = spec != null && time == 0 && !ready ? detail + "  ·  검기 부족" : detail;
        button.AccessibilityName = $"{Keys[slot]} {button.TooltipText} {overlay}";
        button.QueueRedraw();
    }
}

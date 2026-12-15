using Godot;
using Sertz.Godot.Autoload;

namespace Sertz.Godot.Ui;

/// <summary>
/// 좌측 상단 파티원 프레임(파티 시너지·동료 목록·실시간 멀티플레이어 인원 표시).
/// </summary>
public partial class MmoPartyFrame : Control
{
    private Label _label = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopLeft);
        OffsetLeft = 14;
        OffsetTop = 140;
        OffsetRight = 278;
        OffsetBottom = 300;

        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.06f, 0.125f, 0.86f),
            BorderColor = new Color("c9a55c"),
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(6);
        style.ContentMarginLeft = 10;
        style.ContentMarginRight = 10;
        style.ContentMarginTop = 6;
        style.ContentMarginBottom = 6;

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);

        _label = new Label { MouseFilter = MouseFilterEnum.Ignore };
        _label.AddThemeFontSizeOverride("font_size", 13);
        _label.AddThemeColorOverride("font_color", new Color("dff4ff"));
        panel.AddChild(_label);

        var net = MmoNetworkManager.Instance;
        if (net is not null)
        {
            net.PartyChanged += Refresh;
            net.ConnectionChanged += Refresh;
        }
        Refresh();
    }

    public override void _ExitTree()
    {
        var net = MmoNetworkManager.Instance;
        if (net is not null)
        {
            net.PartyChanged -= Refresh;
            net.ConnectionChanged -= Refresh;
        }
    }

    public void Refresh()
    {
        var net = MmoNetworkManager.Instance;
        if (net is null) { Visible = false; return; }

        int totalParty = net.ActiveCompanionIds.Count + net.RemotePeers.Count;
        Visible = totalParty > 0;
        if (!Visible) return;

        var lines = new List<string> { $"✦ 파티 구성 ({totalParty + 1}/4) · 보너스 EXP +{totalParty * 10}%" };
        foreach (string id in net.ActiveCompanionIds)
        {
            var spec = MmoNetworkManager.AllCompanions.FirstOrDefault(c => c.Id == id);
            if (spec is not null) lines.Add($"▸ {spec.Name} [{spec.Role}] · 동행 중");
        }
        foreach (var peer in net.RemotePeers.Values.Take(3))
        {
            lines.Add($"★ {peer.Nickname} Lv.{peer.Level} · 온라인");
        }
        _label.Text = string.Join("\n", lines);
    }
}

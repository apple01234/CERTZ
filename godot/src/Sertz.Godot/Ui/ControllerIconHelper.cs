using Godot;

namespace Sertz.Godot.Ui;

/// <summary>
/// ControllerIcons(addons/controller_icons) 오토로드 C# 브리지.
/// 키보드·Xbox·PlayStation·Switch 입력 장치 전환에 맞춰 동적 아이콘 텍스처를 반환한다.
/// </summary>
public static class ControllerIconHelper
{
    public static Node? GetAutoload(Node context) =>
        context.GetTree()?.Root.GetNodeOrNull<Node>("ControllerIcons");

    public static Texture2D? ResolveIcon(Node context, string path)
    {
        var ci = GetAutoload(context);
        if (ci is null) return null;
        var res = ci.Call("parse_path", path);
        return res.VariantType == Variant.Type.Object ? res.As<Texture2D>() : null;
    }

    public static void ApplyToButton(Button button, string path, int iconWidth = 22)
    {
        var tex = ResolveIcon(button, path);
        if (tex is null) return;
        button.Icon = tex;
        button.ExpandIcon = true;
        button.AddThemeConstantOverride("icon_max_width", iconWidth);
    }
}

using Godot;

namespace Sertz.Godot.World;

/// <summary>
/// Lit(addons/lit) 2D 동적 조명 플러그인 통합 헬퍼.
/// - LitTileMapLayer: 타일맵에 실시간 다중 포인트 라이트 수신기(lit_receiver) 적용
/// - LitPointLight2D: 횃불·포털·기억의 별·메아리 꽃·무명의 검·하루 오라 동적 광원 부착
/// - LitCanvasModulate: 구역 무드별 글로벌 환경광 제어 (네이티브 CanvasModulate 중복 방지)
/// </summary>
public static class LitLightingHelper
{
    private const string LitTileMapScript = "res://addons/lit/nodes/lit_tile_map_layer.gd";
    private const string LitPointLightScript = "res://addons/lit/nodes/lit_point_light_2d.gd";
    private const string LitAmbientScript = "res://addons/lit/nodes/lit_canvas_modulate.gd";

    public static TileMapLayer CreateTileMapLayer()
    {
        var script = ResourceLoader.Load<GDScript>(LitTileMapScript);
        if (script is not null && script.New().AsGodotObject() is TileMapLayer litLayer)
        {
            return litLayer;
        }
        return new TileMapLayer();
    }

    public static Node2D? AttachPointLight(
        Node2D parent,
        Vector2 offset,
        Color color,
        float range,
        float energy = 0.85f,
        float falloff = 1.25f,
        string name = "LitPointLight")
    {
        var script = ResourceLoader.Load<GDScript>(LitPointLightScript);
        if (script is null || script.New().AsGodotObject() is not Node2D light)
            return null;

        light.Name = name;
        light.Position = offset;
        light.Set("color", color);
        light.Set("range", range);
        light.Set("energy", energy);
        light.Set("falloff", falloff);
        light.Set("shadow_enabled", false);
        parent.AddChild(light);
        return light;
    }

    public static Node2D? EnsureAmbient(Node parent, Color color, float energy = 1.0f)
    {
        var existing = parent.GetNodeOrNull<Node2D>("LitAmbient");
        if (existing is not null)
        {
            existing.Set("color", color);
            existing.Set("ambient_energy", energy);
            return existing;
        }

        var script = ResourceLoader.Load<GDScript>(LitAmbientScript);
        if (script is null || script.New().AsGodotObject() is not Node2D ambient)
            return null;

        ambient.Name = "LitAmbient";
        ambient.Set("color", color);
        ambient.Set("ambient_energy", energy);
        parent.AddChild(ambient);
        return ambient;
    }
}

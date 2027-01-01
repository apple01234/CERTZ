using Godot;

namespace Sertz.Godot.Ui;

/// <summary>Artwork from the project's existing pixel icon set. The same key is used in every menu.</summary>
internal static class ItemArt
{
    private static readonly string[] WarriorArt = ["crimson", "starlight", "resonance", "issen"];

    internal static Texture2D Skill(string family, int slot)
    {
        int row = family switch { "ranger" => 0, "mage" => 1, "thief" => 2, "pirate" => 3, _ => -1 };
        if (row < 0) return GD.Load<Texture2D>($"res://assets/ui/phaser_skill_{WarriorArt[slot]}.webp");
        return new AtlasTexture
        {
            Atlas = GD.Load<Texture2D>("res://assets/ui/family_skills.png"),
            Region = new Rect2(slot * 24, row * 24, 24, 24),
        };
    }

    internal static Texture2D Icon(string key)
    {
        string path = key switch
        {
            "hp" => "Potions/potion_007_large_red",
            "mp" => "Potions/potion_008_large_blue",
            "shop" => "Chests/chest_006_gold_open",
            "purse" => "Materials/materials_021_coin_pouch",
            "book" => "Tools/tools_008_book_blue",
            "weapon_1" or "dag_rusty" or "sfw_cave" or "sfw_duskrealm" or "dag_void" => "Weapons/weapons_002_dagger",
            "cutlass_deck" or "ancient_twin_oath_blade" => "Weapons/weapons_006_scimitar",
            "bow_forest" or "bow_aurora" => "Weapons/weapons_009_bow",
            "gun_broadside" => "Weapons/weapons_003_crossbow",
            "sfw_fairyglade" => "Weapons/weapons_014_crystal_staff_blue",
            "staff_arcana" => "Weapons/weapons_013_short_wand_orb",
            "weapon" or "weapon_2" or "weapon_4" or "sfw_kingdom" or "oath_serrated_ancient_edge" => "Weapons/weapons_001_sword",
            "armor_1" => "Armor/armor_004_robe",
            "armor" or "armor_3" or "armor_4" or "armor_6" or "mythic_armor" => "Armor/armor_009_armor_chest",
            _ when key.StartsWith("sfa_", StringComparison.Ordinal) => "Armor/armor_009_armor_chest",
            "sfr_forest" or "ring_guard" => "Materials/materials_024_gem",
            "sfr_fairyglade" or "oath_starlight_pendant_echo" => "Materials/materials_023_diamond",
            "sfr_cave" or "pendant_arcane" => "Materials/materials_015_fragment_purple",
            "sfr_abyss" or "ring_vital" or "pendant_vital" => "Materials/materials_014_fragment_red",
            "oath_crimson_circulation" => "Tools/tools_010_scroll_red",
            "oath_volt_dash_coil" => "Armor/armor_011_armor_boots",
            "oath_frost_finisher_seal" => "Tools/tools_012_scroll_blue",
            "resonant_glass_vow" => "Tools/tools_024_wine_glass",
            "resonant_berserker_heart" => "Materials/materials_009_ore_red",
            "resonant_chain_capacitor" => "Materials/materials_007_ore_blue",
            "resonant_executioner_brand" => "Weapons/weapons_005_axe",
            "ancient_nameless_resonance" => "Tools/tools_005_key_gold",
            "resonant_mirror_step" => "Tools/tools_018_feather",
            "ancient_storm_overload_prism" => "Materials/materials_023_diamond",
            "resonant_frostblood_prism" => "Materials/materials_012_fragment_blue",
            "ancient_trinity_catalyst" => "Materials/materials_010_ore_purple",
            _ => "Materials/materials_024_gem",
        };
        return GD.Load<Texture2D>($"res://Icons/{path}.png");
    }

    // Palette variants preserve the silhouette of each equipment family.
    internal static Color Tint(string key) => new(key switch
    {
        "sfa_forest" or "bow_forest" => "7aedac",
        "sfa_kingdom" or "sfw_kingdom" => "ffdf91",
        "sfa_emberland" => "ff805e",
        "sfa_frostland" or "bow_aurora" => "76deff",
        "sfa_cave" or "sfw_cave" => "ad87fe",
        "sfa_duskrealm" or "sfw_duskrealm" => "f8a9cf",
        "sfa_abyss" or "weapon_4" or "armor_6" or "dag_void" => "8d91f0",
        "mythic_armor" => "ffbc4c",
        "dag_rusty" => "d7926e",
        "armor_4" => "a3bacf",
        _ => "ffffff",
    });

    internal static TextureRect Picture(Texture2D icon, float size, bool dim = false) => new()
    {
        Texture = icon,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        CustomMinimumSize = Vector2.One * size,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        SelfModulate = dim ? new Color(.55f, .60f, .72f, .7f) : Colors.White,
    };

    // The existing PixelFX hit-spark atlas. Bind the tween to the slot, even while the game is paused.
    internal static void Flash(TextureRect slot)
    {
        var sheet = GD.Load<Texture2D>("res://assets/story/hit-spark.png");
        var spark = new Sprite2D
        {
            Texture = sheet, Hframes = sheet.GetWidth() / 136, Vframes = sheet.GetHeight() / 80,
            Position = slot.CustomMinimumSize / 2, Scale = Vector2.One * .67f,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        slot.AddChild(spark);
        var tween = spark.CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
        tween.TweenProperty(spark, "frame", 15, .28);
        tween.TweenCallback(Callable.From(spark.QueueFree));
    }
}

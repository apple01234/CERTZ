using Godot;
using Sertz.Core.Progression;
using Sertz.Core.Relics;
using Sertz.Core.World;

namespace Sertz.Godot.Autoload;

/// <summary>
/// Rubonnek InventoryManager(addons/rubonnek.inventory_manager) 실시간 동기화 브리지.
/// CharacterProgression의 물약·장비·유물·골드를 ItemRegistry + InventoryManager 슬롯으로 반영해
/// Godot 에디터의 Inventory Manager Viewer 디버거와 런타임 인벤토리 조회를 지원한다.
/// </summary>
public sealed class InventoryPluginBridge
{
    private const string RegistryScriptPath = "res://addons/rubonnek.inventory_manager/runtime/item_registry.gd";
    private const string ManagerScriptPath = "res://addons/rubonnek.inventory_manager/runtime/inventory_manager.gd";

    public const int ItemIdHpPotion = 1;
    public const int ItemIdMpPotion = 2;
    public const int ItemIdGold = 3;
    private const int EquipmentBaseId = 100;
    private const int RelicBaseId = 500;

    private RefCounted? _registry;
    private RefCounted? _manager;
    private readonly Dictionary<string, int> _keyToId = new(StringComparer.Ordinal);
    private int _nextEquipId = EquipmentBaseId;
    private int _nextRelicId = RelicBaseId;

    public bool IsReady => _registry is not null && _manager is not null;

    public void Initialize(WorldCatalog? catalog)
    {
        var regScript = ResourceLoader.Load<GDScript>(RegistryScriptPath);
        var mgrScript = ResourceLoader.Load<GDScript>(ManagerScriptPath);
        if (regScript is null || mgrScript is null) return;

        _registry = regScript.New().AsGodotObject() as RefCounted;
        if (_registry is null) return;

        _registry.Call("add_item", ItemIdHpPotion, "HP 회복 물약", "체력을 즉시 회복하는 확정형 회복약", Variant.From<Texture2D?>(null), 99);
        _registry.Call("add_item", ItemIdMpPotion, "MP 검기 물약", "검기와 기력을 보충하는 회복약", Variant.From<Texture2D?>(null), 99);
        _registry.Call("add_item", ItemIdGold, "골드", "라일락 월드 공용 화폐", Variant.From<Texture2D?>(null), 999999);

        if (catalog is not null)
        {
            foreach (var eq in catalog.Document.Equipment)
            {
                if (_keyToId.ContainsKey(eq.Key)) continue;
                int id = _nextEquipId++;
                _keyToId[eq.Key] = id;
                _registry.Call("add_item", id, eq.Name, $"[{eq.Kind}] ATK+{eq.Atk} DEF+{eq.Def} HP+{eq.Hp}", Variant.From<Texture2D?>(null), 1);
            }
        }

        foreach (var relic in RelicCatalog.All)
        {
            string key = "relic:" + relic.Id;
            if (_keyToId.ContainsKey(key)) continue;
            int id = _nextRelicId++;
            _keyToId[key] = id;
            _registry.Call("add_item", id, relic.Name, relic.RuleSummary, Variant.From<Texture2D?>(null), 1);
        }

        _manager = mgrScript.New(_registry).AsGodotObject() as RefCounted;
        _manager?.Call("resize", 64);
    }

    public void Sync(CharacterProgression prog, IReadOnlyList<RelicDefinition> relics)
    {
        if (_manager is null || _registry is null) return;

        _manager.Call("clear");
        if (prog.HpPotions > 0) _manager.Call("add", ItemIdHpPotion, prog.HpPotions);
        if (prog.MpPotions > 0) _manager.Call("add", ItemIdMpPotion, prog.MpPotions);
        if (prog.Gold > 0) _manager.Call("add", ItemIdGold, prog.Gold);

        foreach (string eqKey in prog.OwnedEquipmentKeys)
        {
            if (_keyToId.TryGetValue(eqKey, out int id))
                _manager.Call("add", id, 1);
        }

        foreach (var relic in relics)
        {
            if (_keyToId.TryGetValue("relic:" + relic.Id, out int id))
                _manager.Call("add", id, 1);
        }
    }

    public int GetTotal(int itemId)
    {
        if (_manager is null) return 0;
        return _manager.Call("get_item_total", itemId).AsInt32();
    }

    public int UsedSlotCount()
    {
        if (_manager is null) return 0;
        return _manager.Call("size").AsInt32() - _manager.Call("get_empty_slot_count").AsInt32();
    }
}

extends Node
## SERTZ EnemyActor2D용 Beehave Behavior Tree 브리지.
## - 모바일(Android) 성능을 고려해 tick_rate = 6 (~10Hz)로 전술 의사결정을 갱신한다.
## - 블랙보드(hp_ratio, distance, is_stunned, archetype)를 평가해 현재 전술 태그(active_tactic)를 결정한다.

const BEEHAVE_TREE_SCRIPT := "res://addons/beehave/nodes/beehave_tree.gd"
const SELECTOR_SCRIPT := "res://addons/beehave/nodes/composites/selector.gd"

var active_tactic: String = "PATROL"
var _tree: Node = null
var _blackboard: Node = null

class SertzTacticLeaf extends ActionLeaf:
	var tactic_name: String = "PATROL"
	var check_fn: Callable

	func _init(p_name: String, p_check: Callable) -> void:
		name = "Leaf_" + p_name
		tactic_name = p_name
		check_fn = p_check

	func tick(actor: Node, blackboard: Blackboard) -> int:
		if check_fn.is_valid() and bool(check_fn.call(actor, blackboard)):
			blackboard.set_value("active_tactic", tactic_name)
			return SUCCESS
		return FAILURE

func _ready() -> void:
	if not ResourceLoader.exists(BEEHAVE_TREE_SCRIPT) or not ResourceLoader.exists(SELECTOR_SCRIPT):
		return

	var tree_script := load(BEEHAVE_TREE_SCRIPT) as GDScript
	var selector_script := load(SELECTOR_SCRIPT) as GDScript
	if tree_script == null or selector_script == null:
		return

	_tree = Node.new()
	_tree.name = "EnemyBeehaveTree"
	_tree.set_script(tree_script)
	_blackboard = Blackboard.new()
	_blackboard.name = "EnemyBlackboard"
	add_child(_blackboard)
	_tree.set("tick_rate", 6)
	_tree.set("actor_node_path", NodePath("../.."))
	_tree.set("blackboard", _blackboard)

	var root_selector := Node.new()
	root_selector.name = "TacticSelector"
	root_selector.set_script(selector_script)

	root_selector.add_child(SertzTacticLeaf.new("STUNNED", func(_a, bb):
		return bool(bb.get_value("is_stunned", false))
	))
	root_selector.add_child(SertzTacticLeaf.new("DESPERATE_PRESS", func(_a, bb):
		return float(bb.get_value("hp_ratio", 1.0)) <= 0.30
	))
	root_selector.add_child(SertzTacticLeaf.new("KITE_VOLLEY", func(_a, bb):
		return int(bb.get_value("archetype", 0)) == 1 and float(bb.get_value("distance", 999.0)) < 240.0
	))
	root_selector.add_child(SertzTacticLeaf.new("GUARD_ZONE", func(_a, bb):
		return int(bb.get_value("archetype", 0)) == 2 and float(bb.get_value("distance", 999.0)) < 170.0
	))
	root_selector.add_child(SertzTacticLeaf.new("AGGRO_CHARGE", func(_a, bb):
		return float(bb.get_value("distance", 999.0)) < 360.0
	))
	root_selector.add_child(SertzTacticLeaf.new("PATROL", func(_a, _bb):
		return true
	))

	_tree.add_child(root_selector)
	add_child(_tree)

func sync_blackboard(hp_ratio: float, distance: float, is_stunned: bool, archetype: int) -> void:
	if _tree == null:
		return
	if _blackboard == null:
		_blackboard = _tree.get("blackboard")
	if _blackboard == null:
		return
	_blackboard.set_value("hp_ratio", clampf(hp_ratio, 0.0, 1.0))
	_blackboard.set_value("distance", distance)
	_blackboard.set_value("is_stunned", is_stunned)
	_blackboard.set_value("archetype", archetype)
	active_tactic = str(_blackboard.get_value("active_tactic", active_tactic))

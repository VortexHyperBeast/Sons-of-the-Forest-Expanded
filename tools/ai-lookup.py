#!/usr/bin/env python3
"""Prints how the game sets up the minds of its characters: which actions exist in which state, how long they rest and when they may start.
Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  ai-lookup.py <server folder> <regex for the controller> <regex for the states>"""
import collections, glob, os, re, sys
import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

root, want, states = sys.argv[1], re.compile(sys.argv[2], re.I), re.compile(sys.argv[3], re.I)
data = glob.glob(os.path.join(root, "*_Data"))[0]
main = UnityPy.load(os.path.join(data, "globalgamemanagers"))
version = next(iter(main.files.values())).unity_version if main.files else "2022.2.18f1"


def generator():
    """Not every generator can read every game: the first that knows the type of a mind."""
    for kind in ("AssetsTools", "AssetRipper", "AssetStudio"):
        try:
            made = TypeTreeGenerator(version, kind)
            made.load_local_game(root)
            made.get_nodes_up("Sons.Ai.Vail", "Sons.Ai.Vail.VailController")
            made.get_nodes_up("Sons.Ai.Vail", "Sons.Ai.Vail.Group")
            print("AI read with", kind)
            return made
        except Exception as e:
            print("AI cannot read with", kind, type(e).__name__, e)
    sys.exit(1)


gen = generator()
files = [os.path.join(data, f) for f in ("globalgamemanagers.assets", "resources.assets") if os.path.exists(os.path.join(data, f))]
files += [f for f in glob.glob(os.path.join(data, "sharedassets*.assets"))]
env = UnityPy.load(*files)
env.typetree_generator = gen
WANTED = {"VailController", "Group", "ConditionSet", "MaeSequence", "VailActor"}
names, found, scripts = collections.Counter(), collections.defaultdict(dict), {}


def script_of(obj):
    mono = obj.parse_monobehaviour_head()
    pointer = mono.m_Script
    key = (obj.assets_file.name, pointer.m_FileID, pointer.m_PathID)
    if key not in scripts:
        try:
            script = pointer.deref_parse_as_object()
            scripts[key] = (script.m_Namespace, script.m_ClassName)
        except Exception as e:
            scripts[key] = ("?", type(e).__name__)
    return scripts[key], mono.m_Name


for obj in env.objects:
    if obj.type.name != "MonoBehaviour":
        continue
    (space, name), title = script_of(obj)
    names[name] += 1
    if name in WANTED and space.startswith("Sons."):
        found[name][(obj.assets_file.name, obj.path_id)] = (obj, title)
print("AI unity", version, {k: len(v) for k, v in found.items()}, "unread scripts", [n for n in scripts.values() if n[0] == "?"][:3])
print("AI controllers", ", ".join(sorted(t for _, t in found["VailController"].values())))
trees = {}


def tree(obj):
    key = (obj.assets_file.name, obj.path_id)
    if key not in trees:
        trees[key] = obj.parse_as_dict()
    return trees[key]


def follow(owner, pointer):
    if not pointer or not pointer.get("m_PathID"):
        return None, None
    name = owner.assets_file.name if pointer["m_FileID"] == 0 else os.path.basename(owner.assets_file.externals[pointer["m_FileID"] - 1].path)
    for kind in found:
        for (file, path), (obj, title) in found[kind].items():
            if path == pointer["m_PathID"] and file.lower() == name.lower():
                return obj, title
    return None, f"?{name}:{pointer['m_PathID']}"


def short(value):
    """The filled in fields of a condition, without the empty ones."""
    if isinstance(value, dict):
        if "_id" in value and "_name" in value:
            return value["_name"]
        return "{" + " ".join(f"{k.strip('_')}={short(v)}" for k, v in value.items() if v not in (0, "", 0.0, [], None, False) and short(v) not in ("{}", "None", "Invalid", "[]")) + "}"
    if isinstance(value, list):
        return "[" + ",".join(short(v) for v in value) + "]"
    return f"{value:.4g}" if isinstance(value, float) else str(value)


shown = False
for obj, title in sorted(found["VailController"].values(), key=lambda c: c[1]):
    if not want.search(title):
        continue
    for state in tree(obj)["_stateSets"]:
        name = state["_state"]["_name"]
        print("AI ##", title, name, len(state["_groupsList"]), "groups")
        if not states.fullmatch(name):
            continue
        for item in state["_groupsList"]:
            group_obj, group_title = follow(obj, item.get("_group"))
            if group_obj is None:
                print("AI   group", group_title)
                continue
            group = tree(group_obj)
            if not shown:
                shown = True
                print("AI fields of a group", list(group), "of a thought", list((group["_thoughts"] or [{}])[0]))
            set_obj, set_title = follow(group_obj, group.get("_conditionSet"))
            conditions = short(tree(set_obj)["_conditions"]) if set_obj is not None else ""
            print(f"AI   group \"{group['_name']}\" prio {group['_priorityValue'].get('_id')} base {group['_driverBase']:.3g} drivers {short(group['_drivers'])} rest {group['_cooldownMin']:.3g}-{group['_cooldownMax']:.3g}{' after' if group['_startCooldownOnComplete'] else ''}{' SEQ' if group['_sequenceOnly'] else ''} set {set_title}: {conditions}")
            for thought in group["_thoughts"]:
                _, sequence = follow(group_obj, thought["_action"]["_sequence"])
                print(f"AI      -> {sequence} at {thought['_stimuliTargetId']}/{thought['_stimuliQueryType']} {thought['_maxDistance']:.3g} m sort {thought['_stimuliSort']}{' visible' if thought['_visibleCheck'] else ''}{' MUTE' if thought['_mute'] else ''} prio {thought['_runPriority']}/{thought['_runPriorityDelay']:.2g} state {short(thought['_state'])} next {len(thought['_nextGroups'])}: {short(thought['_conditions'])}")

#!/usr/bin/env python3
"""Prints how the game sets up the minds of its characters: which actions exist in which state, how long they rest and when they may start.
Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  ai-lookup.py <server folder> <regex for the controller> <regex for the states>"""
import collections, glob, os, re, sys
sys.stdout.reconfigure(line_buffering=True, errors="replace")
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
                print(f"AI      -> {sequence} at {thought['_stimuliTargetId']}/{thought['_stimuliQueryType']} {thought['_maxDistance']:.3g} m sort {thought['_stimuliSort']}{' visible' if thought['_visibleCheck'] else ''} prio {thought['_runPriority']}/{thought['_runPriorityDelay']:.2g} state {short(thought['_state'])} next {len(thought['_nextGroups'])}: {short(thought['_conditions'])}")

# What can be taken from a body, and what everybody of a kind is made with.
if len(sys.argv) > 4 and sys.argv[4]:
    bodies = re.compile(sys.argv[4], re.I)
    everything = {(o.assets_file.name, o.path_id): o for o in env.objects}

    def target(owner, pointer):
        if not pointer or not pointer.get("m_PathID"):
            return None
        name = owner.assets_file.name if pointer["m_FileID"] == 0 else os.path.basename(owner.assets_file.externals[pointer["m_FileID"] - 1].path)
        return next((o for (file, path), o in everything.items() if path == pointer["m_PathID"] and file.lower() == name.lower()), None)

    def parts_of(go, depth=0):
        """The game object and everything below it."""
        tree_ = go.read_typetree()
        yield go, tree_
        for part in tree_["m_Component"]:
            component = target(go, part.get("component", part))
            if component is not None and component.type.name == "Transform" and depth < 6:
                for child in component.read_typetree()["m_Children"]:
                    below = target(component, child)
                    if below is not None:
                        yield from parts_of(target(below, below.read_typetree()["m_GameObject"]), depth + 1)

    for obj, _ in found["VailActor"].values():
        try:
            holder = target(obj, {"m_FileID": 0, "m_PathID": obj.parse_monobehaviour_head().m_GameObject.m_PathID})
            title = holder.peek_name()
            if not bodies.search(title):
                continue
            actor = tree(obj)
            print("AI body", title, "type", actor.get("_typeId", actor.get("_actorTypeId")), "scale", actor.get("_minMaxScale"), "capsule", actor.get("_capsuleRadius"), actor.get("_capsuleHeight"))
            for field in ("_skinningPickup", "_dyingObject", "_deadObject", "_lootSpawnerObject"):
                go = target(obj, actor.get(field))
                if go is None:
                    print("AI   ", field, "none")
                    continue
                for child, child_tree in parts_of(go):
                    names_ = []
                    for part in child_tree["m_Component"]:
                        component = target(child, part.get("component", part))
                        if component is None or component.type.name != "MonoBehaviour":
                            continue
                        (_, script), _ = script_of(component)
                        names_.append(script)
                        if "pickup" in script.lower():
                            try:
                                data_ = component.parse_as_dict()
                                names_[-1] += f"({short(data_)[:700]})"
                            except Exception as e:
                                names_[-1] += f"({type(e).__name__})"
                    print("AI   ", field, child_tree["m_Name"], names_)
            for field in ("_health", "_healthSettings"):
                if field in actor:
                    settings = target(obj, actor[field]) if isinstance(actor[field], dict) and "m_PathID" in actor[field] else None
                    print("AI   ", field, short(settings.parse_as_dict())[:400] if settings is not None else actor[field])
        except Exception as e:
            print("AI body error", type(e).__name__, str(e)[:120])

# What an action does, step by step: everything the sequence points to, a few levels deep.
if len(sys.argv) > 5 and sys.argv[5]:
    wanted = re.compile(sys.argv[5], re.I)
    all_ = {(o.assets_file.name.lower(), o.path_id): o for o in env.objects}

    def pointers(value):
        if isinstance(value, dict):
            if "m_PathID" in value:
                yield value
            else:
                for v in value.values():
                    yield from pointers(v)
        elif isinstance(value, list):
            for v in value:
                yield from pointers(v)

    def show(obj, depth, seen):
        key = (obj.assets_file.name.lower(), obj.path_id)
        if key in seen or depth > 3:
            return
        seen.add(key)
        try:
            value = obj.parse_as_dict()
        except Exception as e:
            print("AI step", "  " * depth, "read in part", type(e).__name__, str(e)[:300])
            try:
                value = obj.parse_as_dict(check_read=False)
            except Exception as e2:
                raw = obj.get_raw_data()
                print("AI step raw", len(raw), type(e2).__name__, str(e2)[:200], [t.decode() for t in re.findall(rb"[ -~]{4,}", raw)], raw.hex()[:4000])
                return
        kind = script_of(obj)[0][1] if obj.type.name == "MonoBehaviour" else obj.type.name
        print("AI step", "  " * depth, kind, str(value)[:6000])
        for pointer in pointers(value):
            if not pointer.get("m_PathID"):
                continue
            name = obj.assets_file.name if pointer["m_FileID"] == 0 else os.path.basename(obj.assets_file.externals[pointer["m_FileID"] - 1].path)
            below = all_.get((name.lower(), pointer["m_PathID"]))
            if below is not None and below.type.name == "MonoBehaviour":
                show(below, depth + 1, seen)

    for obj, title in found["MaeSequence"].values():
        if wanted.search(title):
            print("AI sequence", title)
            show(obj, 0, set())
    # How long the animations of these names are, and how fast they run.
    for obj in env.objects:
        if obj.type.name == "AnimationClip" and wanted.search(obj.peek_name() or ""):
            clip = obj.parse_as_dict()
            muscle = clip.get("m_MuscleClip", {})
            print("AI clip", clip["m_Name"], muscle.get("m_StartTime"), muscle.get("m_StopTime"), [(e.get("time"), e.get("functionName"), e.get("data")) for e in clip.get("m_Events", [])])
    for obj in env.objects:
        if obj.type.name != "AnimatorController":
            continue
        controller = obj.parse_as_dict()
        print("AI controller", controller["m_Name"])
        if not re.search(sys.argv[1].split("Vail")[0].strip("^") + "Controller", controller["m_Name"]):
            continue
        text = dict(controller["m_TOS"])
        print("AI animator", controller["m_Name"], [(text.get(v["m_ID"]), v["m_Type"]) for v in controller["m_Controller"]["m_Values"]["data"]["m_ValueArray"]])
        clips = []
        for pointer in controller["m_AnimationClips"]:
            name = obj.assets_file.name if pointer["m_FileID"] == 0 else os.path.basename(obj.assets_file.externals[pointer["m_FileID"] - 1].path)
            clips.append(all_.get((name.lower(), pointer["m_PathID"])))
        for number, layer in enumerate(controller["m_Controller"]["m_LayerArray"]):
            layer = layer["data"]
            print("AI layer", controller["m_Name"], number, text.get(layer["m_Binding"]), "machine", layer["m_StateMachineIndex"], "weight", layer["m_DefaultWeight"])
        for number, machine in enumerate(controller["m_Controller"]["m_StateMachineArray"]):
            if number == 0:
                continue
            for index, state in enumerate(machine["data"]["m_StateConstantArray"]):
                state = state["data"]
                title = text.get(state["m_FullPathID"], "?")
                if not wanted.search(title):
                    continue
                ways = [(t["data"]["m_DestinationState"], round(t["data"]["m_TransitionDuration"], 3), round(t["data"]["m_ExitTime"], 3), t["data"].get("m_HasExitTime"), t["data"].get("m_HasFixedDuration"), t["data"].get("m_InterruptionSource"), [(text.get(c["data"]["m_EventID"]), c["data"]["m_ConditionMode"], round(c["data"]["m_EventThreshold"], 2)) for c in t["data"]["m_ConditionConstantArray"]]) for t in state["m_TransitionConstantArray"]]
                used = []
                for blend in state["m_BlendTreeConstantArray"]:
                    for node in blend["data"]["m_NodeArray"]:
                        clip = clips[node["data"]["m_ClipID"]] if node["data"]["m_ClipID"] < len(clips) else None
                        if clip is not None:
                            c = clip.parse_as_dict()
                            used.append((c["m_Name"], round(c["m_MuscleClip"]["m_StopTime"] - c["m_MuscleClip"]["m_StartTime"], 3), [(round(e["time"], 3), e["functionName"], e["data"]) for e in c["m_Events"]]))
                print("AI state", controller["m_Name"], number, index, title, "speed", state["m_Speed"], "loop", state["m_Loop"], "plays", used, "to", ways)

#!/usr/bin/env python3
"""Prints the game's own keys and buttons ("CTL ..."): every action of every action map with its default bindings.
They stand as one JSON text among the texts of the program (global-metadata.dat of the free dedicated server).
  controls-lookup.py <global-metadata.dat>"""
import json, sys

data = open(sys.argv[1], "rb").read()
decoder, found, at = json.JSONDecoder(), 0, 0
while (at := data.find(b'"maps"', at)) >= 0:
    start = data.rfind(b"{", 0, at)
    # The text begins with the name, right before the maps.
    text = data[start:start + 2_000_000].decode("utf-8", "ignore")
    at += 6
    try:
        made, _ = decoder.raw_decode(text)
    except ValueError as e:
        print("CTL not readable at", start, str(e)[:80])
        continue
    found += 1
    print("CTL FILE", made.get("name"))
    for group in made["maps"]:
        print("CTL MAP", group["name"])
        for action in group["actions"]:
            paths = []
            for b in group["bindings"]:
                if b["action"] != action["name"]:
                    continue
                how = b.get("interactions") or ""
                part = f"{b['name']}=" if b.get("isPartOfComposite") or b.get("isComposite") else ""
                paths.append(part + b["path"] + (f" ({how})" if how else ""))
            how = action.get("interactions") or ""
            print(f"CTL {group['name']}/{action['name']}{' (' + how + ')' if how else ''}: {', '.join(paths)}")
print("CTL files", found)

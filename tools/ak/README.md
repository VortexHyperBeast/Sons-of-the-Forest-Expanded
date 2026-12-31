# The AK-74's files

`mods/ExpandedCore/Ak/` is made by `make.py` from two downloads of "FPS AK-74m animations" by Cransh, https://sketchfab.com/3d-models/fps-ak-74m-animations-94be8385c402474cacd39bc096c6ca14 (CC BY 4.0). Its rifle is "AK74M Assault Rifle" by creationwasteland (CC BY). The credit in `THIRD-PARTY-NOTICES.md` must stay.

`python3 -I tools/ak/make.py GLTF ORIGINAL mods/ExpandedCore/Ak`: `GLTF` = the unpacked glTF download, `ORIGINAL` = the unpacked original one (for the textures). Both zips are in the project's files, not here (92 MB).

- `ak.bin`: five meshes (body, bolt, trigger, safety, magazine) and the animations hold, shot, reload, reload2, reloadEmpty at 60 pictures per second. Per picture: place and turn of six parts (the sixth is the second magazine) and of both hands with all finger bones, relative to the rifle. Read by `Logic/AkShape.cs`. The arms of the download are not in it: players keep the game's own.
- `ak-colour.jpg`, `ak-bumps.jpg`, `ak-mask.png` (metal, shade, smoothness): smaller copies of the textures.
- `ak-*.wav`: magazine out and in, bolt, empty click. Made by the script itself out of noise, no recordings. The shot is the game's rifle.

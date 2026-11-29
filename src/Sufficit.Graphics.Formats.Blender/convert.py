# Purpose: convert an FBX or USD (usd, usda, usdc, usdz) file to GLB inside Blender, for Sufficit.Graphics.
#   The scene starts empty; the importer brings meshes, materials, skins and animations, and the glTF exporter writes
#   a +Y-up GLB in metres. Prints "SUFFICIT_RESULT <json>" with what was imported.
# Usage: blender --background --factory-startup --python-exit-code 3 --python convert.py -- <input> <output.glb> [--no-animations]
# Last modified: 2026-11-29
import json
import os
import sys

import bpy

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if len(args) < 2:
    print("SUFFICIT_ERROR usage: convert.py -- <input> <output.glb> [--no-animations]")
    sys.exit(2)
source, target = os.path.abspath(args[0]), os.path.abspath(args[1])
animations = "--no-animations" not in args[2:]
extension = os.path.splitext(source)[1].lower()

bpy.ops.wm.read_factory_settings(use_empty=True)
if extension == ".fbx":
    result = bpy.ops.import_scene.fbx(filepath=source)
elif extension in (".usd", ".usda", ".usdc", ".usdz"):
    result = bpy.ops.wm.usd_import(filepath=source)
else:
    print(f"SUFFICIT_ERROR unsupported input extension {extension}")
    sys.exit(2)
if "FINISHED" not in result:
    print(f"SUFFICIT_ERROR the importer returned {sorted(result)}")
    sys.exit(4)

objects = list(bpy.context.scene.objects)
summary = {
    "blender": bpy.app.version_string,
    "objects": len(objects),
    "meshes": sum(1 for o in objects if o.type == "MESH"),
    "armatures": sum(1 for o in objects if o.type == "ARMATURE"),
    "actions": len(bpy.data.actions),
    "materials": len(bpy.data.materials),
    # USD transform time samples arrive as Transform Cache constraints, not actions: bake them from the timeline.
    "cached": sum(1 for o in objects if any(c.type == "TRANSFORM_CACHE" for c in o.constraints)),
}
if summary["meshes"] == 0:
    print("SUFFICIT_ERROR the input has no meshes")
    sys.exit(5)

options = {"filepath": target, "export_format": "GLB", "export_yup": True, "export_animations": animations}
if animations and summary["cached"] > 0:
    options["export_animation_mode"] = "SCENE"
result = bpy.ops.export_scene.gltf(**options)
if "FINISHED" not in result or not os.path.exists(target):
    print(f"SUFFICIT_ERROR the glTF exporter returned {sorted(result)}")
    sys.exit(6)
print("SUFFICIT_RESULT " + json.dumps(summary))

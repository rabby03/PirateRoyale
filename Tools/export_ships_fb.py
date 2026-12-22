import bpy
import os

print("BLENDER_VERSION", bpy.app.version_string)

# FBX embed only works for images that exist as files: save packed images to disk first, repoint datablocks.
import os as _os
TEX_DIR = "/home/rabby/fbx_textures"
_os.makedirs(TEX_DIR, exist_ok=True)
for img in bpy.data.images:
    if img.source in ('RENDER_RESULT', 'VIEWER'):
        continue
    if "Tex" not in img.name:
        continue
    safe = img.name.replace(" ", "_")
    fpath = _os.path.join(TEX_DIR, safe + ".png")
    try:
        img.filepath_raw = fpath
        img.filepath = fpath
        img.source = 'FILE'
        img.save()
        print("SAVED_IMAGE", img.name, "->", fpath, _os.path.getsize(fpath))
    except Exception as e:
        print("SAVE_IMAGE_FAIL", img.name, e)

# Ensure every generated image is packed (so the exporter can embed it)
for img in bpy.data.images:
    if img.source in ('RENDER_RESULT', 'VIEWER'):
        continue
    try:
        if not img.packed_file:
            img.pack()
            print("PACKED", img.name)
    except Exception as e:
        print("PACK_FAIL", img.name, e)

OUT_DIR = "/home/rabby/fbx_embedded_out"
os.makedirs(OUT_DIR, exist_ok=True)

jobs = [
    ("BLUE TEAM - FLAGSHIP", os.path.join(OUT_DIR, "BlueKing.fbx")),
    ("RED TEAM - FLAGSHIP", os.path.join(OUT_DIR, "RedKing.fbx")),
]

for col_name, out_path in jobs:
    col = bpy.data.collections.get(col_name)
    if col is None:
        print("MISSING_COLLECTION", col_name)
        continue
    # ensure objects are in the active view layer: link them into the scene collection temporarily
    scene_col = bpy.context.scene.collection
    linked = []
    for obj in col.all_objects:
        if obj.name not in scene_col.objects:
            scene_col.objects.link(obj)
            linked.append(obj)
    if linked:
        print("LINKED_OBJECTS", len(linked))
    bpy.ops.object.select_all(action='DESELECT')
    count = 0
    for obj in col.all_objects:
        if obj.type == 'MESH':
            obj.select_set(True)
            count += 1
    print("EXPORTING", col_name, "objects", count, "->", out_path)
    # selection frozen for exporter below
    kwargs = dict(
        filepath=out_path,
        use_selection=True,
        path_mode='COPY',
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        global_scale=1.0,
    )
    try:
        bpy.ops.export_scene.fbx(embed_textures=True, **kwargs)
        print("EXPORT_OK_EMBED", out_path)
    except TypeError as e:
        print("EMBED_PARAM_UNSUPPORTED", e)
        bpy.ops.export_scene.fbx(**kwargs)
        print("EXPORT_OK_NOEMBED", out_path)

print("DONE_EXPORT")

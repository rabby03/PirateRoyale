# Prepare + export the Sea Mine for Unity.
# Source: ~/Downloads/sea_mine.glb (single spiky-ball mesh, Sketchfab
# hierarchy with odd scales, one packed 512px texture, no rig/animation).
# Flatten to one centred mesh (base at z=0), decimate, save texture, FBX.
import bpy, os

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath="/home/rabby/Downloads/sea_mine.glb")

OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/SeaMine.fbx"
TEX_DIR = "/home/rabby/PirateRoyale/Assets/Models/Textures"

mesh = None
for o in bpy.data.objects:
    if o.type == 'MESH':
        mesh = o
        break
print("MESH", mesh.name if mesh else None)

neg_det = mesh.matrix_world.determinant() < 0
print("NEGATIVE_DETERMINANT", neg_det)
bpy.context.view_layer.objects.active = mesh
mesh.select_set(True)
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
if neg_det:
    # Negative-scale chain inverts winding; Unity then shades the mine
    # black from the front. Flip normals back outward.
    mesh.data.flip_normals()
    print("FLIPPED_NORMALS")

# Centre XZ on origin, base at z=0 (verts are in world space after apply).
import mathutils
ws = [v.co for v in mesh.data.vertices]
mn = [min(v[i] for v in ws) for i in range(3)]
mx = [max(v[i] for v in ws) for i in range(3)]
mesh.location = (-(mn[0] + mx[0]) / 2, -(mn[1] + mx[1]) / 2, -mn[2])
print("BOUNDS min", [round(x, 3) for x in mn], "max", [round(x, 3) for x in mx],
      "loc", [round(x, 3) for x in mesh.location])
mesh.name = 'SeaMine'

for o in list(bpy.data.objects):
    if o is not mesh:
        bpy.data.objects.remove(o, do_unlink=True)
print("OBJECTS LEFT", [(o.type, o.name) for o in bpy.data.objects])

dec = mesh.modifiers.new("Decimate", 'DECIMATE')
dec.ratio = 0.55

os.makedirs(TEX_DIR, exist_ok=True)
img = bpy.data.images.get('Image_0')
img.file_format = 'PNG'
path = os.path.join(TEX_DIR, 'SeaMine_Texture.png')
img.filepath_raw = path
img.save()
print("TEX", path, os.path.getsize(path))

mesh.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=False,
    global_scale=1.0,
    apply_unit_scale=True,
    use_space_transform=True,
    bake_space_transform=False,
    object_types={'MESH'},
    use_mesh_modifiers=True,
    mesh_smooth_type='FACE',
    add_leaf_bones=False,
    bake_anim=False,
    path_mode='AUTO',
    embed_textures=False,
    axis_forward='-Z',
    axis_up='Y',
)
print("FBX", OUT_FBX, os.path.getsize(OUT_FBX))
print("MINE_BUILD_DONE")

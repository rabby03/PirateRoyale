# Prepare + export the Pirate Archer for Unity.
# Source: ~/Downloads/pirate_archer/stylized_pirate_archer_3d_character_model_rigged.blend
# The blend already has authored actions (Pirate_Idle 72f, Pirate_Run 48f,
# Pirate_Attack 72f @24fps) — exported as FBX takes. Cleanup:
#  - Bolt's flyaway action (Pirate_Attack_Bolt) deleted; bolt stays loaded.
#  - Raft mesh unparented from the Sketchfab empty hierarchy (world kept).
#  - Body/Raft decimate modifiers (0.1) applied by the FBX exporter.
#  - Packed textures saved at 512px next to the FBX.
import bpy, os

OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/PirateArcher.fbx"
TEX_DIR = "/home/rabby/PirateRoyale/Assets/Models/Textures"

# --- remove arrow animation (object track + action); bolt renamed Arrow ---
bolt = bpy.data.objects.get('Arrow') or bpy.data.objects.get('Bolt')
if bolt and bolt.animation_data:
    bolt.animation_data_clear()
for name in ('Pirate_Attack_Bolt',):
    act = bpy.data.actions.get(name)
    if act:
        bpy.data.actions.remove(act)
        print("REMOVED ACTION", name)

# --- unparent raft mesh, drop the Sketchfab empty hierarchy ---
raft = bpy.data.objects.get('Object_4')
if raft:
    bpy.context.view_layer.objects.active = raft
    raft.select_set(True)
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    raft.select_set(False)
    raft.name = 'RaftMesh'
for name in ('Raft_2', 'GLTF_SceneRootNode', 'root', 'Sketchfab_model', 'Raft'):
    o = bpy.data.objects.get(name)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
        print("REMOVED EMPTY", name)

arm = bpy.data.objects['Pirate_Archer_Rig']

# NOTE on bone-parented props (Crossbow/Bolt -> hand.R, Quiver -> chest):
# Unity's FBX importer flattens bone-parented meshes to the model root, so
# they would be static while the body animates ("bow not moving, arrow not
# seen"). Skinning them 100% in Blender twists them at aim poses (the
# bone-parent inverse rotation double-counts), so instead the Unity
# builder (PrefabFactory.TryAddPirateArcherModel) reparents the prop nodes
# under their bone transforms with world positions preserved. Keep the
# bone parenting as authored here.
print("ACTIONS LEFT", [a.name for a in bpy.data.actions])
print("OBJECTS", [(o.type, o.name) for o in bpy.data.objects])

# --- textures ---
os.makedirs(TEX_DIR, exist_ok=True)
def save_img(img_name, out_name, size):
    img = bpy.data.images[img_name]
    img.scale(size, size)
    img.file_format = 'PNG'
    path = os.path.join(TEX_DIR, out_name)
    img.filepath_raw = path
    img.save()
    print("TEX", path, os.path.getsize(path))
save_img('Image_0', 'PirateArcher_Texture.png', 512)
save_img('Image_0.001', 'PirateArcher_Raft.png', 512)

# --- export ---
for o in bpy.data.objects:
    o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=False,
    global_scale=1.0,
    apply_unit_scale=True,
    use_space_transform=True,
    bake_space_transform=False,
    object_types={'ARMATURE', 'MESH'},
    use_mesh_modifiers=True,
    mesh_smooth_type='FACE',
    add_leaf_bones=False,
    primary_bone_axis='Y',
    secondary_bone_axis='X',
    use_armature_deform_only=True,
    armature_nodetype='NULL',
    bake_anim=True,
    bake_anim_use_all_bones=True,
    bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True,
    bake_anim_step=1.0,
    path_mode='AUTO',
    embed_textures=False,
    axis_forward='-Z',
    axis_up='Y',
)
print("FBX", OUT_FBX, os.path.getsize(OUT_FBX))
print("ARCHER_BUILD_DONE")

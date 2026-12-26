# Prepare + export the Duck Musketeer for Unity.
# Source: ~/Downloads/Duck_Musketeer/duck_musketeer.blend
# The blend has NO armature object (only vertex groups + an Idle action
# whose bones no longer exist), so the rig is reconstructed here from
# weighted-vertex centroids, the musket/muzzle are skinned to Arm.R, the
# loose bullet prop is deleted, and an Attack (recoil) clip is authored.
# Idle locomotion only (duck glides on water like the archer).
import bpy, os, math
from mathutils import Vector, Quaternion

OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/DuckMusketeer.fbx"
TEX_DIR = "/home/rabby/PirateRoyale/Assets/Models/Textures"
FPS = 30

duck = bpy.data.objects['Duck']

# ---------- reconstruct armature from vertex-weight centroids ----------
arm_data = bpy.data.armatures.new("ArmatureData")
arm = bpy.data.objects.new("Armature", arm_data)
bpy.context.scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones

def mk(name, head, tail, parent=None, connect=False):
    b = eb.new(name)
    b.head = head; b.tail = tail
    if parent:
        b.parent = eb[parent]
        b.use_connect = connect
    return b

# Positions derived from dominant-weight centroids (see duck_centroids probe).
mk('Main',     (-0.28, 0.01, -0.03), (-0.45, 0.0, 0.93))
mk('Waist',    (-0.45, 0.0, 0.93),   (-0.45, 0.02, 1.84), 'Main', True)
mk('Chest',    (-0.45, 0.02, 1.84),  (-0.75, 0.0, 2.45), 'Waist', True)
mk('Neck',     (-0.75, 0.0, 2.45),   (-1.0, 0.0, 3.4), 'Chest', True)
mk('Head',     (-1.0, 0.0, 3.4),     (-0.8, 0.0, 4.3), 'Neck', True)
mk('Arm.R',    (-0.85, -0.85, 1.95), (-1.12, -2.0, 0.61), 'Chest')
mk('Arm.L',    (-0.85, 0.85, 1.95),  (-1.12, 1.99, 0.61), 'Chest')
mk('UpperLeg.R', (-1.1, -0.5, 0.0),  (-1.13, -0.47, -1.14), 'Main')
mk('Calf.R',   (-1.13, -0.47, -1.14), (-0.99, -0.44, -1.47), 'UpperLeg.R', True)
mk('Foot.R',   (-0.99, -0.44, -1.47), (-0.4, -0.44, -1.5), 'Calf.R', True)
mk('UpperLeg.L', (-1.1, 0.5, 0.0),   (-1.13, 0.47, -1.14), 'Main')
mk('Calf.L',   (-1.13, 0.47, -1.14), (-0.99, 0.44, -1.47), 'UpperLeg.L', True)
mk('Foot.L',   (-0.99, 0.44, -1.47), (-0.4, 0.44, -1.5), 'Calf.L', True)
bpy.ops.object.mode_set(mode='OBJECT')
print("RIG bones", [b.name for b in arm_data.bones])

# bind the existing (target-less) Armature modifier on Duck to the new rig
for m in duck.modifiers:
    if m.type == 'ARMATURE':
        m.object = arm
        print("ARMATURE MOD ->", arm.name)

# ---------- probe rotation axes for the Attack authoring ----------
def eval_tails():
    dg = bpy.context.evaluated_depsgraph_get()
    ev = arm.evaluated_get(dg)
    return {pb.name: pb.tail.copy() for pb in ev.pose.bones}
REST = eval_tails()

def probe_disp(bone, watch, axis_idx, angle=0.3):
    pb = arm.pose.bones[bone]
    ax = Vector((1,0,0)) if axis_idx==0 else Vector((0,1,0)) if axis_idx==1 else Vector((0,0,1))
    pb.rotation_quaternion = Quaternion(ax, angle)
    bpy.context.view_layer.update()
    d = eval_tails()[watch] - REST[watch]
    pb.rotation_quaternion = Quaternion()
    bpy.context.view_layer.update()
    return d

def best_axis_sign(bone, watch, desired):
    best = None
    for a in (0,1,2):
        d = probe_disp(bone, watch, a)
        score = d.dot(desired)
        if best is None or abs(score) > abs(best[2]):
            best = (a, 1 if score >= 0 else -1, score)
    return best[0], best[1]

# dip = distal end moves down (-Z); raise = wrist moves up (+Z)
SEM = {}
for b, w in [('Waist','Head'), ('Chest','Head'), ('Neck','Head'), ('Head','Head')]:
    SEM[b] = dict(dip=best_axis_sign(b, w, Vector((0,0,-1))))
SEM['Arm.R'] = dict(raise_=best_axis_sign('Arm.R', 'Arm.R', Vector((0,0,1))))
SEM['Arm.L'] = dict(raise_=best_axis_sign('Arm.L', 'Arm.L', Vector((0,0,1))))
for b in sorted(SEM): print("SEM", b, SEM[b])

def q_axis(axis_idx, angle):
    ax = Vector((1,0,0)) if axis_idx==0 else Vector((0,1,0)) if axis_idx==1 else Vector((0,0,1))
    return Quaternion(ax, angle)

def set_bone(name, **semantic):
    pb = arm.pose.bones[name]
    q = Quaternion()
    for k, amount in semantic.items():
        if amount == 0.0: continue
        ax_sg = SEM[name][k]
        q = q_axis(ax_sg[0], amount * ax_sg[1]) @ q
    pb.rotation_quaternion = q

def clear_pose():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion()
        pb.location = (0,0,0)

def track(f, pts):
    if f <= pts[0][0]: return pts[0][1]
    if f >= pts[-1][0]: return pts[-1][1]
    for i in range(len(pts)-1):
        f0,v0 = pts[i]; f1,v1 = pts[i+1]
        if f0 <= f <= f1:
            u = (f-f0)/max(1.0,(f1-f0)); u = u*u*(3-2*u)
            return v0 + (v1-v0)*u
    return pts[-1][1]

# ---------- author Attack (36f @30fps): aim dip -> recoil kick -> recover ----------
attack = bpy.data.actions.new("DuckAttack")
ad = arm.animation_data_create()
ad.action = attack
try:
    if len(attack.slots) == 0:
        attack.slots.new(id_type='OBJECT', name=arm.name)
    ad.action_slot = attack.slots[0]
except Exception as e:
    print("SLOTWARN", e)

# Sign convention verified by render: negative dip = pitch forward/down
# through the chain, so windup arches back slightly and the f13 recoil
# kicks the head/chest BACK with the musket muzzle climbing.
CHEST = [(1,0.0),(8,-0.14),(13,0.24),(20,0.08),(36,0.0)]
HEAD  = [(1,0.0),(8,-0.10),(13,0.30),(20,0.10),(36,0.0)]
WAIST = [(1,0.0),(8,-0.08),(13,0.12),(20,0.04),(36,0.0)]
ARMR  = [(1,0.0),(8,-0.18),(13,0.10),(20,0.03),(36,0.0)]
ANIM_BONES = ['Waist','Chest','Neck','Head','Arm.R','Arm.L']
for f in range(1, 38):
    clear_pose()
    set_bone('Chest', dip=track(f, CHEST))
    set_bone('Head', dip=track(f, HEAD))
    set_bone('Neck', dip=track(f, HEAD) * 0.5)
    set_bone('Waist', dip=track(f, WAIST))
    ar = track(f, ARMR)
    set_bone('Arm.R', raise_=ar)
    set_bone('Arm.L', raise_=-ar * 0.35)
    for b in ANIM_BONES:
        arm.pose.bones[b].keyframe_insert("rotation_quaternion", frame=f)
clear_pose()
print("ATTACK ranges", tuple(attack.frame_range))

# ---------- flatten + skin props to Arm.R ----------
def flatten_skin(obj_name):
    o = bpy.data.objects[obj_name]
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    if o.parent is not None:
        bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    mod = o.modifiers.new("Armature", 'ARMATURE')
    mod.object = arm
    vg = o.vertex_groups.new(name='Arm.R')
    vg.add(range(len(o.data.vertices)), 1.0, 'REPLACE')
    o.select_set(False)
    print("SKINNED", obj_name, "verts", len(o.data.vertices))

musket = bpy.data.objects.get('Cylinder.002_10')
flatten_skin('Cylinder.002_10')
musket.name = 'Musket'
dec = musket.modifiers.new("Decimate", 'DECIMATE'); dec.ratio = 0.35
flatten_skin('muzzle')
for nm in ('bullet', 'Weapon'):
    o = bpy.data.objects.get(nm)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
        print("REMOVED", nm)
print("OBJECTS", [(o.type, o.name) for o in bpy.data.objects])

# ---------- texture (2048 -> 512) ----------
os.makedirs(TEX_DIR, exist_ok=True)
img = bpy.data.images.get('Duck_Text.png')
img.scale(512, 512)
img.file_format = 'PNG'
tpath = os.path.join(TEX_DIR, 'DuckMusketeer_Texture.png')
img.filepath_raw = tpath
img.save()
print("TEX", tpath, os.path.getsize(tpath))

# ---------- export (Idle + authored Attack) ----------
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
print("DUCK_BUILD_DONE")

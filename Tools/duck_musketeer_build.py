# Prepare + export the Duck Musketeer for Unity (v2: gripped musket).
# Source: ~/Downloads/Duck_Musketeer/duck_musketeer.blend
# The blend has NO armature object (only vertex groups + an Idle action
# whose bones no longer exist), so the rig is reconstructed here from
# weighted-vertex centroids.
#
# v2 changes over v1 (single-bone wings, musket skinned rigidly to Arm.R):
#  - Two-segment wings (Arm.R/L + WingFore.R/L); wing verts split at 42-60%
#    along the wing axis and blended, so wings can fold/grip instead of
#    swinging as one rigid piece (which swung the musket while gliding).
#  - Musket scaled 0.72x (was as long as the duck is tall) and tucked
#    shoulder-to-forestock across the chest: barrel axis y=-0.40, z=2.02,
#    stock butt at the right shoulder, muzzle past the beak.
#  - Musket skinned to Chest so the barrel always aligns with body
#    forward; wings IK-pose to grip points on the fixed musket.
#  - Fresh authored clips (original Idle action removed): DuckIdle (48f
#    loop, wings steady on the weapon with body bob only) and DuckAttack
#    (36f, aim dip -> recoil driven through the IK grip targets -> recover).
#    Grip is posed with 2-bone IK targets baked via visual keying.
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
# Two-segment wings: upper wing + forearm (grip) segments.
mk('Arm.R',   (-0.85, -0.85, 1.95), (-1.14, -1.39, 1.47), 'Chest')
mk('WingFore.R', (-1.14, -1.39, 1.47), (-1.30, -2.10, 0.65), 'Arm.R', True)
mk('Arm.L',   (-0.85, 0.85, 1.95),  (-1.14, 1.39, 1.47), 'Chest')
mk('WingFore.L', (-1.14, 1.39, 1.47), (-1.30, 2.10, 0.65), 'Arm.L', True)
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

# ---------- split wing weights: Arm -> WingFore along the wing axis ----------
def split_wing(group_name, fore_name, shoulder, tip):
    g = duck.vertex_groups.get(group_name)
    fg = duck.vertex_groups.new(name=fore_name)
    S = Vector(shoulder); T = Vector(tip); axis = T - S
    denom = axis.length_squared
    moved = 0
    for v in duck.data.vertices:
        w = 0.0
        for ge in v.groups:
            if ge.group == g.index:
                w = ge.weight
        if w <= 0.0:
            continue
        P = duck.matrix_world @ v.co
        t = (P - S).dot(axis) / denom
        tf = 0.0 if t < 0.42 else (1.0 if t > 0.60 else (t - 0.42) / 0.18)
        # smooth the blend zone slightly
        tf = tf * tf * (3.0 - 2.0 * tf)
        g.add([v.index], w * (1.0 - tf), 'REPLACE')
        if tf > 0.001:
            fg.add([v.index], w * tf, 'REPLACE')
            moved += 1
    print("SPLIT", group_name, "->", fore_name, "verts to fore:", moved)

split_wing('Arm.R', 'WingFore.R', (-0.85, -0.85, 1.95), (-1.30, -2.10, 0.65))
split_wing('Arm.L', 'WingFore.L', (-0.85, 0.85, 1.95), (-1.30, 2.10, 0.65))

# ---------- probe rotation axes for the body authoring ----------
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

# dip = distal end moves down (-Z)
SEM = {}
for b, w in [('Waist','Head'), ('Chest','Head'), ('Neck','Head'), ('Head','Head')]:
    SEM[b] = dict(dip=best_axis_sign(b, w, Vector((0,0,-1))))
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

# ---------- IK grip targets ----------
def make_empty(name, loc):
    o = bpy.data.objects.new(name, None)
    o.empty_display_type = 'SPHERE'
    o.empty_display_size = 0.15
    o.location = loc
    bpy.context.scene.collection.objects.link(o)
    return o

GRIP_R = Vector((-1.25, -0.62, 1.84))   # right wing tip under the stock at the trigger
GRIP_L = Vector((0.55, -0.28, 1.86))    # left wing tip under the forestock
tgtR = make_empty("GripTargetR", GRIP_R)
tgtL = make_empty("GripTargetL", GRIP_L)
poleR = make_empty("GripPoleR", Vector((-1.7, -2.8, 0.4)))
poleL = make_empty("GripPoleL", Vector((-1.7, 2.8, 0.4)))

for bone_name, tgt, pole in (('WingFore.R', tgtR, poleR), ('WingFore.L', tgtL, poleL)):
    pb = arm.pose.bones[bone_name]
    ik = pb.constraints.new('IK')
    ik.target = tgt
    ik.pole_target = pole
    ik.chain_count = 2
    ik.iterations = 100
    print("IK", bone_name, "->", tgt.name)

ALL_ANIM_BONES = ['Waist','Chest','Neck','Head','Arm.R','WingFore.R','Arm.L','WingFore.L']

def make_action(name):
    act = bpy.data.actions.new(name)
    ad = arm.animation_data_create()
    ad.action = act
    try:
        if len(act.slots) == 0:
            act.slots.new(id_type='OBJECT', name=arm.name)
        ad.action_slot = act.slots[0]
    except Exception as e:
        print("SLOTWARN", e)
    return act

def bake_frames(name, frame_count, pose_fn):
    act = make_action(name)
    for f in range(1, frame_count + 1):
        pose_fn(f)
        bpy.context.view_layer.update()
        # bake the IK result into the pose bones, then keyframe
        bpy.context.view_layer.objects.active = arm
        arm.select_set(True)
        bpy.ops.object.mode_set(mode='POSE')
        for pb in arm.pose.bones:
            pb.select = True
        bpy.ops.pose.visual_transform_apply()
        for b in ALL_ANIM_BONES:
            pb = arm.pose.bones[b]
            pb.keyframe_insert("rotation_quaternion", frame=f)
            pb.keyframe_insert("location", frame=f)
        bpy.ops.object.mode_set(mode='OBJECT')
        arm.select_set(False)
    clear_pose()
    tgtR.location = GRIP_R; tgtL.location = GRIP_L
    bpy.context.view_layer.update()
    print("BAKED", name, tuple(act.frame_range))
    return act

# ---------- DuckIdle (48f loop): body bob only, wings steady on the musket ----------
def idle_pose(f):
    clear_pose()
    u = (f - 1) / 48.0 * math.pi * 2.0
    set_bone('Waist', dip=0.035 * math.sin(u))
    set_bone('Chest', dip=0.028 * math.sin(u - 0.6))
    set_bone('Neck',  dip=-0.020 * math.sin(u - 1.1))
    set_bone('Head',  dip=-0.035 * math.sin(u - 1.4))
    arm.pose.bones['Waist'].location = (0, 0, 0.03 * math.sin(u))
    # grip targets nearly static: micro sway only, wings stay on the weapon
    tgtR.location = GRIP_R + Vector((0.015 * math.sin(u), 0, 0.010 * math.sin(u * 2.0)))
    tgtL.location = GRIP_L + Vector((0.015 * math.sin(u - 0.8), 0, 0.010 * math.sin(u * 2.0 - 0.8)))

# ---------- DuckAttack (36f): aim dip -> recoil through the grips -> recover ----------
CHEST = [(1,0.0),(8,-0.14),(13,0.24),(20,0.08),(36,0.0)]
HEAD  = [(1,0.0),(8,-0.10),(13,0.30),(20,0.10),(36,0.0)]
WAIST = [(1,0.0),(8,-0.08),(13,0.12),(20,0.04),(36,0.0)]
RECOIL_X = [(1,0.0),(8,0.05),(13,-0.22),(20,-0.08),(36,0.0)]
RECOIL_Z = [(1,0.0),(8,0.02),(13,-0.07),(20,-0.02),(36,0.0)]

def attack_pose(f):
    clear_pose()
    set_bone('Chest', dip=track(f, CHEST))
    set_bone('Head', dip=track(f, HEAD))
    set_bone('Neck', dip=track(f, HEAD) * 0.5)
    set_bone('Waist', dip=track(f, WAIST))
    off = Vector((track(f, RECOIL_X), 0, track(f, RECOIL_Z)))
    tgtR.location = GRIP_R + off
    tgtL.location = GRIP_L + off

idle_act = bake_frames("DuckIdle", 48, idle_pose)
attack_act = bake_frames("DuckAttack", 36, attack_pose)

# remove IK + targets (baked keys remain), reselect no action for export bake
for bone_name in ('WingFore.R', 'WingFore.L'):
    pb = arm.pose.bones[bone_name]
    for c in list(pb.constraints):
        pb.constraints.remove(c)
for o in (tgtR, tgtL, poleR, poleL):
    bpy.data.objects.remove(o, do_unlink=True)
# delete the original (bone-less) Idle action so only ours exports
for a in list(bpy.data.actions):
    if a not in (idle_act, attack_act):
        print("REMOVING ACTION", a.name)
        bpy.data.actions.remove(a)
arm.animation_data.action = None
print("ACTIONS LEFT", [a.name for a in bpy.data.actions])

# ---------- flatten + transform + skin props ----------
MUSKET_C = Vector((-0.19, -2.68, 1.42))
MUSKET_S = 0.72
MUSKET_T = Vector((0.0, 2.28, 0.60))

def xform_musket(o):
    for v in o.data.vertices:
        v.co = (v.co - MUSKET_C) * MUSKET_S + MUSKET_C + MUSKET_T

def skin_musket(o):
    vgA = o.vertex_groups.new(name='Arm.R')
    vgF = o.vertex_groups.new(name='WingFore.R')
    for v in o.data.vertices:
        t = (v.co.x + 1.98) / 4.64
        t = max(0.0, min(1.0, t))
        tf = 0.0 if t < 0.38 else (1.0 if t > 0.62 else (t - 0.38) / 0.24)
        tf = tf * tf * (3.0 - 2.0 * tf)
        if tf < 1.0:
            vgA.add([v.index], 1.0 - tf, 'REPLACE')
        if tf > 0.0:
            vgF.add([v.index], tf, 'REPLACE')
    mod = o.modifiers.new("Armature", 'ARMATURE')
    mod.object = arm

def flatten_skin(obj_name, transform=False, musket_skin=False, skin_group='Arm.R'):
    o = bpy.data.objects[obj_name]
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    if o.parent is not None:
        bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if transform:
        xform_musket(o)
    if musket_skin:
        skin_musket(o)
    else:
        mod = o.modifiers.new("Armature", 'ARMATURE')
        mod.object = arm
        vg = o.vertex_groups.new(name=skin_group)
        vg.add(range(len(o.data.vertices)), 1.0, 'REPLACE')
    o.select_set(False)
    print("SKINNED", obj_name, "verts", len(o.data.vertices))

musket = bpy.data.objects.get('Cylinder.002_10')
# Musket is skinned to CHEST, not the wings: the barrel stays aligned with
# body forward (gun direction = facing direction by construction) while the
# IK-posed wings reach to grip points on it. Skinning to the wing bones let
# forearm rotations swing the barrel off-axis.
flatten_skin('Cylinder.002_10', transform=True, skin_group='Chest')
musket.name = 'Musket'
dec = musket.modifiers.new("Decimate", 'DECIMATE'); dec.ratio = 0.35
flatten_skin('muzzle', transform=True, skin_group='Chest')
for nm in ('bullet', 'Weapon'):
    o = bpy.data.objects.get(nm)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
        print("REMOVED", nm)
print("OBJECTS", [(o.type, o.name) for o in bpy.data.objects])

# probe: musket bounds after transform
vs = [musket.matrix_world @ v.co for v in musket.data.vertices]
print("MUSKET_NEW bbox x[%.2f,%.2f] y[%.2f,%.2f] z[%.2f,%.2f]" % (
    min(v.x for v in vs), max(v.x for v in vs),
    min(v.y for v in vs), max(v.y for v in vs),
    min(v.z for v in vs), max(v.z for v in vs)))

# ---------- MuzzleTip empty, bone-parented to Chest at the barrel tip ----------
# The musket is skinned to Chest, so a chest-bone-parented empty at the
# authored muzzle position tracks the real barrel tip through every pose
# (Unity reads its world position for muzzle FX / gun-direction sync).
# Renderer bounds of skinned parts are unreliable for this, hence the node.
tip_emp = bpy.data.objects.new("MuzzleTip", None)
tip_emp.empty_display_type = 'SPHERE'
tip_emp.empty_display_size = 0.12
bpy.context.scene.collection.objects.link(tip_emp)
tip_emp.location = Vector((2.52, -0.40, 2.01))
bpy.context.view_layer.update()
# bone-parent with keep_transform so the empty stays exactly at the tip
bpy.ops.object.mode_set(mode='OBJECT')
for ob in bpy.data.objects:
    ob.select_set(False)
arm.select_set(True)
tip_emp.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='POSE')
arm.data.bones.active = arm_data.bones['Chest']
for pb in arm.pose.bones:
    pb.select = False
arm.pose.bones['Chest'].select = True
bpy.ops.object.parent_set(type='BONE', keep_transform=True)
bpy.ops.object.mode_set(mode='OBJECT')
arm.select_set(False)
tip_emp.select_set(False)
bpy.context.view_layer.update()
print("MuzzleTip world", tuple(round(v,2) for v in tip_emp.matrix_world.translation), "parent_type", tip_emp.parent_type, tip_emp.parent_bone)

# ---------- texture (2048 -> 512) ----------
os.makedirs(TEX_DIR, exist_ok=True)
img = bpy.data.images.get('Duck_Text.png')
img.scale(512, 512)
img.file_format = 'PNG'
tpath = os.path.join(TEX_DIR, 'DuckMusketeer_Texture.png')
img.filepath_raw = tpath
img.save()
print("TEX", tpath, os.path.getsize(tpath))

# ---------- export (authored DuckIdle + DuckAttack) ----------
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
    object_types={'ARMATURE', 'MESH', 'EMPTY'},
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

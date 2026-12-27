# Prepare, merge rigs, animate (dolphin-style vertical swim + face-ram attack)
# and export the Dolphin Rider troop for Unity.
# Source: /home/rabby/Downloads/dolphin_rider/dolphin_rider_rigged.blend
# (opened read-only — source blend file is never modified).
import bpy, math, os, shutil
from mathutils import Vector, Quaternion, Matrix

SRC_TEX = "/home/rabby/Downloads/dolphin_rider/textures/Dolphin_lambert1_BaseColor.png"
OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/DolphinRider.fbx"
TEX_DIR = "/home/rabby/PirateRoyale/Assets/Models/Textures"
FPS = 24
TWO_PI = 2.0 * math.pi

os.makedirs(TEX_DIR, exist_ok=True)

dolphin_rig = bpy.data.objects['Dolphin_Rig']
dolphin_mesh = bpy.data.objects['Dolphin_Mesh']
rider_rig = bpy.data.objects['Rider_Rig']
rider_mesh = bpy.data.objects['Rider_Mesh']

# ---------- 1. assign dolphin texture material ----------
shutil.copyfile(SRC_TEX, os.path.join(TEX_DIR, "DolphinRider_Dolphin.png"))
dolphin_img = bpy.data.images.load(os.path.join(TEX_DIR, "DolphinRider_Dolphin.png"))
dolphin_mat = bpy.data.materials.get('lambert1')
if dolphin_mat and dolphin_mat.use_nodes:
    for n in dolphin_mat.node_tree.nodes:
        if n.type == 'TEX_IMAGE':
            n.image = dolphin_img
dolphin_mat.name = "Dolphin_Mat"
dolphin_mesh.data.materials[0] = dolphin_mat

# save rider packed texture scaled 1024 -> 512 PNG
rider_img = bpy.data.images.get('Image_0.001')
rider_tex_path = os.path.join(TEX_DIR, "DolphinRider_Rider.png")
if rider_img is not None:
    rider_img.scale(512, 512)
    rider_img.file_format = 'PNG'
    rider_img.filepath_raw = rider_tex_path
    rider_img.save()
    print("TEX", rider_tex_path, os.path.getsize(rider_tex_path))

# ---------- 2. apply decimate on Rider_Mesh ----------
for m in list(rider_mesh.modifiers):
    if m.type == 'DECIMATE':
        bpy.ops.object.select_all(action='DESELECT')
        bpy.context.view_layer.objects.active = rider_mesh
        rider_mesh.select_set(True)
        bpy.ops.object.modifier_apply(modifier=m.name)
        rider_mesh.select_set(False)
        print("DECIMATED Rider_Mesh ->", len(rider_mesh.data.vertices), "verts,", len(rider_mesh.data.polygons), "polys")

# ---------- 3. merge Rider_Rig into Dolphin_Rig (single clean armature for Unity) ----------
# Capture rider's current sitting pose bone quaternions/locations BEFORE merge.
bpy.context.view_layer.update()
rider_world = rider_rig.matrix_world.copy()
dolphin_inv = dolphin_rig.matrix_world.inverted()
xform_r2d = dolphin_inv @ rider_world

rider_bone_specs = []
RIDER_BASE_Q = {}
RIDER_BASE_LOC = {}
for b in rider_rig.data.bones:
    pb = rider_rig.pose.bones[b.name]
    new_name = f"rider_{b.name}"
    parent_name = f"rider_{b.parent.name}" if b.parent else "chest"
    # World matrix of the bone in rest space, expressed in Dolphin_Rig armature space
    m_arm = xform_r2d @ b.matrix_local
    length = b.length * (xform_r2d.to_scale().length / math.sqrt(3.0))
    rider_bone_specs.append((new_name, parent_name, m_arm, max(0.01, b.length), b.use_deform))
    RIDER_BASE_Q[new_name] = pb.rotation_quaternion.copy()
    RIDER_BASE_LOC[new_name] = pb.location.copy()

# Record Rider_Mesh world transform before detaching
rider_mesh_world = rider_mesh.matrix_world.copy()

# Add rider bones into Dolphin_Rig edit mode
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active = dolphin_rig
dolphin_rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = dolphin_rig.data.edit_bones
for (new_name, parent_name, m_arm, length, use_deform) in rider_bone_specs:
    nb = eb.new(new_name)
    nb.head = (0.0, 0.0, 0.0)
    nb.tail = (0.0, length, 0.0)
    nb.matrix = m_arm
    nb.length = length
    nb.use_deform = use_deform
    nb.use_connect = False
for (new_name, parent_name, m_arm, length, use_deform) in rider_bone_specs:
    eb[new_name].parent = eb[parent_name]
    eb[new_name].use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')
dolphin_rig.select_set(False)

# Verify edit bone orientation preserves exact local axes (so RIDER_BASE_Q matches!)
arm = dolphin_rig
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'
    if pb.name in RIDER_BASE_Q:
        pb.rotation_quaternion = RIDER_BASE_Q[pb.name].copy()
        pb.location = RIDER_BASE_LOC[pb.name].copy()
bpy.context.view_layer.update()

# Rename Rider_Mesh vertex groups and reparent Rider_Mesh to Dolphin_Rig
for vg in rider_mesh.vertex_groups:
    if not vg.name.startswith("rider_"):
        vg.name = f"rider_{vg.name}"
rider_mesh.parent = arm
rider_mesh.matrix_world = rider_mesh_world
for m in rider_mesh.modifiers:
    if m.type == 'ARMATURE':
        m.object = arm

# Delete old Rider_Rig object
bpy.data.objects.remove(rider_rig, do_unlink=True)
bpy.context.view_layer.update()
print("MERGED_BONES", len(arm.data.bones), [b.name for b in arm.data.bones])

# ---------- 4. semantic axis probing ----------
# Dolphin faces +X in Blender, dorsal up is +Z, left is +Y.
BASE_Q = {pb.name: pb.rotation_quaternion.copy() for pb in arm.pose.bones}
BASE_LOC = {pb.name: pb.location.copy() for pb in arm.pose.bones}

def reset_to_base():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = BASE_Q[pb.name].copy()
        pb.location = BASE_LOC[pb.name].copy()

def eval_tails():
    dg = bpy.context.evaluated_depsgraph_get()
    ev = arm.evaluated_get(dg)
    return {pb.name: pb.tail.copy() for pb in ev.pose.bones}

reset_to_base()
bpy.context.view_layer.update()
REST_TAILS = eval_tails()

def q_axis(axis_idx, angle):
    ax = Vector((1,0,0)) if axis_idx == 0 else Vector((0,1,0)) if axis_idx == 1 else Vector((0,0,1))
    return Quaternion(ax, angle)

def probe_disp(bone, watch, axis_idx, angle=0.25):
    pb = arm.pose.bones[bone]
    bq = BASE_Q[bone]
    # Compose in rest/bone-parent frame (left-multiply) for dolphin, local for checking consistency
    pb.rotation_quaternion = q_axis(axis_idx, angle) @ bq
    bpy.context.view_layer.update()
    d = eval_tails()[watch] - REST_TAILS[watch]
    pb.rotation_quaternion = bq.copy()
    bpy.context.view_layer.update()
    return d

def best_axis_sign(bone, watch, desired, axes=(0,1,2)):
    best = None
    for a in axes:
        d = probe_disp(bone, watch, a)
        score = d.dot(desired)
        if best is None or abs(score) > abs(best[2]):
            best = (a, 1 if score >= 0 else -1, score)
    return best[0], best[1]

SEM = {}
# Dolphin spine/head: pitch_down moves watch toward -Z (down); yaw moves toward +Y (left)
for b, w in [
    ('body', 'head'),
    ('chest', 'head'),
    ('head', 'head'),
    ('tail_01', 'fluke'),
    ('tail_02', 'fluke'),
    ('tail_03', 'fluke'),
    ('fluke', 'fluke'),
    ('dorsal_fin', 'dorsal_fin'),
]:
    pit = best_axis_sign(b, w, Vector((0, 0, -1)))
    yaw = best_axis_sign(b, w, Vector((0, 1, 0)))
    SEM[b] = dict(pitch=pit, yaw=yaw)

# Dorsal fin slight roll sway (side-to-side tip)
SEM['dorsal_fin']['roll'] = best_axis_sign('dorsal_fin', 'dorsal_fin', Vector((0, 1, 0)))

# Flippers: flap moves tip UP (+Z), sweep moves tip BACK (-X)
for side in ('L', 'R'):
    b = f'flipper.{side}'
    SEM[b] = dict(
        flap=best_axis_sign(b, b, Vector((0, 0, 1))),
        sweep=best_axis_sign(b, b, Vector((-1, 0, 0))),
    )

# Rider: lean_fwd moves distal tip forward (+X in Dolphin/world space)
for b, w in [
    ('rider_hips', 'rider_head'),
    ('rider_spine', 'rider_head'),
    ('rider_chest', 'rider_head'),
    ('rider_head', 'rider_head'),
    ('rider_upper_arm.L', 'rider_hand.L'),
    ('rider_forearm.L', 'rider_hand.L'),
    ('rider_hand.L', 'rider_hand.L'),
    ('rider_upper_arm.R', 'rider_hand.R'),
    ('rider_forearm.R', 'rider_hand.R'),
    ('rider_hand.R', 'rider_hand.R'),
]:
    SEM[b] = dict(
        fwd=best_axis_sign(b, w, Vector((1, 0, 0))),
        side=best_axis_sign(b, w, Vector((0, 1, 0))),
    )

# Root bone local axis mapping for translation (forward +X, up +Z in world)
root_m = arm.data.bones['root'].matrix_local.to_3x3()
ROOT_FWD_LOCAL = root_m.inverted() @ Vector((1, 0, 0))
ROOT_UP_LOCAL = root_m.inverted() @ Vector((0, 0, 1))
print("ROOT_FWD_LOCAL", tuple(round(x, 3) for x in ROOT_FWD_LOCAL))
print("ROOT_UP_LOCAL", tuple(round(x, 3) for x in ROOT_UP_LOCAL))

for b in sorted(SEM):
    print("SEM", b, SEM[b])

def set_bone(name, **semantic):
    pb = arm.pose.bones[name]
    dq = Quaternion()
    for k, amount in semantic.items():
        if amount == 0.0:
            continue
        ax, sg = SEM[name][k]
        dq = q_axis(ax, amount * sg) @ dq
    pb.rotation_quaternion = dq @ BASE_Q[name]

def set_root_offset(fwd=0.0, up=0.0):
    pb = arm.pose.bones['root']
    pb.location = BASE_LOC['root'] + ROOT_FWD_LOCAL * fwd + ROOT_UP_LOCAL * up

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

ALL_KEY_BONES = ['root'] + sorted(SEM.keys())
# Also keep legs keyed at sitting pose so FBX never loses them
for side in ('L', 'R'):
    for part in ('thigh', 'shin', 'foot'):
        nm = f'rider_{part}.{side}'
        if nm not in ALL_KEY_BONES:
            ALL_KEY_BONES.append(nm)

def key_all(frame):
    for b in ALL_KEY_BONES:
        pb = arm.pose.bones[b]
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        if b == 'root':
            pb.keyframe_insert("location", frame=frame)

def track(f, pts):
    if f <= pts[0][0]: return pts[0][1]
    if f >= pts[-1][0]: return pts[-1][1]
    for i in range(len(pts) - 1):
        f0, v0 = pts[i]; f1, v1 = pts[i + 1]
        if f0 <= f <= f1:
            u = (f - f0) / max(1.0, (f1 - f0))
            u = u * u * (3.0 - 2.0 * u)
            return v0 + (v1 - v0) * u
    return pts[-1][1]

# ---------- 5. SWIM action: 48f @24fps dolphin-style vertical porpoise + fluke wave ----------
swim = make_action("Swim")
bpy.context.scene.render.fps = FPS
# Note: dolphins swim with VERTICAL (dorso-ventral) waves — tail/fluke beats UP & DOWN!
# pitch > 0 tilts distal tip DOWN (-Z); pitch < 0 tilts distal tip UP (+Z).
for f in range(1, 50):
    t = (f - 1) / 48.0  # 0..1 inclusive, f1 == f49 for seamless loop
    ph = TWO_PI * t
    reset_to_base()

    # Porpoising vertical heave: gentle arc cresting at t=0.25, dipping at t=0.75
    heave = 0.55 * math.sin(ph)
    # Slight forward surge synced with fluke downstroke (gives lively thrust feel)
    surge = 0.14 * math.sin(2.0 * ph - 0.6)
    set_root_offset(fwd=surge, up=heave)

    # Body pitches nose-UP on ascent (cos > 0 => negative pitch_down), nose-DOWN on descent
    body_pitch = -0.14 * math.cos(ph)
    set_bone('body', pitch=body_pitch, yaw=0.015 * math.sin(ph))
    set_bone('chest', pitch=-0.06 * math.cos(ph - 0.35), yaw=0.01 * math.sin(ph - 0.3))
    # Head counter-pitches slightly to keep eyes smoothly tracking ahead while porpoising
    set_bone('head', pitch=0.10 * math.cos(ph - 0.55), yaw=-0.015 * math.sin(ph - 0.4))

    # Travelling VERTICAL wave down the tail into the horizontal fluke (signature dolphin stroke!)
    set_bone('tail_01', pitch=0.16 * math.sin(ph - 0.35), yaw=0.015 * math.sin(ph - 0.3))
    set_bone('tail_02', pitch=0.24 * math.sin(ph - 0.85))
    set_bone('tail_03', pitch=0.30 * math.sin(ph - 1.35))
    set_bone('fluke',   pitch=0.44 * math.sin(ph - 1.85))

    # Pectoral flippers: graceful wing-like feathering/steering synced to porpoise
    fl_flap = 0.14 * math.sin(ph - 0.5)
    fl_sweep = 0.08 * math.sin(ph - 0.9)
    set_bone('flipper.L', flap=fl_flap, sweep=fl_sweep)
    set_bone('flipper.R', flap=fl_flap, sweep=fl_sweep)

    # Dorsal fin gentle trailing sway
    set_bone('dorsal_fin', roll=0.05 * math.sin(ph - 0.7))

    # Rider secondary motion: leans forward into the surge, absorbs vertical porpoise
    set_bone('rider_hips',  fwd=0.015 * math.cos(ph - 0.2))
    set_bone('rider_spine', fwd=0.05 * math.cos(ph - 0.4) + 0.03 * math.sin(ph - 0.6))
    set_bone('rider_chest', fwd=0.06 * math.cos(ph - 0.6))
    # Rider head stabilizes against pitch
    set_bone('rider_head',  fwd=-0.08 * math.cos(ph - 0.75), side=0.025 * math.sin(ph))
    # Tiny gripping flex on arms so rider feels alive and holding tight
    arm_flex = 0.04 * math.sin(ph - 0.5)
    set_bone('rider_upper_arm.L', fwd=arm_flex)
    set_bone('rider_upper_arm.R', fwd=arm_flex)
    set_bone('rider_forearm.L', fwd=-arm_flex * 0.6)
    set_bone('rider_forearm.R', fwd=-arm_flex * 0.6)
    set_bone('rider_hand.L', fwd=arm_flex * 0.5)
    set_bone('rider_hand.R', fwd=arm_flex * 0.5)

    key_all(f)

# ---------- 6. ATTACK action: 28f @24fps face-ram / headbutt lunge ----------
attack = make_action("Attack")
# Root forward lunge (+X) and arc (up slightly on strike)
ATK_FWD    = [(1, 0.0), (5, -0.55), (8, -0.75), (12, 2.55), (15, 2.10), (21, 0.65), (29, 0.0)]
ATK_UP     = [(1, 0.0), (6, -0.32), (10, 0.28), (13, 0.42), (17, 0.08), (24, -0.06), (29, 0.0)]
# Body pitch: coils nose-up during windup, drives nose straight forward on ram
BODY_PIT   = [(1, 0.0), (6, -0.18), (11, 0.06), (14, 0.02), (20, -0.06), (29, 0.0)]
# Chest & head: lead with the FACE/ROSTRUM — pull back then snap forward headbutt!
CHEST_PIT  = [(1, 0.0), (6, -0.12), (11, 0.08), (15, 0.02), (22, -0.03), (29, 0.0)]
HEAD_PIT   = [(1, 0.0), (6, -0.22), (10, 0.02), (12, 0.16), (15, -0.08), (20, 0.04), (29, 0.0)]
# Tail power-stroke: lifts high on coil (negative pitch), WHIPS down violently for launch (positive pitch)
TAIL_PIT   = [(1, 0.0), (6, -0.34), (11, 0.44), (15, 0.20), (20, -0.20), (25, 0.06), (29, 0.0)]
# Flippers: flare out on windup, sweep tightly back during lunge for speed
FLIP_SWEEP = [(1, 0.0), (6, -0.12), (12, 0.42), (17, 0.22), (29, 0.0)]
FLIP_FLAP  = [(1, 0.0), (6, 0.18),  (12, -0.22), (17, -0.06), (29, 0.0)]
# Rider: stays seated on dolphin back, braces slightly back on coil, ducks cleanly forward on face-butt
RIDER_FWD  = [(1, 0.0), (6, -0.10), (12, 0.20), (15, 0.14), (22, 0.03), (29, 0.0)]
RIDER_HEAD = [(1, 0.0), (6, 0.05),  (12, -0.16), (15, -0.08), (29, 0.0)]

for f in range(1, 30):
    reset_to_base()
    set_root_offset(fwd=track(f, ATK_FWD), up=track(f, ATK_UP))
    set_bone('body',  pitch=track(f, BODY_PIT))
    set_bone('chest', pitch=track(f, CHEST_PIT))
    set_bone('head',  pitch=track(f, HEAD_PIT))

    tp = track(f, TAIL_PIT)
    set_bone('tail_01', pitch=tp * 0.48)
    set_bone('tail_02', pitch=tp * 0.72)
    set_bone('tail_03', pitch=tp * 0.92)
    set_bone('fluke',   pitch=tp * 1.32)

    fs = track(f, FLIP_SWEEP)
    ff = track(f, FLIP_FLAP)
    set_bone('flipper.L', sweep=fs, flap=ff)
    set_bone('flipper.R', sweep=fs, flap=ff)
    set_bone('dorsal_fin', roll=0.06 * math.sin((f - 1) / 28.0 * TWO_PI))

    rf = track(f, RIDER_FWD)
    set_bone('rider_hips',  fwd=0.0)
    set_bone('rider_spine', fwd=rf * 0.45)
    set_bone('rider_chest', fwd=rf * 0.55)
    set_bone('rider_head',  fwd=track(f, RIDER_HEAD))
    set_bone('rider_upper_arm.L', fwd=rf * 0.10)
    set_bone('rider_upper_arm.R', fwd=rf * 0.10)
    set_bone('rider_forearm.L', fwd=-rf * 0.08)
    set_bone('rider_forearm.R', fwd=-rf * 0.08)

    key_all(f)

reset_to_base()
arm.animation_data.action = None
for a in (swim, attack):
    n = 0
    try:
        for layer in a.layers:
            for strip in layer.strips:
                ch = getattr(strip, 'channelbag', None)
                if ch: n += len(ch.fcurves)
    except Exception as e:
        print("fc err", e)
    print("ACTION", a.name, tuple(a.frame_range), "fcurves", n)

# ---------- 7. export FBX ----------
bpy.ops.object.select_all(action='DESELECT')
for o in (arm, dolphin_mesh, rider_mesh):
    o.select_set(True)
bpy.context.view_layer.objects.active = arm

bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=True,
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
    use_armature_deform_only=False,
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
print("DOLPHIN_BUILD_DONE")

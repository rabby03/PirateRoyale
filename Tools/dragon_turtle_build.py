# Prepare, normalize, rig MouthTip, animate (Swim + Fire-Breath Attack),
# and export Dragon Turtle for Unity.
# Source: /home/rabby/Downloads/dragon-turtle-animation/source/Dragon Turtle.fbx
import bpy, math, os
from mathutils import Vector, Quaternion, Matrix

SRC_FBX = "/home/rabby/Downloads/dragon-turtle-animation/source/Dragon Turtle.fbx"
SRC_TEX = "/home/rabby/PirateRoyale/Assets/Models/Textures/DragonTurtle.png"
OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/DragonTurtle.fbx"
FPS = 24
TWO_PI = 2.0 * math.pi

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC_FBX)

arm = bpy.data.objects["Character01"]
mesh = bpy.data.objects["treasure_turtle_dragon"]

# ---------- 1. Strip broken 3ds Max actions & empty wrappers ----------
arm.animation_data_clear()
for pb in arm.pose.bones:
    pb.matrix_basis = Matrix.Identity(4)
    pb.rotation_mode = "QUATERNION"

for act in list(bpy.data.actions):
    bpy.data.actions.remove(act)
for o in list(bpy.data.objects):
    if o.type == "EMPTY":
        bpy.data.objects.remove(o, do_unlink=True)

arm.parent = None
arm.matrix_parent_inverse = Matrix.Identity(4)
arm.location = (0.0, 0.0, 0.0)
arm.rotation_euler = (0.0, 0.0, 0.0)
arm.scale = (1.0, 1.0, 1.0)

mesh_loc = mesh.location.copy()
mesh.parent = arm
mesh.matrix_parent_inverse = Matrix.Identity(4)
mesh.location = (0.0, 0.0, 0.0)
mesh.rotation_euler = (0.0, 0.0, 0.0)
mesh.scale = (1.0, 1.0, 1.0)
for v in mesh.data.vertices:
    v.co = v.co + mesh_loc
mesh.data.update()
bpy.context.view_layer.update()

# ---------- 2. Normalize scale (~1.80 m length), center X/Y, feet at Z=0 ----------
xs = [v.co.x for v in mesh.data.vertices]
ys = [v.co.y for v in mesh.data.vertices]
zs = [v.co.z for v in mesh.data.vertices]
cx = (min(xs) + max(xs)) * 0.5
cy = (min(ys) + max(ys)) * 0.5
minz = min(zs)
raw_len = max(0.01, max(ys) - min(ys))
norm_scale = 1.80 / raw_len
shift = Vector((-cx, -cy, -minz))

for v in mesh.data.vertices:
    v.co = (v.co + shift) * norm_scale
mesh.data.update()

bpy.ops.object.select_all(action="DESELECT")
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
for b in eb:
    b.head = (b.head + shift) * norm_scale
    b.tail = (b.tail + shift) * norm_scale

# Add MouthTip bone parented to Bone02 (Head), positioned right inside the
# front mouth cavity between upper snout (Bone03) and lower jaw (Bone22).
head_b = eb["Bone02"]
snout_b = eb["Bone03"]
jaw_b = eb["Bone22"]
mouth_pos = Vector((
    head_b.head.x,
    min(snout_b.head.y, jaw_b.head.y) - 0.02,
    (snout_b.head.z + jaw_b.head.z) * 0.5 - 0.04,
))
mt = eb.new("MouthTip")
mt.parent = head_b
mt.use_connect = False
mt.use_deform = True
mt.head = mouth_pos
mt.tail = mouth_pos + Vector((0.0, -0.18, 0.0))  # points -Y (Unity +Z forward)
bpy.ops.object.mode_set(mode="OBJECT")
arm.select_set(False)
bpy.context.view_layer.update()

xs = [v.co.x for v in mesh.data.vertices]
ys = [v.co.y for v in mesh.data.vertices]
zs = [v.co.z for v in mesh.data.vertices]
print(f"NORM_BBOX x=[{min(xs):.3f},{max(xs):.3f}] y=[{min(ys):.3f},{max(ys):.3f}] z=[{min(zs):.3f},{max(zs):.3f}]")
print(f"MOUTH_TIP head={tuple(round(c,3) for c in arm.data.bones['MouthTip'].head_local)}")

# ---------- 3. Semantic axis probing ----------
def eval_tails():
    dg = bpy.context.evaluated_depsgraph_get()
    ev = arm.evaluated_get(dg)
    return {pb.name: pb.tail.copy() for pb in ev.pose.bones}

REST = eval_tails()

def probe_disp(bone, watch, axis_idx, angle=0.35):
    pb = arm.pose.bones[bone]
    ax = Vector((1, 0, 0)) if axis_idx == 0 else Vector((0, 1, 0)) if axis_idx == 1 else Vector((0, 0, 1))
    pb.rotation_quaternion = Quaternion(ax, angle)
    bpy.context.view_layer.update()
    d = eval_tails()[watch] - REST[watch]
    pb.rotation_quaternion = Quaternion()
    bpy.context.view_layer.update()
    return d

def best_axis_sign(bone, watch, desired, axes=(0, 1, 2)):
    best = None
    for a in axes:
        d = probe_disp(bone, watch, a)
        score = d.dot(desired)
        if best is None or abs(score) > abs(best[2]):
            best = (a, 1 if score >= 0 else -1, score)
    return best[0], best[1]

SEM = {}
# Spine / body / head / tail
for b, w in [
    ("Bone04", "Bone02"),
    ("Bone01", "Bone02"),
    ("Bone02", "MouthTip"),
    ("Bone03", "Bone03"),
    ("Bone05", "Bone06"),
    ("Bone06", "Bone06"),
]:
    yaw_ax, yaw_sg = best_axis_sign(b, w, Vector((1, 0, 0)))
    pit_ax, pit_sg = best_axis_sign(b, w, Vector((0, 0, 1)))  # +pitch lifts head/tail up
    rol_ax, rol_sg = best_axis_sign(b, w, Vector((0, 1, 0)))
    SEM[b] = dict(yaw=(yaw_ax, yaw_sg), pitch=(pit_ax, pit_sg), roll=(rol_ax, rol_sg))

# Lower jaw open: moves Bone23 downward (-Z)
jaw_ax, jaw_sg = best_axis_sign("Bone22", "Bone23", Vector((0, 0, -1)))
SEM["Bone22"] = dict(open=(jaw_ax, jaw_sg))

# Legs (FR: 07-09, FL: 27-29, BR: 24-26, BL: 30-32)
leg_specs = [
    ("Bone07", "Bone09"), ("Bone08", "Bone09"), ("Bone09", "Bone09"),
    ("Bone27", "Bone29"), ("Bone28", "Bone29"), ("Bone29", "Bone29"),
    ("Bone24", "Bone26"), ("Bone25", "Bone26"), ("Bone26", "Bone26"),
    ("Bone30", "Bone32"), ("Bone31", "Bone32"), ("Bone32", "Bone32"),
]
for b, w in leg_specs:
    sw_ax, sw_sg = best_axis_sign(b, w, Vector((0, 1, 0)))  # +swing sweeps foot backward (+Y)
    lift_ax, lift_sg = best_axis_sign(b, w, Vector((0, 0, 1)))
    SEM[b] = dict(swing=(sw_ax, sw_sg), lift=(lift_ax, lift_sg))

# 4 Wings: FR (10..15), FL (33..38), BL (39..44), BR (45..50)
wing_groups = [
    ("FR", "Bone10", "Bone11", "Bone12", "Bone13", "Bone14", "Bone15", 1.0),
    ("FL", "Bone33", "Bone34", "Bone35", "Bone36", "Bone37", "Bone38", -1.0),
    ("BL", "Bone39", "Bone40", "Bone41", "Bone42", "Bone43", "Bone44", -1.0),
    ("BR", "Bone45", "Bone46", "Bone47", "Bone48", "Bone49", "Bone50", 1.0),
]
for _, b0, b1, b2, b3, b4, b5, x_sign in wing_groups:
    for b in (b0, b1, b2, b3, b4, b5):
        flap_ax, flap_sg = best_axis_sign(b, b3, Vector((0, 0, 1)))   # +flap lifts wingtip (+Z)
        sweep_ax, sweep_sg = best_axis_sign(b, b3, Vector((0, 1, 0))) # +sweep sweeps back (+Y)
        SEM[b] = dict(flap=(flap_ax, flap_sg), sweep=(sweep_ax, sweep_sg))

for k in sorted(SEM):
    print("SEM", k, SEM[k])

def q_axis(axis_idx, angle):
    ax = Vector((1, 0, 0)) if axis_idx == 0 else Vector((0, 1, 0)) if axis_idx == 1 else Vector((0, 0, 1))
    return Quaternion(ax, angle)

def set_bone(name, **semantic):
    pb = arm.pose.bones[name]
    q = Quaternion()
    for sem_key, amount in semantic.items():
        if amount == 0.0:
            continue
        ax, sg = SEM[name][sem_key]
        q = q_axis(ax, amount * sg) @ q
    pb.rotation_quaternion = q

def clear_pose():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion()
        pb.location = (0.0, 0.0, 0.0)

def key_all(frame, bones):
    for b in bones:
        arm.pose.bones[b].keyframe_insert("rotation_quaternion", frame=frame)
    arm.pose.bones["Bone04"].keyframe_insert("location", frame=frame)

ALL_ANIM_BONES = list(SEM.keys())

def make_action(name):
    act = bpy.data.actions.new(name)
    ad = arm.animation_data_create()
    ad.action = act
    try:
        if len(act.slots) == 0:
            act.slots.new(id_type="OBJECT", name=arm.name)
        ad.action_slot = act.slots[0]
    except Exception as e:
        print("SLOTWARN", e)
    return act

# ---------- 4. SWIM loop (48f @ 24fps) ----------
swim = make_action("Swim")
clear_pose()
for f in range(1, 50, 2):
    t = (f - 1) / 48.0
    clear_pose()
    ph = TWO_PI * t

    # Shell gentle buoyancy bob + swim sway
    set_bone("Bone04", yaw=0.055 * math.sin(ph), pitch=0.03 * math.sin(ph * 2.0), roll=0.04 * math.cos(ph))
    arm.pose.bones["Bone04"].location = Vector((0.0, 0.0, 0.025 * math.sin(ph * 2.0)))
    set_bone("Bone01", yaw=-0.035 * math.sin(ph - 0.5), pitch=0.03 * math.sin(ph * 2.0 + 0.6))
    set_bone("Bone02", yaw=-0.045 * math.sin(ph - 0.9), pitch=-0.025 * math.sin(ph * 2.0 + 0.8))
    set_bone("Bone22", open=0.10 + 0.06 * math.sin(ph * 2.0))

    # Tail travelling wag
    set_bone("Bone05", yaw=0.16 * math.sin(ph - 0.8), pitch=0.04 * math.sin(ph * 2.0))
    set_bone("Bone06", yaw=0.22 * math.sin(ph - 1.5), pitch=0.05 * math.sin(ph * 2.0 + 0.5))

    # Diagonal turtle paddling: (FR + BL) opposite (FL + BR)
    # Power stroke sweeps backward (+swing) low; recovery lifts leg slightly.
    legs = [
        ("Bone07", "Bone08", "Bone09", 0.0),
        ("Bone30", "Bone31", "Bone32", 0.0),
        ("Bone27", "Bone28", "Bone29", math.pi),
        ("Bone24", "Bone25", "Bone26", math.pi),
    ]
    for b_up, b_mid, b_ft, off in legs:
        p = ph + off
        sw = math.sin(p)
        rec = max(0.0, -math.cos(p))  # lift during forward recovery
        set_bone(b_up, swing=0.38 * sw, lift=0.20 * rec)
        set_bone(b_mid, swing=-0.22 * math.sin(p - 0.6), lift=0.16 * rec)
        set_bone(b_ft, swing=-0.12 * sw, lift=0.10 * rec)

    # All 4 shell wings rhythmically flap & sweep
    for tag, b0, b1, b2, b3, b4, b5, _ in wing_groups:
        wph = ph - (0.3 if tag.startswith("B") else 0.0)
        fl = 0.22 * math.sin(wph)
        sw = 0.14 * math.cos(wph) + 0.10
        set_bone(b0, flap=fl, sweep=sw)
        set_bone(b1, flap=fl * 0.65, sweep=sw * 0.6)
        set_bone(b2, flap=fl * 0.40, sweep=sw * 0.4)
        set_bone(b3, flap=fl * 0.25)
        set_bone(b4, flap=fl * 0.50, sweep=sw * 0.5)
        set_bone(b5, flap=fl * 0.30)

    key_all(f, ALL_ANIM_BONES)
clear_pose()

# ---------- 5. ATTACK (36f @ 24fps): wind-up -> roaring fire breath -> recover ----------
def track(f, pts):
    if f <= pts[0][0]:
        return pts[0][1]
    if f >= pts[-1][0]:
        return pts[-1][1]
    for i in range(len(pts) - 1):
        f0, v0 = pts[i]
        f1, v1 = pts[i + 1]
        if f0 <= f <= f1:
            u = (f - f0) / max(1.0, (f1 - f0))
            u = u * u * (3.0 - 2.0 * u)
            return v0 + (v1 - v0) * u
    return pts[-1][1]

attack = make_action("Attack")
JAW_OPEN = [(1, 0.08), (7, 0.25), (12, 0.66), (24, 0.62), (30, 0.22), (37, 0.08)]
HEAD_PIT = [(1, 0.00), (7, 0.24), (12, 0.10), (24, 0.08), (31, 0.05), (37, 0.00)]
NECK_PIT = [(1, 0.00), (7, 0.18), (12, 0.06), (24, 0.04), (37, 0.00)]
BODY_PIT = [(1, 0.00), (7, 0.14), (12, -0.08), (24, -0.06), (37, 0.00)]
WING_FL  = [(1, 0.00), (7, 0.38), (12, 0.52), (24, 0.42), (32, 0.12), (37, 0.00)]
TAIL_YAW = [(1, 0.00), (7, -0.22), (14, 0.30), (21, -0.26), (29, 0.12), (37, 0.00)]

for f in range(1, 38):
    clear_pose()
    jaw = track(f, JAW_OPEN)
    hp = track(f, HEAD_PIT)
    np = track(f, NECK_PIT)
    bp = track(f, BODY_PIT)
    wf = track(f, WING_FL)
    ty = track(f, TAIL_YAW)
    roar = 1.0 if 10 <= f <= 26 else 0.0
    tremor = roar * 0.035 * math.sin(f * 2.4)

    set_bone("Bone04", pitch=bp + tremor * 0.4, yaw=0.03 * math.sin(f * 0.5))
    arm.pose.bones["Bone04"].location = Vector((0.0, 0.04 * roar, 0.02 * math.sin(f * 0.3)))
    set_bone("Bone01", pitch=np + tremor * 0.6)
    set_bone("Bone02", pitch=hp + tremor, yaw=roar * 0.03 * math.sin(f * 1.9))
    set_bone("Bone03", pitch=0.14 * roar)  # upper snout flares slightly during roar
    set_bone("Bone22", open=jaw + tremor * 0.8)

    set_bone("Bone05", yaw=ty, pitch=-0.08 * roar)
    set_bone("Bone06", yaw=ty * 1.35, pitch=-0.10 * roar)

    # Plant / brace legs outward during breath
    for b_up, b_mid, b_ft, sgn in [
        ("Bone07", "Bone08", "Bone09", -1.0),
        ("Bone27", "Bone28", "Bone29", -1.0),
        ("Bone24", "Bone25", "Bone26", 1.0),
        ("Bone30", "Bone31", "Bone32", 1.0),
    ]:
        set_bone(b_up, swing=0.22 * sgn * roar)
        set_bone(b_mid, swing=-0.12 * sgn * roar)

    for tag, b0, b1, b2, b3, b4, b5, _ in wing_groups:
        wtr = tremor * 1.4
        set_bone(b0, flap=wf + wtr, sweep=0.26 * roar)
        set_bone(b1, flap=wf * 0.7 + wtr, sweep=0.18 * roar)
        set_bone(b2, flap=wf * 0.4, sweep=0.10 * roar)
        set_bone(b4, flap=wf * 0.5 + wtr, sweep=0.12 * roar)

    key_all(f, ALL_ANIM_BONES)
clear_pose()

# ---------- 6. Material setup pointing at DragonTurtle.png ----------
if os.path.exists(SRC_TEX):
    img = bpy.data.images.load(SRC_TEX)
    mat = mesh.data.materials[0] if mesh.data.materials else bpy.data.materials.new("DragonTurtle_Mat")
    mat.name = "DragonTurtle_Mat"
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = img
        mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if len(mesh.data.materials) == 0:
        mesh.data.materials.append(mat)
    else:
        mesh.data.materials[0] = mat

# ---------- 7. Export clean FBX ----------
bpy.context.scene.render.fps = FPS
bpy.ops.object.select_all(action="DESELECT")
arm.select_set(True)
mesh.select_set(True)
bpy.context.view_layer.objects.active = arm

bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=True,
    global_scale=1.0,
    apply_unit_scale=True,
    use_space_transform=True,
    bake_space_transform=False,
    object_types={"ARMATURE", "MESH"},
    use_mesh_modifiers=True,
    mesh_smooth_type="FACE",
    add_leaf_bones=False,
    primary_bone_axis="Y",
    secondary_bone_axis="X",
    use_armature_deform_only=False,
    armature_nodetype="NULL",
    bake_anim=True,
    bake_anim_use_all_bones=True,
    bake_anim_use_nla_strips=False,
    bake_anim_use_all_actions=True,
    bake_anim_step=1.0,
    path_mode="AUTO",
    embed_textures=False,
    axis_forward="-Z",
    axis_up="Y",
)
print("EXPORTED_FBX", OUT_FBX, os.path.getsize(OUT_FBX))

import bpy, math, os
from mathutils import Vector, Quaternion

OUT_FBX = "/home/rabby/PirateRoyale/Assets/Models/SharkDragon.fbx"
TEX_DIR = "/home/rabby/PirateRoyale/Assets/Models/Textures"
arm = bpy.data.objects['SharkDragonRig']

# ---------- 1. strip IK constraints + IK/pole bones (FK-only rig for Unity) ----------
for pb in arm.pose.bones:
    while len(pb.constraints) > 0:
        pb.constraints.remove(pb.constraints[0])
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
for nm in [b.name for b in eb if b.name.startswith('IK_') or b.name.startswith('pole_')]:
    eb.remove(eb[nm])
bpy.ops.object.mode_set(mode='OBJECT')
print("BONES_AFTER", len(arm.data.bones), [b.name for b in arm.data.bones if b.name.startswith('IK')])

# ---------- 2. decimate teeth/eyes (Body already has 0.05 decimate; export applies it) ----------
def decimate_apply(obj_name, ratio):
    o = bpy.data.objects[obj_name]
    m = o.modifiers.new("SDDecimate", 'DECIMATE'); m.ratio = ratio
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.modifier_apply(modifier=m.name)
    o.select_set(False)
    print("DECIMATED", obj_name, len(o.data.vertices), len(o.data.polygons))
decimate_apply('Teeth_Upper', 0.30)
decimate_apply('Teeth_Lower', 0.30)
decimate_apply('Eyes', 0.50)

# ---------- rest tails + axis probing ----------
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

def best_axis_sign(bone, watch, desired, axes=(0,1,2)):
    """return (axis_idx, sign) rotating about local axis by +angle*sign moves watch along desired"""
    best=None
    for a in axes:
        d = probe_disp(bone, watch, a)
        score = d.dot(desired)
        if best is None or abs(score) > abs(best[2]):
            best = (a, 1 if score>=0 else -1, score)
    return best[0], best[1]

# semantic axis maps
SEM = {}
spine_chain = ['hips','spine','chest','neck_01','neck_02','head','tail_01','tail_02','tail_03','tail_04','tail_05','tail_06','tailfin_upper','tailfin_lower','dorsalfin','crest']
watch_head = 'head'
for b in spine_chain:
    w = 'tailfin_upper' if b.startswith('tail') or b=='hips' or b=='dorsalfin' else 'jaw'
    if b=='head': w='jaw'
    if b=='crest': w='crest'
    if b=='dorsalfin': w='dorsalfin'
    if b in ('tailfin_upper','tailfin_lower'): w=b
    yaw_ax, yaw_sg = best_axis_sign(b, w, Vector((1,0,0)), axes=(2,0,1))  # prefer Z
    pit_ax, pit_sg = best_axis_sign(b, w, Vector((0,0,-1)), axes=(0,1,2)) # nose/tip down
    SEM[b] = dict(yaw=(yaw_ax,yaw_sg), pitch=(pit_ax,pit_sg), watch=w)
# jaw open: tongue down (-Z)
jaw_ax, jaw_sg = best_axis_sign('jaw','tongue', Vector((0,0,-1)))
SEM['jaw'] = dict(open=(jaw_ax,jaw_sg))
# wings
for side in ('L','R'):
    for part in ('wing_upperarm','wing_forearm','wing_hand','wing_finger_01','wing_finger_02','wing_membrane_inner','wing_membrane_outer'):
        b = f"{part}.{side}"
        w = f"wing_finger_02.{side}"
        flap_ax, flap_sg = best_axis_sign(b, w, Vector((0,0,1)))
        sweep_ax, sweep_sg = best_axis_sign(b, w, Vector((0,1,0)))
        SEM[b] = dict(flap=(flap_ax,flap_sg), sweep=(sweep_ax,sweep_sg))
# legs: swing about best axis moving foot backward (+Y blender)
for b,w in [('front_upper.L','front_foot.L'),('front_lower.L','front_foot.L'),('front_foot.L','front_foot.L'),
            ('front_upper.R','front_foot.R'),('front_lower.R','front_foot.R'),('front_foot.R','front_foot.R'),
            ('hind_thigh.L','hind_toe.L'),('hind_shin.L','hind_toe.L'),('hind_foot.L','hind_toe.L'),
            ('hind_thigh.R','hind_toe.R'),('hind_shin.R','hind_toe.R'),('hind_foot.R','hind_toe.R'),
            ('pelvicfin.L','pelvicfin.L'),('pelvicfin.R','pelvicfin.R')]:
    sw_ax, sw_sg = best_axis_sign(b, w, Vector((0,1,0)))
    SEM[b] = dict(swing=(sw_ax,sw_sg))
for b in sorted(SEM):
    print("SEM", b, SEM[b])

def q_axis(axis_idx, angle):
    ax = Vector((1,0,0)) if axis_idx==0 else Vector((0,1,0)) if axis_idx==1 else Vector((0,0,1))
    return Quaternion(ax, angle)

def set_bone(name, **semantic):
    pb = arm.pose.bones[name]
    q = Quaternion()
    for sem_key, amount in semantic.items():
        if amount == 0.0: continue
        ax_sg = SEM[name][sem_key]
        q = q_axis(ax_sg[0], amount*ax_sg[1]) @ q
    pb.rotation_quaternion = q

def clear_pose():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion()
        pb.location = (0,0,0)

def key_all(frame, bones):
    for b in bones:
        arm.pose.bones[b].keyframe_insert("rotation_quaternion", frame=frame)

ALL_ANIM_BONES = list(SEM.keys())

# ---------- 3. SWIM action: 48f @24fps loop ----------
def make_action(name):
    act = bpy.data.actions.new(name)
    ad = arm.animation_data_create()
    ad.action = act
    # ensure slot (Blender 4.4+ layered actions)
    try:
        if len(act.slots)==0:
            act.slots.new(id_type='OBJECT', name=arm.name)
        ad.action_slot = act.slots[0]
    except Exception as e:
        print("SLOTWARN", e)
    return act

swim = make_action("Swim")
clear_pose()
# (bone, yaw_amp, lag, pitch_amp)
wave = [
 ('hips',      0.045, 0.00, 0.020),
 ('spine',     0.055, 0.05, 0.025),
 ('chest',     0.060, 0.10, 0.025),
 ('neck_01',   0.045, 0.16, 0.030),
 ('neck_02',   0.040, 0.22, 0.030),
 ('head',     -0.085, 0.28, 0.035),
 ('tail_01',   0.100, 0.30, 0.015),
 ('tail_02',   0.120, 0.38, 0.015),
 ('tail_03',   0.130, 0.46, 0.015),
 ('tail_04',   0.140, 0.54, 0.020),
 ('tail_05',   0.150, 0.62, 0.020),
 ('tail_06',   0.160, 0.70, 0.025),
 ('tailfin_upper', 0.200, 0.80, 0.030),
 ('tailfin_lower', 0.160, 0.76, 0.020),
 ('dorsalfin', 0.050, 0.45, 0.010),
 ('crest',     0.060, 0.24, 0.020),
]
TWO_PI = 2*math.pi
for f in range(1, 50, 2):
    t = (f-1)/48.0
    clear_pose()
    for (b, amp, lag, pamp) in wave:
        yaw = amp * math.sin(TWO_PI*(t - lag))
        pit = pamp * math.sin(TWO_PI*(t - lag) + 0.9)
        set_bone(b, yaw=yaw, pitch=pit)
    # roll/twist on hips via yaw-axis bones is covered; jaw breathing (parted)
    set_bone('jaw', open=0.16 + 0.07*math.sin(TWO_PI*t*2))
    # wings folded back along the body + gentle paddle sway.
    # NOTE: rotations stack down the bone chain, so per-bone amounts are
    # deliberately small (cumulative tip sweep ~0.9 rad max, flap ~level).
    # The first export used ~0.85/0.65/0.45/0.35 sweeps which wrapped the
    # wingtips across the body — broken; verified by FBX bone positions.
    ph = TWO_PI*(t-0.20)
    for side, sgn in (('L',1),('R',1)):
        set_bone(f'wing_upperarm.{side}', flap=-0.06+0.05*math.sin(ph), sweep=0.42+0.05*math.sin(ph+0.5))
        set_bone(f'wing_forearm.{side}',  flap=-0.05+0.04*math.sin(ph+0.6), sweep=0.28)
        set_bone(f'wing_hand.{side}',     flap=-0.04+0.03*math.sin(ph+1.0), sweep=0.18)
        set_bone(f'wing_finger_01.{side}',sweep=0.10)
        set_bone(f'wing_finger_02.{side}',sweep=0.10, flap=-0.02)
        set_bone(f'wing_membrane_inner.{side}', sweep=0.18)
        set_bone(f'wing_membrane_outer.{side}', sweep=0.18)
    # legs paddling: front pair phase 0, hind pair opposite; L/R alternate
    for side, off in (('L',0.0),('R',math.pi)):
        pf = TWO_PI*t + off
        set_bone(f'front_upper.{side}', swing=0.38*math.sin(pf))
        set_bone(f'front_lower.{side}', swing=0.30*math.sin(pf-0.9)+0.15)
        set_bone(f'front_foot.{side}',  swing=0.20*math.sin(pf-1.5))
        set_bone(f'hind_thigh.{side}',  swing=0.34*math.sin(pf+math.pi))
        set_bone(f'hind_shin.{side}',   swing=0.28*math.sin(pf+math.pi-0.9)+0.12)
        set_bone(f'hind_foot.{side}',   swing=0.18*math.sin(pf+math.pi-1.5))
    set_bone('pelvicfin.L', swing=0.15*math.sin(TWO_PI*t+0.7))
    set_bone('pelvicfin.R', swing=0.15*math.sin(TWO_PI*t+0.7+math.pi))
    key_all(f, ALL_ANIM_BONES)
clear_pose()
print("SWIM done")

# ---------- 4. ATTACK action: 36f bite ----------
attack = make_action("Attack")
def track(f, pts):
    # pts: sorted (frame, value); smoothstep interp
    if f <= pts[0][0]: return pts[0][1]
    if f >= pts[-1][0]: return pts[-1][1]
    for i in range(len(pts)-1):
        f0,v0 = pts[i]; f1,v1 = pts[i+1]
        if f0 <= f <= f1:
            u = (f-f0)/max(1.0,(f1-f0)); u = u*u*(3-2*u)
            return v0 + (v1-v0)*u
    return pts[-1][1]

JAW   = [(1,0.16),(7,0.55),(13,0.85),(16,0.10),(20,0.35),(28,0.18),(37,0.16)]
HPIT  = [(1,0.0),(7,-0.18),(13,0.38),(17,0.22),(24,-0.06),(37,0.0)]
SPIT  = [(1,0.0),(7,-0.10),(13,0.16),(20,0.04),(37,0.0)]
FLAP  = [(1,-0.06),(7,0.04),(13,0.22),(20,0.06),(30,-0.03),(37,-0.06)]
TAILP = [(1,0.0),(7,-0.25),(13,0.55),(18,-0.30),(26,0.10),(37,0.0)]
for f in range(1, 38):
    clear_pose()
    jaw = track(f, JAW); hp = track(f, HPIT); sp = track(f, SPIT); fl = track(f, FLAP); tp = track(f, TAILP)
    # base swim residual (small) so motion reads continuous
    t = (f-1)/48.0
    for (b, amp, lag, pamp) in wave:
        set_bone(b, yaw=amp*0.35*math.sin(TWO_PI*(t-lag)), pitch=pamp*math.sin(TWO_PI*(t-lag)+0.9))
    set_bone('jaw', open=jaw)
    set_bone('head', pitch=hp)
    set_bone('neck_01', pitch=hp*0.55)
    set_bone('neck_02', pitch=hp*0.70)
    set_bone('spine', pitch=sp)
    set_bone('chest', pitch=sp*0.8)
    for i,b in enumerate(['tail_01','tail_02','tail_03','tail_04','tail_05','tail_06','tailfin_upper','tailfin_lower']):
        k = (i+1)/8.0
        set_bone(b, yaw=tp*(0.4+0.6*k))
    flare = max(0.0, min(1.0, (fl+0.06)/0.28))
    for side in ('L','R'):
        set_bone(f'wing_upperarm.{side}', flap=fl, sweep=0.42-0.38*flare)
        set_bone(f'wing_forearm.{side}',  flap=fl*0.55, sweep=0.28-0.22*flare)
        set_bone(f'wing_hand.{side}',     flap=fl*0.4, sweep=0.18-0.14*flare)
        set_bone(f'wing_finger_01.{side}', sweep=0.10-0.06*flare)
        set_bone(f'wing_finger_02.{side}', sweep=0.10-0.06*flare, flap=fl*0.3)
        set_bone(f'wing_membrane_inner.{side}', sweep=0.18-0.14*flare)
        set_bone(f'wing_membrane_outer.{side}', sweep=0.18-0.14*flare)
        set_bone(f'front_upper.{side}', swing=0.3*math.sin(TWO_PI*t))
        set_bone(f'hind_thigh.{side}',  swing=0.3*math.sin(TWO_PI*t+math.pi))
    key_all(f, ALL_ANIM_BONES)
clear_pose()
for a in (swim, attack):
    n=0
    try:
        for layer in a.layers:
            for strip in layer.strips:
                ch=getattr(strip,'channelbag',None)
                if ch: n+=len(ch.fcurves)
    except Exception as e: print("fc err", e)
    print("ACTION", a.name, tuple(a.frame_range), "fcurves", n)

# ---------- 5. textures ----------
os.makedirs(TEX_DIR, exist_ok=True)
def save_img(img_name, out_name, size):
    img = bpy.data.images[img_name]
    w,h = img.size[:]
    img.scale(size, size)
    img.file_format = 'PNG'
    path = os.path.join(TEX_DIR, out_name)
    img.filepath_raw = path
    img.save()
    print("TEX", path, os.path.getsize(path))
save_img('Image_0', 'SharkDragon_Scales.png', 512)
save_img('Image_1', 'SharkDragon_Scales_Normal.png', 512)
save_img('Image_2', 'SharkDragon_Eyes.png', 256)

# ---------- 6. export FBX ----------
for o in bpy.data.objects: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX,
    use_selection=False,
    global_scale=1.0,
    apply_unit_scale=True,
    use_space_transform=True,
    bake_space_transform=False,
    object_types={'ARMATURE','MESH'},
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
print("BUILD_DONE")

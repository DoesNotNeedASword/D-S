"""Bake in-place actions against a CharacterKit master without changing its bind pose."""
import bpy
import json
import sys
import math
import numpy as np
from pathlib import Path
from mathutils import Vector, Matrix, Quaternion

family = sys.argv[sys.argv.index('--')+1]
folder = Path(__file__).resolve().parent / family
bpy.ops.wm.open_mainfile(filepath=str(folder / (family+'Kit.blend')))
scene = bpy.context.scene
scene.render.fps = 30
scene.frame_start = 1
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
bones = rig.data.bones
is_goblin = family == 'Goblin'
walk = rig.animation_data.action
walk.use_fake_user = True
walk.name = 'Kit Walk'
cache = []
for i in range(31):
    scene.frame_set(i+1)
    cache.append({b.name:b.matrix.copy() for b in rig.pose.bones})
rig.animation_data.action = None

def turn(x=0,y=0,z=0):
    return Quaternion((0,0,1),math.radians(z)) @ Quaternion((0,1,0),math.radians(y)) @ Quaternion((1,0,0),math.radians(x))

def ease(t, a, b):
    u = min(1,max(0,(t-a)/(b-a)))
    return u*u*(3-2*u)

def aim(name, direction):
    b = bones[name]
    return (b.tail_local-b.head_local).rotation_difference(Vector(direction))

def pose(kind, t, frame):
    moving = kind=='Stride'
    phase = t*2*math.pi
    breath = math.sin(phase)
    # The strike crosses the contact pose on frame 22 of 31.
    draw = (ease(t,0,.49)-ease(t,.50,.70)) if kind=='Attack' else 0
    hit = (ease(t,.51,.70)-ease(t,.74,1)) if kind=='Attack' else 0
    values = {}
    def head(name):
        bone=bones[name]
        if bone.parent is None: return bone.head_local.copy()
        p=bone.parent
        return values[p.name] @ p.matrix_local.inverted() @ bone.head_local
    def set_pose(name,rotation):
        values[name]=Matrix.Translation(head(name)) @ (rotation @ bones[name].matrix_local.to_quaternion()).to_matrix().to_4x4()
    def source(name):
        return cache[frame][name].to_quaternion() @ bones[name].matrix_local.to_quaternion().inverted()
    if moving:
        for b in bones:
            values[b.name]=cache[frame][b.name].copy()
        if not is_goblin:
            # Leave enough reach at double support without scaling the legs.
            for bone in bones:
                if bone.name!='Root':
                    values[bone.name][2][3]-=.067
    elif not is_goblin:
        for b in bones:
            set_pose(b.name,turn())
            if b.name=='Pelvis': values[b.name][2][3]-=.028-.005*breath
            if b.name=='Chest': set_pose(b.name,turn(1.7*breath,1.3*breath))
            if b.name=='Head': set_pose(b.name,turn(1.5*breath,0,4*math.sin(phase+.4)))
            if b.name.startswith('Arm.'):
                side=-1 if b.name.endswith('.R') else 1
                set_pose(b.name,aim(b.name,(.28*side,.16-.06*breath,-1)))
            if b.name.startswith('Forearm.'):
                side=-1 if b.name.endswith('.R') else 1
                set_pose(b.name,aim(b.name,(.18*side,-.40-.07*breath,-1)))
    else:
        set_pose('Root',turn())
        set_pose('Pelvis',turn(0,1.3*breath,-9*draw+8*hit))
        values['Pelvis'].translation += Vector((.009*breath,.026*draw-.035*hit,-.053+.008*breath-.028*draw))
        set_pose('Spine',turn(3+1.6*breath-8*draw+13*hit,0,-12*draw+12*hit))
        set_pose('Chest',turn(4+2.9*breath-12*draw+17*hit,-2.1*breath,-21*draw+21*hit))
        set_pose('Neck',turn(2+1.2*breath,1.6*breath,-6*draw+9*hit))
        set_pose('Head',turn(2*math.sin(phase-.6)-5*draw+7*hit,2*breath,5*math.sin(phase+.3)))
        set_pose('Loin',turn(-8+2*breath-12*hit,4*breath,-5*draw))
        set_pose('Arm.R', aim('Arm.R',(-.49-.19*draw,.24+.53*draw-1.10*hit,-.82+.94*draw+.45*hit+.033*breath)))
        set_pose('Forearm.R',aim('Forearm.R',(-.40+.44*draw+.73*hit,-.93+.68*draw,-.28+1.16*draw-.25*hit+.062*breath)))
        set_pose('Hand.R',turn(-58-30*draw+46*hit+4*breath,5-9*hit,6-12*draw+8*hit))
        set_pose('Arm.L',aim('Arm.L',(.56+.1*draw,.22-.73*draw+.46*hit,-.83+.072*breath)))
        set_pose('Forearm.L',aim('Forearm.L',(.37,-.63-.15*draw+.35*hit,-.82+.58*draw+.07*breath)))
        set_pose('Hand.L',turn(-3+6*breath,8,-8*draw))
    # Solve both planted feet after changing stride length. Preserve the kit's upper body and toe roll.
    stance = .55 if is_goblin else .56
    stride = 1.01 if is_goblin else 1.24
    for side,tag in [(-1,'.R'),(1,'.L')]:
        u=(t+(0 if side>0 else .5))%1
        thigh,shin,foot=[n+tag for n in ('Thigh','Shin','Foot')]
        hip=head(thigh)
        ankle=bones[foot].head_local.copy()
        ankle.x=side*(.167 if is_goblin else .116)
        ankle.y=side*.035
        ankle.z+=.002
        if moving:
            if u<=stance:
                pos=u/stance-.5
            else:
                q=(u-stance)/(1-stance)
                pos=.5-q+math.sin(2*math.pi*q)/(stance*2*math.pi)
                ankle.z+=.096*math.sin(math.pi*q)**2
            ankle.y=.004+stride*stance*pos
        d=ankle-hip
        length=d.length
        d.normalize()
        pole=Vector((.35*side,-1,0))
        pole=(pole-pole.dot(d)*d).normalized()
        a,b=bones[thigh].length,bones[shin].length
        along=(length*length+a*a-b*b)/(2*length)
        if along > a+.001: raise ValueError(f'Stride exceeds reach {family} {frame} {length-a-b:.4f}')
        knee=hip+d*along+pole*math.sqrt(max(0,a*a-along*along))
        set_pose(thigh,aim(thigh,knee-hip))
        set_pose(shin,aim(shin,ankle-knee))
        set_pose(foot,source(foot) if moving else turn())
    return values

def points(mesh):
    a=np.empty(len(mesh.vertices)*3,np.float32)
    mesh.vertices.foreach_get('co',a)
    return a.reshape(-1,3)

def check(action):
    body=bpy.data.objects['Body']
    edges=np.array([e.vertices[:] for e in body.data.edges])
    def lengths(p): return np.linalg.norm(p[edges[:,0]]-p[edges[:,1]],axis=1)
    neutral=lengths(points(body.data))
    first=None
    worst=0
    max_change=0
    for f in range(1,scene.frame_end+1):
        scene.frame_set(f)
        deformed=points(body.evaluated_get(bpy.context.evaluated_depsgraph_get()).data)
        delta=np.abs(lengths(deformed)-neutral)
        if first is None: first=deformed.copy()
        worst=max(worst,float(np.quantile(delta,.99)))
        max_change=max(max_change,float(delta.max()))
    return dict(frames=scene.frame_end,loop_mm=round(float(np.max(abs(first-deformed)))*1000,3),
                edge_delta_p99_mm=round(worst*1000,2),max_delta_mm=round(max_change*1000,2))

def export(name, count):
    scene.frame_end=count+1
    rig.animation_data.action=None
    previous={}
    for i in range(count+1):
        matrices=pose(name,i/count,i if count==30 else 0)
        for key,matrix in matrices.items():
            b=bones[key]
            parent=b.parent
            local=b.matrix_local.inverted() @ (parent.matrix_local @ matrices[parent.name].inverted() if parent else Matrix.Identity(4)) @ matrix
            bone=rig.pose.bones[key]
            bone.rotation_mode='QUATERNION'
            q=local.to_quaternion()
            if key in previous and previous[key].dot(q)<0: q.negate()
            previous[key]=q.copy()
            bone.rotation_quaternion=q
            bone.keyframe_insert('rotation_quaternion',frame=1+i,group=key)
            if key=='Pelvis':
                bone.location=local.translation
                bone.keyframe_insert('location',frame=1+i,group=key)
    action=rig.animation_data.action
    action.name=name
    action.use_fake_user=True
    report[name]=check(action)
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(folder/(name+'.fbx')),use_selection=True,object_types={'ARMATURE'},
        apply_scale_options='FBX_SCALE_UNITS',add_leaf_bones=False,bake_anim=True,bake_anim_use_all_bones=True,
        bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,bake_anim_step=1.,
        axis_forward='-Z',axis_up='Y',path_mode='STRIP')

report={}
export('Stride',30)
export('Idle',90)
if is_goblin:
    export('Attack',30)
rig.animation_data.action=bpy.data.actions['Stride']
scene.frame_end=31
scene.frame_set(1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(folder/(family+'Motion.blend')),compress=True)
(folder/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(report))

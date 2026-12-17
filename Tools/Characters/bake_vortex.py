"""UnitPipeline extension for a hovering mantle, two heavy arms and a vortex tail.
Blender -b -P bake_vortex.py -- PATH_TO_UNITPIPELINE [source.glb]
"""
import bpy
import bmesh
import json
import hashlib
import sys
import shutil
import numpy as np
from pathlib import Path
from math import sin, cos, pi, radians
from mathutils import Vector, Matrix, Euler

args = sys.argv[sys.argv.index('--')+1:]
sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(args[0])/'tools'))
import pipeline
from projection import bake_front
pipeline.verify()
folder = Path(__file__).resolve().parent/'Ember'
art = folder.parents[2]/'Assets/CharacterKit/Resources/Ember/Art'
art.mkdir(parents=True,exist_ok=True)
src = folder/'source.glb'
if len(args)>1:
    pipeline.validate_source(Path(args[1]))
    shutil.copyfile(args[1],src)
pipeline.validate_source(src)
report={'profile':'Vortex','quality':'standard','seed':42,'source':pipeline.sha(src),'reference':pipeline.sha(folder/'Concept.png')}
bpy.ops.wm.read_factory_settings(use_empty=True)
ctx = bpy.context
scene = ctx.scene
scene.render.fps = 30
ctx.preferences.filepaths.save_version = 0
bpy.ops.import_scene.gltf(filepath=str(src))
body=next(o for o in scene.objects if o.type=='MESH')
mesh=body.data
mesh.transform(body.matrix_world)
body.parent=None
body.matrix_world=Matrix.Identity(4)
for o in list(scene.objects):
    if o!=body: bpy.data.objects.remove(o,do_unlink=True)
body.name='Furnace'
mesh.name='Furnace'
ctx.view_layer.objects.active=body
body.select_set(True)
bm=bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.00001)
bm.to_mesh(mesh)
bm.free()
report['original_triangles']=len(mesh.polygons)
if len(mesh.polygons)>19800:
    decimate=body.modifiers.new('Silhouette','DECIMATE')
    decimate.ratio=19750/len(mesh.polygons)
    decimate.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier=decimate.name)
mesh=body.data
mesh.update()
def coords(m):
    p=np.empty(len(m.vertices)*3,np.float32)
    m.vertices.foreach_get('co',p)
    return p.reshape(-1,3)
points=coords(mesh)
points-=(.5*(points[:,0].max()+points[:,0].min()),.5*(points[:,1].max()+points[:,1].min()),points[:,2].min())
points/=np.ptp(points[:,2])
width=float(np.ptp(points[:,0]))
H=1.77
lift=.175
def world(x,y,z):
    return (x*H*width,y*H,z*H+lift)
mesh.vertices.foreach_set('co',np.ascontiguousarray(points*[H,H,H]+[0,0,lift],dtype=np.float32).ravel())
for p in mesh.polygons: p.use_smooth=True
mesh.update()
report.update(triangles=len(mesh.polygons),width=width)
bake_front(body,folder/'Concept.png',report,art)
print('PROJECTED',report,flush=True)
# Use the new surface texture in the editable master as well as in Unity.
for img in bpy.data.images:
    if img.name.startswith('FrontDetail'):
        img.filepath='//../../../Assets/CharacterKit/Resources/Ember/Art/Texture_0.png'

data=bpy.data.armatures.new('Vortex')
rig=bpy.data.objects.new('Ember',data)
scene.collection.objects.link(rig)
ctx.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
def bone(name, xyz, parent=None):
    b=data.edit_bones.new(name)
    b.head=world(*xyz)
    b.tail=b.head+Vector((0,0,.13))
    if parent: b.parent=data.edit_bones[parent]
bone('Root',(0,0,0))
bone('Mantle',(0,0,.46),'Root')
bone('Mask',(0,0,.69),'Mantle')
bone('Crown',(0,0,.79),'Mask')
bone('Heart',(0,-.16,.565),'Mantle')
bone('Whorl',(0,0,.4),'Mantle')
bone('Wake',(0,0,.2),'Whorl')
for side,s in [(-1,'.R'),(1,'.L')]:
    bone('Pauldron'+s,(side*.20,0,.61),'Mantle')
    bone('Arm'+s,(side*.25,0,.58),'Pauldron'+s)
    bone('Fist'+s,(side*.335,0,.437),'Arm'+s)
bpy.ops.object.mode_set(mode='OBJECT')
groups={b.name:body.vertex_groups.new(name=b.name) for b in data.bones}
def smooth(a,b,t):
    v=max(0.,min(1.,(t-a)/(b-a)))
    return v*v*(3-2*v)
maximum=0
for i,(x,y,z) in enumerate(points):
    side='.R' if x<0 else '.L'
    u=abs(x)/width
    w={}
    def add(key,value):
        if value>.0001: w[key]=float(value)
    shoulder=smooth(.15,.256,u) * (1-smooth(.70,.80,z)*(1-smooth(.16,.27,u)))
    base=1-shoulder
    arm=1-smooth(.51,.605,z)
    fist=1-smooth(.412,.50,z)
    add('Pauldron'+side,shoulder*(1-arm))
    add('Arm'+side,shoulder*arm*(1-fist))
    add('Fist'+side,shoulder*arm*fist)
    neck=smooth(.644,.735,z)
    crown=smooth(.77,.87,z)
    tail=1-smooth(.30,.43,z)
    tip=1-smooth(.12,.25,z)
    core=(1-smooth(.05,.134,((u*1.35)**2+(z-.565)**2)**.5))*smooth(.006,.078,-y)
    add('Mask',base*neck*(1-crown))
    add('Crown',base*neck*crown)
    add('Whorl',base*tail*(1-tip))
    add('Wake',base*tail*tip)
    add('Heart',base*(1-neck-tail)*core)
    add('Mantle',base*(1-neck-tail)*(1-core))
    top=sorted(w.items(),key=lambda x:-x[1])[:4]
    total=sum(v for _,v in top)
    for k,v in top: groups[k].add([i],v/total,'REPLACE')
    maximum=max(maximum,len(top))
body.parent=rig
body.modifiers.new('Thermal current','ARMATURE').object=rig
report.update(max_influences=maximum,bones=len(data.bones))
assert all(any(v.groups) for v in mesh.vertices)
def fbx(path,anim):
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    body.select_set(not anim)
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'ARMATURE','MESH'},
        apply_scale_options='FBX_SCALE_UNITS',add_leaf_bones=False,bake_anim=anim,bake_anim_use_all_bones=True,
        bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,bake_anim_step=1.,
        axis_forward='-Z',axis_up='Y',path_mode='STRIP',use_mesh_modifiers=False)
fbx(art/'Vortex.fbx',False)

def pose(name,frame,frames):
    t=frame/frames
    travel=name=='Stride'
    strike=name=='Attack'
    a=2*pi*t
    charge=(smooth(.0,.52,t)-smooth(.53,.70,t)) if strike else 0
    blast=(smooth(.51,.70,t)-smooth(.71,1.,t)) if strike else 0
    drift=1 if travel else 0
    def key(name,x=0,y=0,z=0,offset=(0,0,0),scale=1):
        bone=rig.pose.bones[name]
        axes=bone.bone.matrix_local.to_3x3()
        rot=Euler(tuple(map(radians,(x,y,z)))).to_matrix()
        bone.rotation_mode='QUATERNION'
        bone.rotation_quaternion=(axes.inverted() @ rot @ axes).to_quaternion()
        bone.location=axes.inverted() @ Vector(offset)
        bone.scale=(scale,scale,scale)
        for channel in ('rotation_quaternion','location','scale'):
            bone.keyframe_insert(channel,frame=frame+1,group=name)
    key('Root')
    key('Mantle',2*sin(a)+10*drift-14*charge+15*blast,3*sin(a)*drift,3*sin(a),
        (.024*sin(a)*drift,.035*cos(a)+.11*charge-.23*blast,.061*sin(a)+.14*charge-.055*blast))
    key('Mask',2*cos(a)-6*drift+13*charge-9*blast,3*sin(a),5*sin(a+.7))
    key('Crown',-7*drift+5*sin(2*a)-15*charge,7*sin(a),3*cos(a),scale=1+.05*sin(2*a)+.14*charge)
    key('Heart',0,0,0,(0,-.015*sin(2*a)-.09*blast,0),1+.057*cos(2*a)+.23*charge+.33*blast)
    key('Whorl',7*sin(a+.6)+18*drift,8*cos(a),18*sin(a)+27*charge-19*blast)
    key('Wake',13*sin(a+1)+23*drift,17*cos(a+.5),24*sin(a+.3)+32*charge-22*blast)
    for side,s in [(-1,'.R'),(1,'.L')]:
        swing=side*sin(a)*drift
        key('Pauldron'+s,4*cos(a)+8*swing,side*(3*sin(a)-8*charge+3*blast),side*(10*charge-8*blast))
        key('Arm'+s,3*sin(a)+14*swing+11*charge-41*blast,side*(-2*cos(a)-25*charge+14*blast),side*5*cos(a))
        key('Fist'+s,-7+6*sin(a+.45)-12*swing-42*charge-13*blast,side*(3*sin(a)+12*charge+4*blast),side*(6*sin(a)-16*charge+10*blast))

edges=np.array([e.vertices[:] for e in mesh.edges])
def edgesizes(p):return np.linalg.norm(p[edges[:,0]]-p[edges[:,1]],axis=1)
rest=edgesizes(coords(mesh))
for name,count in [('Idle',90),('Stride',45),('Attack',30)]:
    scene.frame_start=1
    scene.frame_end=count+1
    rig.animation_data_create()
    rig.animation_data.action=None
    for frame in range(count+1): pose(name,frame,count)
    act=rig.animation_data.action
    act.name=name
    act.use_fake_user=True
    worst=0
    for frame in range(1,count+2):
        scene.frame_set(frame)
        xyz=coords(body.evaluated_get(ctx.evaluated_depsgraph_get()).data)
        assert np.isfinite(xyz).all()
        if frame==1: start=xyz
        worst=max(worst,float(np.quantile(abs(edgesizes(xyz)-rest),.99)))
    report[name]={'frames':count+1,'loop_mm':round(1000*float(np.max(abs(start-xyz))),3),'edge_delta_p99_mm':round(worst*1000,2)}
    fbx(folder/(name+'.fbx'),True)

rig.animation_data.action=bpy.data.actions['Idle']
scene.frame_end=91
scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=str(folder/'Vortex.blend'),compress=True)
(folder/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(report))

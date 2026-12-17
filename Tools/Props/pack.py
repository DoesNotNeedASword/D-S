"""Build packed Blender sources and game meshes from validated UnitPipeline static jobs."""
import bpy, bmesh, json, sys, math, hashlib, struct, shutil
import numpy as np
from mathutils import Matrix
from pathlib import Path

tools=Path(__file__).resolve().parent
root=tools.parents[1]
res=root/'Assets/Prototype/Resources/Atelier'
maps=res/'Maps'
maps.mkdir(exist_ok=True)
source=tools/'Source'
source.mkdir(exist_ok=True)
work=root/'Logs/Props'
catalog=json.loads((tools/'catalog.json').read_text())
args=sys.argv[sys.argv.index('--')+1:]

def load(name):
    path=work/name/'source.glb'
    if path.exists():
        info=json.loads((path.parent/'report.json').read_text())
        assert info['status']=='GLB' and info['sha']==hashlib.sha256(path.read_bytes()).hexdigest()
        shutil.copyfile(path,source/(name+'.glb'))
    path=source/(name+'.glb')
    raw=path.read_bytes()
    length=struct.unpack_from('<I',raw,12)[0]
    doc=json.loads(raw[20:20+length])
    assert len(doc['images'])==1 and doc['images'][0]['mimeType']=='image/png'
    buf=doc['bufferViews'][doc['images'][0]['bufferView']]
    start=28+length+buf.get('byteOffset',0)
    texture=raw[start:start+buf['byteLength']]
    assert texture.startswith(b'\x89PNG')
    (maps/(name+'.png')).write_bytes(texture)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    bpy.context.preferences.filepaths.file_preview_type='NONE'
    bpy.ops.import_scene.gltf(filepath=str(path))
    ob,=[o for o in bpy.context.scene.objects if o.type=='MESH']
    ob.data.transform(ob.matrix_world)
    ob.parent=None
    ob.matrix_world=Matrix.Identity(4)
    ob.name=ob.data.name=name
    bpy.context.view_layer.objects.active=ob
    ob.select_set(True)
    return ob

def pack(name,cfg):
    obj=load(name)
    mesh=obj.data
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=1e-5)
    if cfg.get('largest'):
        # Thin tools may acquire isolated specks at the edge of a reference cell.
        remaining=set(bm.verts)
        islands=[]
        while remaining:
            stack=[remaining.pop()]
            island=[]
            while stack:
                v=stack.pop()
                island.append(v)
                for edge in v.link_edges:
                    other=edge.other_vert(v)
                    if other in remaining:
                        remaining.remove(other)
                        stack.append(other)
            islands.append(island)
        main=max(islands,key=len)
        bmesh.ops.delete(bm,geom=[v for island in islands if island is not main for v in island],context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    if len(mesh.polygons)>cfg['target']:
        m=obj.modifiers.new('Budget','DECIMATE')
        m.ratio=cfg['target']/len(mesh.polygons)
        m.use_collapse_triangulate=True
        bpy.ops.object.modifier_apply(modifier=m.name)
    mesh=obj.data
    for poly in mesh.polygons: poly.use_smooth=True
    x,y,z=cfg['size']
    for angle,axis in zip(cfg.get('rotation',[0,0,0]),'XYZ'):
        mesh.transform(Matrix.Rotation(math.radians(angle),4,axis))
    p=np.array([v.co[:] for v in mesh.vertices])
    rawsize=np.ptp(p,axis=0)
    assert np.isfinite(p).all() and min(rawsize)>.001
    p=(p-p.min(axis=0))/rawsize-[.5,.5,cfg.get('pivot',.5)]
    p*=[x,z,y]
    if cfg.get('flat_top'):
        # Preserve the bevel, but make the actual contact surface match the collision plane.
        top=p[:,2]
        top[:]=np.interp(top,[0,.865,.959,1],[0,.865,.998,1])
    mesh.vertices.foreach_set('co',np.ascontiguousarray(p,dtype='f').ravel())
    if cfg.get('pair'):
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.translate(bm,verts=bm.verts[:],vec=(-x*.55,0,0))
        dup=bmesh.ops.duplicate(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:])
        bmesh.ops.translate(bm,verts=[v for v in dup['geom'] if isinstance(v,bmesh.types.BMVert)],vec=(x*1.1,0,0))
        bm.to_mesh(mesh)
        bm.free()
    mesh.update()
    assert mesh.uv_layers.active and len(mesh.polygons)<=(cfg['target']+2)*(2 if cfg.get('pair') else 1)
    for img in bpy.data.images:
        if img.source=='FILE' and img.users:
            if not img.packed_file: img.pack()
            img.filepath_raw='//../../../Assets/Prototype/Resources/Atelier/Maps/'+name+'.png'
    bpy.ops.wm.obj_export(filepath=str(res/(name+'.obj')),export_selected_objects=True,export_materials=False,
        export_uv=True,export_normals=True,forward_axis='NEGATIVE_Z',up_axis='Y')
    bpy.ops.wm.save_as_mainfile(filepath=str(source/(name+'.blend')),compress=True)
    record=dict(triangles=len(mesh.loop_triangles),vertices=len(mesh.vertices),raw=np.round(rawsize,3).tolist(),
        bounds=[round(x*2.1,4) if cfg.get('pair') else x,y,z],source_sha256=hashlib.sha256((source/(name+'.glb')).read_bytes()).hexdigest())
    (source/(name+'.json')).write_text(json.dumps(record,indent=2)+'\n')
    print('PACKED',name,record['triangles'],record['raw'],flush=True)

def shelf():
    # Retain the workbench's wood and metal trim on storage and wall shelves.
    obj=bpy.data.objects['Workbench']
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    result=bmesh.ops.bisect_plane(bm, geom=bm.verts[:]+bm.edges[:]+bm.faces[:], dist=.00001,
        plane_co=(0,0,.809),plane_no=(0,0,1),clear_inner=True)
    edges=[e for e in result['geom_cut'] if isinstance(e,bmesh.types.BMEdge) and e.is_boundary]
    cap=bmesh.ops.holes_fill(bm,edges=edges,sides=0)['faces']
    uv=bm.loops.layers.uv.active
    # The reverse side also faces the player on vertical rack supports.
    for face in cap:
        face.smooth=False
        for loop in face.loops:
            x,y,_=loop.vert.co
            loop[uv].uv=(.224+.425*x,.606+.38*y)
    for v in bm.verts: v.co.z=(v.co.z-.809)/.191-.5
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    obj.name='Shelf'
    bpy.ops.wm.obj_export(filepath=str(res/'Shelf.obj'),export_selected_objects=True,export_materials=False,
        export_uv=True,export_normals=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_triangulated_mesh=True)
    print('PACKED Shelf',len(obj.data.loop_triangles))

for name in (args or list(catalog)):
    pack(name,catalog[name])
    if name=='Workbench': shelf()

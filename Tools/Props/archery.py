"""Blender 5.2. Rebuild the ash bow and fletched arrow from dimensioned cross sections."""
import bpy
from pathlib import Path
from math import pi, sin, cos

tools = Path(__file__).resolve().parent
dest = tools.parents[1] / "Assets/Prototype/Resources/Atelier"
palette = ["895433", "a97042", "bc8955", "593522", "47291b", "72422c",
           "ba8544", "e3b667", "efe2bb", "b49d78", "8a9190", "586264"]
vertices, faces, colors = [], [], []

def tube(rows, tint, sides=8):
    # Cross sections (height, offset, half width, half depth).
    start = len(vertices)
    for z, x, a, b in rows:
        for i in range(sides):
            angle = 2*pi*i/sides
            vertices.append((x+a*cos(angle), b*sin(angle), z))
    for j, step in enumerate(rows[1:]):
        k = start + sides*j
        for i in range(sides):
            a,b = k+i, k+(i+1)%sides
            faces.append((a,b,b+sides,a+sides))
            colors.append(tint[i%len(tint)])
    for j in (0,len(rows)-1):
        ring = [start + j*sides+i for i in range(sides)]
        faces.append(ring if j else ring[::-1])
        colors.append(tint[0])

def band(z,r,w,hues,x=0):
    tube([(z+d*w,x,r*s,r*s) for d,s in [(-.5,.91),(-.36,1),(.36,1),(.5,.91)]],hues)

def export(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    uv = mesh.uv_layers.new()
    for face, color in zip(mesh.polygons,colors):
        for loop in face.loop_indices:
            uv.data[loop].uv = ((color+.5)/len(palette),.5)
    image = bpy.data.images.new(name, width=len(palette)*32, height=32)
    pixels = []
    for hexcode in palette:
        pixels += [int(hexcode[i:i+2],16)/255 for i in (0,2,4)] + [1]
    image.pixels = [v for y in range(32) for c in range(len(palette)) for x in range(32) for v in pixels[4*c:4*c+4]]
    image.filepath_raw = str(dest / "Maps" / (name+".png"))
    image.file_format = 'PNG'
    image.save()
    image.pack()
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    material.node_tree.links.new(tex.outputs[0], nodes["Principled BSDF"].inputs["Base Color"])
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bpy.ops.wm.obj_export(filepath=str(dest/(name+".obj")), export_materials=False,
        export_uv=True,export_normals=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_triangulated_mesh=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(tools / "Source" / (name+".blend")),compress=True)
    vertices.clear()
    faces.clear()
    colors.clear()

profile = [(0,0,.025,.023),(.14,.002,.029,.022),(.24,.017,.032,.022),
           (.4,.069,.029,.02),(.56,.159,.022,.016),(.66,.252,.015,.013),
           (.707,.285,.013,.011),(.733,.292,.008,.008)]
tube([(-z,x,a,b) for z,x,a,b in profile[:0:-1]]+profile,[0,1,2,1,0,1,2,0])
for sign in (1,-1):
    for j in range(5):
        band(sign*(.012+.024*j),.032,.024,[3,5,4,3])
    band(sign*.126,.034,.019,[6,7,6,5],.001)
    band(sign*.698,.018,.02,[3,5],.279)
tube([(-.702,.281,.003,.003),(0,.281,.003,.003),(.702,.281,.003,.003)],[8,9],5)
export("Bow")

tube([(-.411,0,.009,.009),(.297,0,.011,.011)],[0,1,2,1])
tube([(.278,0,.021,.021),(.297,0,.024,.024),(.316,0,.043,.022),(.415,0,.001,.001)],[10,11,10,11],6)
for z in (-.392,-.244,.267):
    band(z,.014,.026,[3,5,4])
for fin in range(3):
    start = len(vertices)
    a = fin*2*pi/3
    for width in [-.002,.002]:
        for z,r in [(-.39,.009),(-.365,.048),(-.277,.044),(-.242,.009)]:
            vertices.append((r*cos(a)-width*sin(a),r*sin(a)+width*cos(a),z))
    for idx in [(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3)]:
        faces.append(tuple(start+i for i in idx))
        colors.append(8 if fin!=2 else 9)
export("Arrow")

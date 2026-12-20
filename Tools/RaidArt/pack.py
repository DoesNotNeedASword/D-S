"""Prepare the UnitPipeline models and GoblinKit drops for the existing Atelier loader."""
from pathlib import Path
import json
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
import numpy as np

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
TARGET = ROOT / "Assets/Prototype/Resources/Atelier"
KIT = TOOLS.parent / "Characters/Goblin/GoblinKit.blend"

# Rotation from the image's view into the gameplay frame. Blender's -Y faces Unity +Z.
# Dimensions below are width / depth / height, measured in metres.
CAMP = {
    "GoblinChest": ((-17, 0, -26), (1, .65, .65)),
    "GoblinHut": ((-3, 0, -18), (3, 3, 2.18)),
    "GoblinTent": ((-9, 6, 21), (2, 2, 1.57)),
}
# blade length, socket compensation along the long axis, source mesh
WEAPONS = {
    "Longsword": (1.2, .405, "Sword"),
    "Dagger": (.6, .165, "Dagger"),
    "Club": (.82, .205, "Hunter_Club"),
    "Staff": (1.46, .25, "Shaman_Staff"),
}
DROPS = {"WolfFang", "Club", "Staff"}


def repair_junctions(mesh):
    """Unpinch sub-centimetre edges shared by four faces in Pixal3D's thin details."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for _ in range(4):
        pinches = [e for e in bm.edges if len(e.link_faces) > 2 and e.calc_length() < .01]
        if not pinches:
            break
        bmesh.ops.collapse(bm, edges=pinches, uvs=False)
    assert all(e.is_manifold for e in bm.edges)
    # Split disconnected surface fans meeting at one point. Keep per-corner UVs and
    # a small separation so the OBJ importer's vertex weld cannot rejoin the fans.
    bm.faces.index_update()
    for vertex in list(bm.verts):
        if vertex.is_manifold:
            continue
        pending = set(vertex.link_faces)
        while pending:
            fan = [min(pending, key=lambda f: f.index)]
            pending.remove(fan[0])
            for face in fan:
                for edge in face.edges:
                    if vertex in edge.verts:
                        for neighbor in edge.link_faces:
                            if neighbor in pending:
                                pending.remove(neighbor)
                                fan.append(neighbor)
            if not pending:
                break
            ring = [v.co for face in fan for v in face.verts if v != vertex]
            split = bm.verts.new(vertex.co.lerp(sum(ring, Vector()) / len(ring), .02))
            for face in fan:
                clone = bm.faces.new([split if v == vertex else v for v in face.verts], face)
                for src, dst in zip(face.loops, clone.loops):
                    dst.copy_from(src)
                bm.faces.remove(face)
    for edge in list(bm.edges):
        if not edge.link_faces:
            bm.edges.remove(edge)
    assert all(v.is_manifold for v in bm.verts) and all(e.is_manifold for e in bm.edges)
    assert all(face.calc_area() > 1e-10 for face in bm.faces)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def isolate_fang(mesh):
    """The central fang is the lowest connected island in the hunter's necklace."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
    first = min(bm.verts, key=lambda v: v.co.z)
    keep, pending = {first}, [first]
    for vertex in pending:
        for edge in vertex.link_edges:
            other = edge.other_vert(vertex)
            if other not in keep:
                keep.add(other)
                pending.append(other)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v not in keep], context="VERTS")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def straighten(points, edges, length, offset):
    # Props mounted on the goblin armature use the body origin. Find the shaft axis in
    # rest pose, then centre the cross section at the point gripped by the player.
    axis = np.linalg.eigh(np.cov(points.T))[1][:, -1]
    if axis[2] < 0:
        axis *= -1
    across = np.cross((0, 0, 1), axis)
    across /= np.linalg.norm(across)
    points = points @ np.stack((across, np.cross(axis, across), axis)).T
    points *= length / np.ptp(points[:, 2])
    points[:, 2] -= points[:, 2].min() + length / 2
    a, b = points[np.array([edge.vertices[:] for edge in edges]).T]
    crosses = (a[:, 2] < -offset) != (b[:, 2] < -offset)
    a, b = a[crosses], b[crosses]
    grip = a + (b - a) * ((-offset - a[:, 2:]) / (b[:, 2:] - a[:, 2:]))
    points[:, :2] -= (grip[:, :2].min(0) + grip[:, :2].max(0)) / 2
    return points


def export(name):
    file = KIT if name in DROPS else TOOLS / "Source" / (name + ".blend")
    bpy.ops.wm.open_mainfile(filepath=str(file))
    mesh_name = WEAPONS[name][2] if name in WEAPONS else "Hunter_Fangs" if name == "WolfFang" else name
    source = bpy.data.objects[mesh_name]
    mesh = source.data.copy()
    image = next(n.image for n in mesh.materials[0].node_tree.nodes if n.type == "TEX_IMAGE")
    assert image.packed_file and mesh.uv_layers.active
    data = bytes(image.packed_file.data)
    assert data.startswith(b"\x89PNG")
    (TARGET / "Maps" / (name + ".png")).write_bytes(data)
    if name == "WolfFang":
        isolate_fang(mesh)
    if name in CAMP:
        repair_junctions(mesh)
        rotation, dimensions = CAMP[name]
        mesh.transform(Euler(np.radians(rotation)).to_matrix().to_4x4())
    points = np.array([v.co[:] for v in mesh.vertices])
    if name in CAMP:
        points = (points - points.min(0)) / np.ptp(points, axis=0) - [.5, .5, 0]
        # Flatten only the contact patch of the posts, leaving roof and lid intact.
        z = points[:, 2]
        z[:] = np.interp(z, [0, .055, .19, 1], [0, .002, .19, 1])
        points *= dimensions
    elif name == "WolfFang":
        points -= (points.max(0) + points.min(0)) / 2
        points *= .5 / np.ptp(points[:, 2])
        # Turn the curved profile toward the inventory camera.
        points = points @ np.array(Matrix.Rotation(np.deg2rad(62), 3, "Z")).T
    else:
        size, offset, _ = WEAPONS[name]
        if name in DROPS:
            points = straighten(points, mesh.edges, size, offset)
        else:
            # The authored pivot in SwordAuto and Dagger is the exact grip centre.
            points *= size / np.ptp(points[:, 2])
            points[:, 2] -= offset
    assert len(points) and np.isfinite(points).all()
    mesh.vertices.foreach_set("co", np.ascontiguousarray(points, dtype="f").ravel())
    mesh.update()
    bpy.ops.object.select_all(action="DESELECT")
    obj = bpy.data.objects.new(name + " export", mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.wm.obj_export(filepath=str(TARGET / (name + ".obj")), export_selected_objects=True,
                          export_materials=False, export_triangulated_mesh=True, export_uv=True,
                          export_normals=True, forward_axis="NEGATIVE_Z", up_axis="Y")
    record = dict(name=name, triangles=len(mesh.loop_triangles), bounds=np.round(np.ptp(points, 0), 4).tolist(),
                  texture=list(image.size), source=str(file.relative_to(ROOT).as_posix()))
    if name in WEAPONS:
        record["grip_offset"] = WEAPONS[name][1]
    print("PACKED", record, flush=True)
    return record


def verify_export():
    """Round-trip all OBJ files and verify the Blender rig without touching project files."""
    bpy.ops.wm.open_mainfile(filepath=str(TOOLS / "Source/Wolf.blend"))
    rig, = [o for o in bpy.data.objects if o.type == "ARMATURE"]
    wolf, = [o for o in bpy.data.objects if o.type == "MESH"]
    assert len(rig.data.bones) == 31 and len(wolf.data.loop_triangles) == 12000
    assert {a.name: int(a.frame_range[1] - a.frame_range[0]) for a in bpy.data.actions} == {
        "Attack": 30, "Idle": 80, "Walk": 32}
    assert all(image.packed_file for image in bpy.data.images if image.users and image.source == "FILE")
    print("CHECK Wolf", len(wolf.data.loop_triangles), "tris", len(rig.data.bones), "bones")
    records = json.loads((TOOLS / "models.json").read_text())
    assert {r["name"] for r in records} == set(CAMP) | set(WEAPONS) | DROPS
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for record in records:
        name = record["name"]
        bpy.ops.wm.obj_import(filepath=str(TARGET / (name + ".obj")), forward_axis="NEGATIVE_Z", up_axis="Y")
        obj = bpy.context.object
        mesh = obj.data
        assert len(mesh.loop_triangles) == record["triangles"] and mesh.uv_layers.active, name
        points = np.array([(obj.matrix_world @ v.co)[:] for v in mesh.vertices])
        uv = np.array([loop.uv[:] for loop in mesh.uv_layers.active.data])
        assert np.isfinite(points).all() and np.isfinite(uv).all(), name
        assert abs(np.ptp(points, 0) - np.array(record["bounds"])).max() < 1e-4, name
        assert all(v.normal.length > .995 for v in mesh.vertices), name
        if name in CAMP:
            assert abs(points[:, 2].min()) < .0001, name
        bm = bmesh.new()
        bm.from_mesh(mesh)
        assert all(v.is_manifold for v in bm.verts) and all(e.is_manifold for e in bm.edges), name
        assert min(f.calc_area() for f in bm.faces) > 1e-10, name
        bm.free()
        texture = bpy.data.images.load(str(TARGET / "Maps" / (name + ".png")))
        assert list(texture.size) == record["texture"], name
        print("CHECK", name, len(mesh.loop_triangles), "tris")


selection = sys.argv[sys.argv.index("--") + 1:]
if selection == ["--check"]:
    verify_export()
elif selection:
    for key in selection:
        export(key)
else:
    results = [export(key) for key in [*CAMP, *WEAPONS, "WolfFang"]]
    (TOOLS / "models.json").write_text(json.dumps(results, indent=2) + "\n")

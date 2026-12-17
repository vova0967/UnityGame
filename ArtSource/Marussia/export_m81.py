"""Repack the editable Marussia81.blend with Blender 5, without external libraries.
Run blender -b Marussia81.blend -P export_m81.py -- <output path>
Keep each object's socket property and the neutral pivots of animated parts.
"""

import bpy
import gzip
import json
import struct
import sys
import collections
import numpy as np
from pathlib import Path
from math import radians
from mathutils import Vector as V, Matrix


def R(axis, angle):
    return Matrix.Rotation(angle, 3, axis)


T = 1.25
bpy.context.scene.frame_set(0)  # Retract the headlamps even when saved in the raised pose.
objects = [o for o in bpy.context.scene.objects if o.type == "MESH" and "socket" in o]
styles = json.loads(bpy.context.scene["surface_table"])
src = (
    Path(sys.argv[sys.argv.index("--") + 1])
    if "--" in sys.argv
    else Path(bpy.path.abspath("//Marussia81.m81"))
)
temp = src.with_suffix(".tmp")
stream = temp.open("wb")
out = gzip.GzipFile(filename="", fileobj=stream, mode="wb", mtime=0, compresslevel=6)


def val(fmt, *args):
    out.write(struct.pack("<" + fmt, *args))


def text(s):
    data = s.encode()
    assert len(data) < 128
    val("B", len(data))
    out.write(data)


def engine(v):
    return (v.y, v.z, -v.x)


texs = sorted([im for im in bpy.data.images if im.packed_file], key=lambda im: im.name)
out.write(b"M810")
val("i", len(texs))
for p in texs:
    text(Path(p.name).stem)
    data = p.packed_file.data
    val("i", len(data))
    out.write(data)
val("i", len(styles))
for k, (color, kind, met, sm, tile) in styles.items():
    text(k)
    text(kind)
    val("fff", *[(int(color[i : i + 2], 16) / 255) for i in [0, 2, 4]])
    val("ff", met, sm)
parts = collections.defaultdict(list)
for o in objects:
    id = o["socket"]
    # Static donor castings replace corresponding FBX renderers, not colliders.
    # Leave moving shafts, pistons, dampers and their animation on the original rig.
    motor = {
        "Cylinder block": "engine block",
        "Cylinder head": "valvetrain",
        "Rocker cover": "valvetrainCOVER",
        "Header": "Downpipe",
        "Inlet manifold": "intake",
        "Plenum": "Throttle_body",
        "Sump": "Oil_pan",
    }
    if id == "StockMotor" and o.name in motor:
        id = motor[o.name]
    if id == "StockPlaque":
        id = "valvetrainCOVER"
    if id.startswith("Stock") or o.name.startswith(
        ("Lugs ", "Gear bolts", "Rail nuts Front", "Cluster screws", "Radio screws", "Battery nuts")
    ):
        continue
    if (
        id.startswith(("Tyre", "Rim"))
        and not id.endswith("FR")
        or id.startswith("Rotor")
        and id.endswith(("RR", "RL"))
    ):
        continue
    parts[id].append(o)
val("i", len(parts))
total = 0
for id, objs in parts.items():
    text(id)
    inds = collections.defaultdict(list)
    verts = {}
    for o in objs:
        m = o.data
        m.calc_loop_triangles()
        uv = m.uv_layers.active.data
        coords = [o.matrix_world @ v.co / T for v in m.vertices]
        if id in motor.values():
            # Match the scene's engine-block datum and restore the original 0.82
            # longitudinal scale inside the motor (the body was fit to the axles).
            coords = [
                V((0.813932 + (v.x - 0.7673) * 0.973, v.y, v.z - 0.038)) for v in coords
            ]
        if id.startswith("Needle"):
            ang = [121, 102, -47, 22][int(id[-1])]
            center = o.location / T
            coords = [center + R("X", -radians(ang)) @ (p - center) for p in coords]
        if id == "Руль" or id.startswith("Педаль"):
            center = (
                V((1.844, 0.39, 0.301))
                if id == "Руль"
                else V((1.534, coords[0].y, -0.173))
            )
            coords = [center + R("Y", radians(18)) @ (v - center) for v in coords]
        for tr in m.loop_triangles:
            mat = m.materials[tr.material_index].name
            # The scene glass uses back-face culling. Give the windscreen,
            # hatch and side windows inside faces for the cockpit camera.
            for li in reversed(tr.loops):
                l = m.loops[li]
                no = l.normal.copy()
                if id in motor.values():
                    no.x /= 0.973
                    no.normalize()
                if id == "Руль" or id.startswith("Педаль"):
                    no = R("Y", radians(18)) @ no
                if id.startswith("Needle"):
                    no = R("X", -radians(ang)) @ no
                v = engine(coords[l.vertex_index]) + engine(no) + tuple(uv[li].uv)
                inds[mat].append(verts.setdefault(v, len(verts)))
            if mat == "Glass":
                for li in tr.loops:
                    loop = m.loops[li]
                    v = engine(coords[loop.vertex_index]) + engine(-loop.normal) + tuple(uv[li].uv)
                    inds[mat].append(verts.setdefault(v, len(verts)))
    a = np.array(list(verts), dtype="<f")
    origin = (a[:, :3].max(axis=0) + a[:, :3].min(axis=0)) * 0.5
    if id.startswith(("Needle", "Lid", "light_")) or id in ("Hex", "Cross"):
        origin = engine(objs[0].location / T)
    if id.endswith(("FR", "FL")):
        origin = (
            0.861
            if id == "RimFR" or id == "TyreFR"
            else (0.787 if id.endswith("FR") else -0.787),
            -0.226,
            -0.83,
        )
    a[:, :3] -= origin
    assert np.isfinite(a).all() and (np.linalg.norm(a[:, 3:6], axis=1) > 0.9).all(), id
    val("3fi", *origin, len(verts))
    out.write(a.tobytes())
    val("i", len(inds))
    for mat, ind in inds.items():
        text(mat)
        val("i", len(ind))
        out.write(np.array(ind, dtype="<i").tobytes())
        total += len(ind) // 3
    print("BATCH", id, len(verts), len(inds), *[round(float(x), 3) for x in origin])
out.close()
stream.close()
temp.replace(src)
print("PACK", total, src.stat().st_size)

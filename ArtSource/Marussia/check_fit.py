"""Blender 5, run on Marussia81.blend. Sample the in-game paths in body space."""

from math import radians

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree


scene = bpy.context.scene
scale = 1.25
objects = scene.objects


def hull(obj, transform=None):
    if transform is None:
        transform = obj.matrix_world
    return BVHTree.FromPolygons(
        [transform @ vertex.co for vertex in obj.data.vertices],
        [tuple(face.vertices) for face in obj.data.polygons],
    )


def obstacles(names):
    return {name: hull(objects[name]) for name in names}


def check(obj, transform, against, t):
    moving = hull(obj, transform)
    for name, fixed in against.items():
        if moving.overlap(fixed):
            raise ValueError(f"{obj.name} intersects {name} at {t:.4f}")
    return moving


def ease(x):
    x = max(0, min(1, x))
    return (3 - 2 * x) * x * x


def check_lamp(side):
    body = obstacles(["Nose panel • 005", "Front wing " + side, "Bonnet • 006",
                      "Monocoque • 034", "Air dam • 022"])
    lid = [o for o in objects if o.get("socket") == "Lid" + side]
    optics = [o for o in objects if o.get("socket") == "light_" + side]
    if not lid or not optics:
        raise ValueError("Missing headlamp group " + side)
    for step in range(151):
        t = step / 10
        cover = Matrix.Rotation(1.125 * ease(t / 11), 4, "Y")
        barriers = body.copy()
        for o in lid:
            barriers[o.name] = check(o, Matrix.Translation(o.location) @ cover, body, t)
        slide = ease((t - 7) / 8)
        offset = Vector((-.094 * slide * scale, 0, 0))
        swivel = Matrix.Rotation(.157 * slide, 4, "Y")
        for o in optics:
            check(o, Matrix.Translation(o.location + offset) @ swivel, barriers, t)


def check_window(side, sign):
    glass = objects["Door glazing " + side]
    body = obstacles(["Monocoque • 034"] + [
        name + side for name in ("Door pressing ", "Door trim ", "Door bolster ",
                                 "Belt moulding ", "B pillar ", "Cant rail ", "Quarter glazing ")
    ])
    for step in range(301):
        t = step / 300
        travel = .112 * t + .207 * t * (1 - t) + .02 * min(1, 18 * t) * (1 - t)
        pos = glass.location + Vector((0, sign * travel, -.454 * t)) * scale
        pose = Matrix.Translation(pos) @ Matrix.Rotation(-sign * radians(25) * t, 4, "X")
        check(glass, pose, body, t)


def check_seat():
    body = obstacles(["Monocoque • 034", "Door pressing R", "Door glazing R",
                      "Leather rim", "Three spokes", "Rear seat base", "Headlining",
                      "Windscreen", "Console lid", "Centre console"])
    seat = [o for o in objects if o.get("socket") == "Правое кресло"]
    if not seat:
        raise ValueError("Missing driver's seat")
    for step in range(-12, 11):
        offset = Matrix.Translation((-step * .01 * scale, 0, 0))
        for o in seat:
            check(o, offset @ o.matrix_world, body, step / 100)


original_frame = scene.frame_current
try:
    scene.frame_set(0)
    for side, sign in [("R", 1), ("L", -1)]:
        check_lamp(side)
        check_window(side, sign)
    check_seat()
    print("M81 clearance OK: 2 x 151 headlamp, 2 x 301 window, 23 seat positions.")
finally:
    scene.frame_set(original_frame)

"""Builds the Console Block and exports it.

Usage: blender --background --factory-startup --python build_console.py -- <Art folder> <preview folder>
A table 2.5 x 2.5 m and 1.25 m high, modelled in metres round its middle, then moved to where the game expects the middle:
ten cells wide (0.125) and five cells high (0). Blender -Y is the front (the game's +Z), Blender +Z is up.

The screens are the parts ConsoleTop, ConsoleSideA (front) and ConsoleSideB (back). Their texture runs exactly from edge to
edge: left to right and top to bottom as seen by somebody standing at the front (for the table and side A) or the back (side B).
"""
import os
import sys

ART, PREVIEW = sys.argv[sys.argv.index("--") + 1:][:2]
exec(compile(open(os.path.join(ART, "block_tools.py"), encoding="utf-8").read(), "block_tools.py", "exec"), globals())

SCENE, NAME = "Console Block", "ConsoleBlock250"
SIZE, MIDDLE = 10.0, Vector((0.125, -0.125, 0.0))
W, B, T = 1.25, -0.625, 0.565                      # half width, bottom, table top (the side screens reach 0.625)
TOP, SIDE_A, SIDE_B = "ConsoleTop", "ConsoleSideA", "ConsoleSideB"
for n, c in ((TOP, (0.01, 0.10, 0.16)), (SIDE_A, (0.01, 0.12, 0.17)), (SIDE_B, (0.01, 0.12, 0.17))):
    MATERIALS[n] = (c, 0.0, 0.25, 0.9, 1.0)
SECTIONS.update({TOP: "TerminalTop", SIDE_A: "TerminalFront", SIDE_B: "TerminalRear"})
SX, SY = 1.10, 0.80                               # half size of the table's screen
SLAB_X, SLAB_Y, SLAB_Z = 1.24, 0.85, 0.30          # the table top's half sizes and underside
# a side screen's housing leans back 45 degrees: (distance from the middle, height) of its lower and upper edge
LOW, HIGH, PW = (1.235, 0.222), (0.845, 0.612), 1.20
HOUSING = [(0.845, -0.10), (1.235, 0.15), LOW, HIGH]
SW, S0, S1 = 0.80, 0.06, 0.94                      # the screen on it: half width, from and to along the slope


def slope(t, out=0.0):
    """A point on the leaning panel: t from the lower to the upper edge, out along its normal."""
    dy, dz = HIGH[0] - LOW[0], HIGH[1] - LOW[1]
    n = math.hypot(dy, dz)
    return LOW[0] + dy * t + dz / n * out, LOW[1] + dz * t - dy / n * out


def prism(p, outline, x0, x1, mat):
    """A solid from an outline of (distance, height) points, along X, on both sides of the table."""
    for s in (-1, 1):
        a, b = ([p.bm.verts.new((x, s * y, z)) for y, z in outline] for x in (x0, x1))
        n = len(outline)
        faces = [p.bm.faces.new(a), p.bm.faces.new(b[::-1])] + [p.bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k])) for k in range(n)]
        p._finish(faces, mat)


def on_slope(p, x0, x1, t0, t1, o0, o1, mat):
    prism(p, [slope(t0, o0), slope(t1, o0), slope(t1, o1), slope(t0, o1)], x0, x1, mat)


def quad(p, points, normal, mat):
    f = p.bm.faces.new([p.bm.verts.new(v) for v in points])
    f.normal_update()
    if f.normal.dot(Vector(normal)) < 0:
        f.normal_flip()
    p._finish([f], mat)


def screens(p):
    z = T - 0.018
    quad(p, [(-SX, -SY, z), (SX, -SY, z), (SX, SY, z), (-SX, SY, z)], (0, 0, 1), TOP)
    for s, mat in ((-1, SIDE_A), (1, SIDE_B)):
        (y0, z0), (y1, z1) = slope(S0, 0.004), slope(S1, 0.004)
        quad(p, [(-SW, s * y0, z0), (SW, s * y0, z0), (SW, s * y1, z1), (-SW, s * y1, z1)], (0, s, 0.2), mat)


def table(detail):
    p, bev = Part(), (lambda x: x if detail else 0.0)
    seg = 2 if detail else 1
    p.box((-1.20, -1.20, B), (1.20, 1.20, B + 0.10), PAINT, bevel=bev(0.025), segments=seg)       # plinth
    p.box((-1.02, -0.92, B + 0.08), (1.02, 0.92, SLAB_Z + 0.02), DARK)                            # body
    prism(p, HOUSING, -PW, PW, PAINT)   # screen housings
    p.box((-SLAB_X, -SLAB_Y, SLAB_Z), (SLAB_X, SLAB_Y, T - 0.03), PAINT, bevel=bev(0.030), segments=seg)     # table top
    # the rim round the table's screen
    r = 0.04
    for s in (-1, 1):
        a, b = sorted((s * SX, s * (SX + r)))
        p.box((a, -SY - r, T - 0.05), (b, SY + r, T), METAL, bevel=bev(0.008))
        a, b = sorted((s * SY, s * (SY + r)))
        p.box((-SX, a, T - 0.05), (SX, b, T), METAL, bevel=bev(0.008))
    # corner posts
    for sx in (-1, 1):
        for sy in (-1, 1):
            (x0, x1), (y0, y1) = sorted((sx * 0.94, sx * 1.16)), sorted((sy * 0.84, sy * 1.06))
            p.box((x0, y0, B + 0.08), (x1, y1, 0.20), PAINT, bevel=bev(0.03), segments=seg)
    # rims round the side screens
    f = 0.03
    on_slope(p, -SW - f, -SW, S0 - 0.045, S1 + 0.045, -0.005, 0.016, METAL)
    on_slope(p, SW, SW + f, S0 - 0.045, S1 + 0.045, -0.005, 0.016, METAL)
    on_slope(p, -SW, SW, S0 - 0.045, S0, -0.005, 0.016, METAL)
    on_slope(p, -SW, SW, S1, S1 + 0.045, -0.005, 0.016, METAL)
    # a panel below each side screen
    for s in (-1, 1):
        a, b = sorted((s * 0.90, s * 0.95))
        p.box((-0.80, a, -0.44), (0.80, b, -0.10), PAINT, bevel=bev(0.012))
        a, b = sorted((s * 0.945, s * 0.965))
        for z in (-0.36, -0.27, -0.18):
            p.box((-0.70, a, z - 0.015), (0.70, b, z + 0.015), METAL)
    # light under the table's edge, on the two sides without screens
    for s in (-1, 1):
        a, b = sorted((s * 1.02, s * 1.045))
        p.box((a, -0.80, SLAB_Z - 0.075), (b, 0.80, SLAB_Z - 0.045), WHITE)
        # a panel with cooling ribs below it
        a, b = sorted((s * 1.01, s * 1.05))
        p.box((a, -0.78, -0.44), (b, 0.78, 0.18), PAINT, bevel=bev(0.012))
        count = 9 if detail else 4
        for k in range(count):
            y = -0.62 + 1.24 * k / (count - 1)
            a, b = sorted((s * 1.045, s * 1.075))
            p.box((a, y - 0.030, -0.36), (b, y + 0.030, 0.10), METAL, bevel=bev(0.008))
        # recessed grip line in the slab
        a, b = sorted((s * (SLAB_X - 0.01), s * (SLAB_X + 0.004)))
        p.box((a, -0.78, 0.395), (b, 0.78, 0.445), DARK)
    if detail:
        for sx in (-1, 1):      # keys and a dial beside each side screen, bolts on the plinth
            for k in range(5):
                x = sx * 0.876
                on_slope(p, x - 0.020, x + 0.020, 0.16 + k * 0.13, 0.22 + k * 0.13, -0.004, 0.012, GREEN if k == 4 else METAL)
            for sy in (-1, 1):
                p.box((sx * 1.10 - 0.03, sy * 1.12 - 0.03, B + 0.09), (sx * 1.10 + 0.03, sy * 1.12 + 0.03, B + 0.115), METAL, bevel=0.008)
    return p.mesh("table", True)


def glass():
    p = Part()
    screens(p)
    return p.mesh("screens")


def shell(scene, detail):
    return table(detail)


def fittings(detail):
    return glass()


def far_model():
    p = Part()
    p.box((-1.20, -1.20, B), (1.20, 1.20, B + 0.10), PAINT)
    p.box((-1.05, -0.95, B + 0.08), (1.05, 0.95, SLAB_Z + 0.02), PAINT)
    prism(p, HOUSING, -PW, PW, PAINT)
    p.box((-SLAB_X, -SLAB_Y, SLAB_Z), (SLAB_X, SLAB_Y, T - 0.025), PAINT)
    return [p.mesh("far", True), glass()]


def scaffold():
    p, w = Part(), 0.03
    x, z0, z1 = 1.17, B + w, 0.19
    for s in (-1, 1):
        for t in (-1, 1):
            p.box((s * x - w, t * x - w, z0 - w), (s * x + w, t * x + w, z1 + w), METAL)
        for z in (z0, z1):
            p.box((-x, s * x - w, z - w), (x, s * x + w, z + w), METAL)
            p.box((s * x - w, -x, z - w), (s * x + w, x, z + w), METAL)
        p.box((s * 0.4 - w, -x, z1 - w), (s * 0.4 + w, x, z1 + w), METAL)
    return p.mesh("scaffold")


small_join, small_deformed = join, deformed


def join(name, meshes):
    me = small_join(name, [m for x in meshes for m in (x if isinstance(x, list) else [x])])
    # the screens: one picture from edge to edge
    uv = me.uv_layers[0].data
    (y0, z0), (y1, z1) = slope(S0, 0.004), slope(S1, 0.004)
    for f in me.polygons:
        mat = me.materials[f.material_index].name
        for l in f.loop_indices:
            c = me.vertices[me.loops[l].vertex_index].co
            if mat == TOP:
                uv[l].uv = ((c.x + SX) / (2 * SX), (c.y + SY) / (2 * SY))
            elif mat in (SIDE_A, SIDE_B):
                u = (c.x + SW) / (2 * SW)
                uv[l].uv = (u if mat == SIDE_A else 1 - u, (c.z - z0) / (z1 - z0))
    for v in me.vertices:
        v.co = v.co + MIDDLE
    me.update()
    return me


def deformed(source, name):
    """The denting works on a small cube round the origin, so go there and back."""
    small = source.data.copy()
    for v in small.vertices:
        v.co = (v.co - MIDDLE) / SIZE
    holder = bpy.data.objects.new("small", small)
    me = small_deformed(holder, name)
    bpy.data.objects.remove(holder)
    bpy.data.meshes.remove(small)
    for v in me.vertices:
        v.co = v.co * SIZE + MIDDLE
        v.co.z = max(B, min(0.625, v.co.z))
    me.update()
    return me


print("TRIANGLES", build())
scene = bpy.data.scenes[SCENE]
for ob in scene.objects:
    if ob.type in ("CAMERA", "LIGHT"):
        ob.location = ob.location * SIZE + MIDDLE
        if ob.type == "LIGHT":
            ob.data.energy *= SIZE ** 2
            ob.data.size *= SIZE
bpy.context.view_layer.update()
for o in scene.objects:
    if o.type == "MESH":
        cs = [o.matrix_world @ v.co for v in o.data.vertices]
        print("BOUNDS", o.name, [round(min(c[i] for c in cs), 4) for i in range(3)], [round(max(c[i] for c in cs), 4) for i in range(3)])
print("FILES", len(export(os.path.join(ART, "fbx"))))
icon(os.path.join(PREVIEW, NAME + "_icon.png"))
img = bpy.data.images.load(os.path.join(PREVIEW, NAME + "_icon.png"))
w, h = img.size
px = list(img.pixels)
rows = [px[y * w * 4:(y + 1) * w * 4] for y in range(h)][::-1]  # Blender counts rows from the bottom
open(os.path.join(PREVIEW, NAME + ".raw"), "wb").write(bytes(max(0, min(255, round(v * 255))) for r in rows for v in r))
icon(os.path.join(PREVIEW, NAME + "_preview.png"), 900)
bpy.data.images.remove(img)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, NAME + ".blend"))

# Pongal Village Rush — Tamil village festival props (own work, BANIANTREEE).
# Run headless:  Blender -b --factory-startup -P Blender/build_village.py
# Output: Assets/Art/Textures/PV_Palette.png, PV_Kolam*.png, Assets/Art/Environments/Village/*.fbx, Assets/Art/Props/Village/*.fbx
# Style: flat-colour low poly on one 5x5 palette atlas (warm cartoon village on Thai Pongal morning), one material per model.
# Axes: Blender Z up, models face -Y ("front"); origins at the base centre.
import bpy, os, math, random
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TEX = os.path.join(ROOT, "Assets/Art/Textures")
ENV = os.path.join(ROOT, "Assets/Art/Environments/Village")
PROPS = os.path.join(ROOT, "Assets/Art/Props/Village")

PALETTE = [
    "F7F4EC", "F1E2C4", "E2A84B", "C8643B", "D93A2F", "8E2430", "F5C02A", "F28C1A",
    "4FA34A", "2E7D3A", "D8B26A", "A8683A", "6A3F22", "2F7FD8", "E8559A", "8E8A86",
    "7E4BC9", "B9B2A6", "3A3232", "5CC8E0", "D9A520", "8A5A36", "F49AC1", "9BC15A", "1FA39A",
]
(WHITE, CREAM, OCHRE, TERRA, RED, MAROON, TURMERIC, MARIGOLD, LEAF, DGREEN, THATCH, WOOD, DWOOD, BLUE, PINK, GREY,
 PURPLE, STONE, DARK, AQUA, GOLD, MUD, LOTUS, CANE, TEAL) = range(25)
GRID = 5
report = {}


def make_palette():
    size = 160
    img = bpy.data.images.new("PV_Palette", size, size, alpha=False)
    px = np.zeros((size, size, 4), dtype=np.float32); px[..., 3] = 1
    cell = size // GRID
    for i, hexc in enumerate(PALETTE):
        r, g, b = (int(hexc[k:k + 2], 16) / 255 for k in (0, 2, 4))
        cx, cy = i % GRID, i // GRID
        y0 = size - (cy + 1) * cell
        px[y0:y0 + cell, cx * cell:(cx + 1) * cell, :3] = (r, g, b)
    img.pixels = px.ravel().tolist()
    img.filepath_raw = os.path.join(TEX, "PV_Palette.png"); img.file_format = "PNG"; img.save()
    return img


def save_rgba(name, arr):
    h, w, _ = arr.shape
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels = np.flipud(arr).astype(np.float32).ravel().tolist()
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save()


def kolam_textures():
    """Pulli kolam: a dot grid with white rice-flour loops round the dots (two designs) and a coloured one (filled petals)."""
    n = 512
    y, x = np.mgrid[0:n, 0:n] / n * 2 - 1
    def line(d, w=0.018): return np.clip(1 - np.abs(d) / w, 0, 1)
    for idx in range(3):
        a = np.zeros((n, n), dtype=np.float32); col = np.zeros((n, n, 3), dtype=np.float32) + 1
        k = 5 if idx != 1 else 4
        step = 1.6 / k
        dots = []
        for i in range(k):
            for j in range(k):
                cx, cy = -0.8 + step * (i + 0.5), -0.8 + step * (j + 0.5)
                if abs(cx) + abs(cy) > 0.95: continue          # diamond outline, as kolam are usually drawn
                dots.append((cx, cy))
        for cx, cy in dots:
            r = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
            a = np.maximum(a, np.clip(1 - r / 0.02, 0, 1))                        # the dot
            if idx == 0:
                a = np.maximum(a, line(r - step * 0.42))                           # loop round each dot
            else:
                u, v = (x - cx) / step, (y - cy) / step                             # petal loops (rotated square curves)
                d = np.abs(np.abs(u) ** 1.5 + np.abs(v) ** 1.5 - 0.22)
                a = np.maximum(a, line(d, 0.03) * (np.abs(u) < 0.6) * (np.abs(v) < 0.6))
        # weaving diagonals between the dots, clipped to the diamond
        dd = np.abs(x) + np.abs(y)
        weave = np.maximum(line(np.sin((x + y) / step * math.pi) * step * 0.18, 0.012), line(np.sin((x - y) / step * math.pi) * step * 0.18, 0.012))
        a = np.maximum(a, weave * (dd < 0.92))
        a = np.maximum(a, line(dd - 0.97, 0.015))                                  # outer border
        if idx == 2:  # coloured kolam: fill between the lines (red, yellow, green, pink rings)
            ring = (dd * 4).astype(int) % 4
            cols = np.array([[0.85, 0.23, 0.18], [0.96, 0.75, 0.16], [0.31, 0.64, 0.29], [0.91, 0.33, 0.6]])
            fill = (dd < 0.97) & (a < 0.5)
            col[fill] = cols[ring[fill]]
            a = np.where(fill, 0.95, a)
        rgba = np.dstack([col, a])
        save_rgba(f"PV_Kolam{idx}", rgba)


def cell_uv(i):
    cx, cy = i % GRID, i // GRID
    return ((cx + 0.5) / GRID, 1.0 - (cy + 0.5) / GRID)


def material(img):
    m = bpy.data.materials.new("PV_Palette"); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    return m


def colour(o, idx):
    me = o.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data
    for p in me.polygons:
        c = idx(p) if callable(idx) else idx
        u, v = cell_uv(c)
        for li in p.loop_indices: uv[li].uv = (u, v)
    return o


def prim(kind, idx, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1), bevel=0.0, **kw):
    ops = {"cube": bpy.ops.mesh.primitive_cube_add, "cyl": bpy.ops.mesh.primitive_cylinder_add,
           "sphere": bpy.ops.mesh.primitive_uv_sphere_add, "ico": bpy.ops.mesh.primitive_ico_sphere_add,
           "cone": bpy.ops.mesh.primitive_cone_add, "torus": bpy.ops.mesh.primitive_torus_add}
    ops[kind](location=loc, rotation=rot, **kw)
    o = bpy.context.active_object; o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if bevel > 0:
        mod = o.modifiers.new("b", "BEVEL"); mod.width = bevel; mod.segments = 2; mod.limit_method = "ANGLE"
        bpy.ops.object.modifier_apply(modifier=mod.name)
    colour(o, idx)
    return o


def box(idx, x0, y0, z0, x1, y1, z1, bevel=0.0):
    return prim("cube", idx, loc=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), scale=((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2), bevel=bevel)


def rod(idx, a, b, r, verts=6):
    """Cylinder from point a to point b."""
    a, b = np.array(a, float), np.array(b, float); d = b - a; L = float(np.linalg.norm(d))
    o = prim("cyl", idx, loc=tuple((a + b) / 2), vertices=verts, radius=r, depth=L)
    z = np.array([0, 0, 1.0]); v = d / L
    axis = np.cross(z, v); s = np.linalg.norm(axis); c = float(np.dot(z, v))
    if s > 1e-6:
        o.rotation_mode = "AXIS_ANGLE"; o.rotation_axis_angle = (math.atan2(s, c), *(axis / s))
        bpy.context.view_layer.objects.active = o; o.select_set(True)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return o


def gable(idx, x, y0, y1, z0, z1, t=0.08):
    """Thin triangular wall in the YZ plane at x (base y0..y1 at z0, apex at z1)."""
    ym = (y0 + y1) / 2
    v = [(x - t, y0, z0), (x - t, y1, z0), (x - t, ym, z1), (x + t, y0, z0), (x + t, y1, z0), (x + t, ym, z1)]
    f = [(0, 2, 1), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)]
    me = bpy.data.meshes.new("gable"); me.from_pydata(v, [], f); me.update()
    o = bpy.data.objects.new("gable", me); bpy.context.collection.objects.link(o)
    return colour(o, idx)


def join(parts, name, M):
    for p in parts:
        p.data.materials.clear(); p.data.materials.append(M)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; o.data.name = name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.shade_flat()
    return o


def export(folder, name, o):
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(folder, name + ".fbx"), use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
        path_mode="STRIP", embed_textures=False, add_leaf_bones=False)
    report[name] = sum(len(p.vertices) - 2 for p in o.data.polygons)


def build(folder, name, fn):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    M = material(make_palette())
    export(folder, name, join(fn(), name, M))


# ------------------------------------------------------------------ racing cart (fictional; no animals) — 2.3 m long, faces -Y
def cart(body, trim):
    def fn():
        P = [box(DWOOD, -0.55, -0.95, 0.28, 0.55, 0.95, 0.38)]                                   # chassis plank
        P.append(box(body, -0.62, -0.85, 0.38, 0.62, 0.75, 0.68, bevel=0.04))                   # painted tub
        P.append(prim("cube", body, loc=(0, -1.05, 0.5), rot=(math.radians(-25), 0, 0), scale=(0.5, 0.28, 0.14), bevel=0.04))  # sloped nose
        for z in (0.45, 0.6):                                                                    # painted border stripes
            P.append(box(trim, -0.63, -0.86, z, 0.63, 0.76, z + 0.05))
        P.append(box(WOOD, -0.42, 0.05, 0.68, 0.42, 0.55, 0.74))                                 # seat
        P.append(box(WOOD, -0.42, 0.5, 0.68, 0.42, 0.58, 1.05, bevel=0.02))                      # seat back
        P.append(rod(DARK, (0, -0.55, 0.68), (0, -0.25, 1.0), 0.035))                             # steering column
        P.append(prim("torus", DARK, loc=(0, -0.24, 1.0), rot=(math.radians(60), 0, 0), major_radius=0.18, minor_radius=0.03, major_segments=12, minor_segments=4))
        for x in (-0.66, 0.66):                                                                  # axles
            pass
        P.append(rod(DWOOD, (-0.72, -0.62, 0.3), (0.72, -0.62, 0.3), 0.04))
        P.append(rod(DWOOD, (-0.72, 0.62, 0.3), (0.72, 0.62, 0.3), 0.04))
        # marigold garland across the nose and a little flag
        for k in range(9):
            t = k / 8; x = -0.55 + 1.1 * t
            P.append(prim("ico", MARIGOLD if k % 2 else TURMERIC, loc=(x, -1.24 + 0.1 * math.sin(t * math.pi), 0.62 - 0.08 * math.sin(t * math.pi)), subdivisions=1, radius=0.06))
        P.append(rod(WOOD, (0.5, 0.7, 0.68), (0.5, 0.7, 1.75), 0.025))
        P.append(prim("cone", trim, loc=(0.5, 0.88, 1.6), rot=(math.pi / 2, 0, 0), vertices=3, radius1=0.16, radius2=0, depth=0.36))
        # a stalk of sugarcane tied at the back
        P.append(rod(CANE, (-0.5, 0.72, 0.5), (-0.5, 0.75, 1.9), 0.035))
        for k in range(3):
            a = k * 2.1
            P.append(prim("cone", LEAF, loc=(-0.5 + 0.18 * math.cos(a), 0.75 + 0.18 * math.sin(a), 1.95), rot=(0.9 * math.sin(a), -0.9 * math.cos(a), 0), vertices=4, radius1=0.06, radius2=0, depth=0.55))
        return P
    return fn


def cart_wheel():
    """Wooden spoked wheel, axis along X, radius 0.3 (Unity spins it)."""
    P = [prim("torus", DWOOD, rot=(0, math.pi / 2, 0), major_radius=0.27, minor_radius=0.05, major_segments=14, minor_segments=4),
         prim("cyl", WOOD, rot=(0, math.pi / 2, 0), vertices=8, radius=0.07, depth=0.14)]
    for k in range(6):
        a = k / 6 * math.pi
        P.append(rod(WOOD, (0, math.cos(a) * 0.26, math.sin(a) * 0.26), (0, -math.cos(a) * 0.26, -math.sin(a) * 0.26), 0.025, 4))
    return P


# ------------------------------------------------------------------ decorated bullock cart (Mattu Pongal) — traffic, ~5 m, faces -Y
def bullock(x):
    P = [prim("cube", WHITE, loc=(x, 0, 0.95), scale=(0.32, 0.8, 0.32), bevel=0.12),                    # body
         prim("sphere", WHITE, loc=(x, 0.15, 1.28), segments=8, ring_count=5, radius=0.24),               # hump
         prim("cube", WHITE, loc=(x, -0.98, 1.05), scale=(0.18, 0.28, 0.2), bevel=0.06),                  # head
         prim("cube", CREAM, loc=(x, -1.22, 0.98), scale=(0.13, 0.08, 0.11), bevel=0.04)]                 # muzzle
    for side in (-1, 1):
        P.append(rod(RED if side < 0 else BLUE, (x + side * 0.12, -0.92, 1.22), (x + side * 0.3, -0.85, 1.6), 0.045))     # painted horns
        P.append(prim("sphere", GOLD, loc=(x + side * 0.3, -0.85, 1.62), segments=6, ring_count=4, radius=0.05))       # brass horn caps
        P.append(prim("sphere", DARK, loc=(x + side * 0.18, -1.12, 1.12), segments=6, ring_count=4, radius=0.03))
        for y in (-0.55, 0.55):
            P.append(rod(WHITE, (x + side * 0.18, y, 0.75), (x + side * 0.18, y, 0.0), 0.07))                          # legs
            P.append(box(DARK, x + side * 0.18 - 0.07, y - 0.07, 0, x + side * 0.18 + 0.07, y + 0.07, 0.08))          # hooves
    for k in range(8):                                                                                                 # marigold garland
        a = k / 8 * 2 * math.pi
        P.append(prim("ico", MARIGOLD if k % 2 else RED, loc=(x + 0.22 * math.cos(a), -0.72 + 0.1 * math.sin(a), 0.92 + 0.2 * math.sin(a) * 0), subdivisions=1, radius=0.06))
    P.append(prim("sphere", GOLD, loc=(x, -0.8, 0.72), segments=6, ring_count=4, radius=0.07))                     # bell
    P.append(box(PURPLE, x - 0.33, -0.5, 1.05, x + 0.33, 0.5, 1.12))                                                 # cloth on the back
    P.append(box(GOLD, x - 0.34, -0.5, 1.0, x + 0.34, -0.45, 1.12))
    return P

def bullock_cart():
    P = bullock(-0.45) + bullock(0.45)
    P.append(rod(WOOD, (-0.9, -0.55, 1.35), (0.9, -0.55, 1.35), 0.05))                    # yoke
    P.append(rod(WOOD, (0, -0.5, 1.3), (0, 1.5, 1.0), 0.06))                              # pole
    P.append(box(WOOD, -0.8, 1.4, 0.8, 0.8, 3.3, 0.9))                                    # cart bed
    for x in (-0.8, 0.8): P.append(box(DWOOD, x - 0.04, 1.4, 0.9, x + 0.04, 3.3, 1.3))
    for y in (1.6, 2.35, 3.1):                                                            # arched canopy ribs
        for x0, x1 in ((-0.8, 0), (0, 0.8)):
            P.append(rod(THATCH, (x0, y, 1.3 + (0 if x0 < 0 else 0.5)), (x1, y, 1.8 if x0 < 0 else 1.3), 0.04, 4))
    P.append(prim("cube", THATCH, loc=(0, 2.35, 1.85), scale=(0.85, 0.85, 0.08), bevel=0.05))
    for x in (-0.95, 0.95):                                                               # big wheels
        P.append(prim("torus", DWOOD, loc=(x, 2.35, 0.65), rot=(0, math.pi / 2, 0), major_radius=0.6, minor_radius=0.07, major_segments=16, minor_segments=4))
        for k in range(4):
            a = k / 4 * math.pi
            P.append(rod(WOOD, (x, 2.35 + math.cos(a) * 0.58, 0.65 + math.sin(a) * 0.58), (x, 2.35 - math.cos(a) * 0.58, 0.65 - math.sin(a) * 0.58), 0.035, 4))
    P.append(box(MARIGOLD, -0.6, 1.5, 0.9, 0.6, 2.0, 1.3))                                 # load: marigolds and sugarcane
    for k in range(5):
        P.append(rod(CANE, (-0.5 + k * 0.25, 2.2, 0.95), (-0.5 + k * 0.25, 3.25, 1.05), 0.04))
    return P


# ------------------------------------------------------------------ village buildings — front (door, verandah) faces -Y
def house_thatch(wall):
    def fn():
        P = [box(STONE, -2.6, -2.3, 0, 2.6, 2.0, 0.35)]                                     # raised plinth
        P.append(box(wall, -2.3, -1.2, 0.35, 2.3, 1.8, 2.5))                                # walls
        for k in range(12):                                                                 # red-white stripes on the base (kaavi)
            x = -2.3 + k * 4.6 / 12
            P.append(box(RED if k % 2 == 0 else WHITE, x, -1.22, 0.35, x + 4.6 / 12, -1.19, 0.75))
        P.append(box(MAROON, -0.45, -1.23, 0.35, 0.45, -1.19, 1.95))                         # door
        P.append(box(TURMERIC, -0.55, -1.25, 1.95, 0.55, -1.19, 2.05))
        for x in (-1.5, 1.5):                                                               # windows with wooden bars
            P.append(box(DARK, x - 0.35, -1.23, 1.1, x + 0.35, -1.19, 1.7))
            for k in range(3): P.append(box(WOOD, x - 0.25 + k * 0.25 - 0.02, -1.25, 1.1, x - 0.25 + k * 0.25 + 0.02, -1.2, 1.7))
        P.append(box(CREAM, -2.3, -2.3, 0.35, 2.3, -1.2, 0.75))                             # thinnai (raised verandah seats)
        for x in (-2.1, 2.1, -0.75, 0.75):
            P.append(rod(WOOD, (x, -2.15, 0.75), (x, -2.15, 2.25), 0.08))                    # verandah posts
        # hipped thatch roof with a deep overhang
        roof = prim("cone", THATCH, loc=(0, -0.15, 3.35), rot=(0, 0, math.pi / 4), vertices=4, radius1=3.9, radius2=0.5, depth=1.9)
        roof.scale = (1.0, 0.9, 1.0); bpy.ops.object.transform_apply(scale=True)
        colour(roof, lambda p: THATCH if int(p.center.z * 3) % 2 else OCHRE)
        P.append(roof)
        # mango-leaf thoranam over the door
        for k in range(9):
            x = -0.8 + k * 0.2
            P.append(prim("cone", LEAF if k % 2 else DGREEN, loc=(x, -1.27, 2.05), rot=(math.pi, 0, 0), vertices=3, radius1=0.08, radius2=0, depth=0.28))
        return P
    return fn


def house_tiled(wall, roofc):
    def fn():
        P = [box(STONE, -3.0, -2.6, 0, 3.0, 2.2, 0.4)]
        P.append(box(wall, -2.7, -1.2, 0.4, 2.7, 2.0, 2.9))
        for k in range(14):
            x = -2.7 + k * 5.4 / 14
            P.append(box(RED if k % 2 == 0 else WHITE, x, -1.22, 0.4, x + 5.4 / 14, -1.19, 0.8))
        P.append(box(DWOOD, -0.55, -1.23, 0.4, 0.55, -1.19, 2.2))
        P.append(box(GOLD, -0.65, -1.25, 2.2, 0.65, -1.19, 2.32))
        for x in (-1.8, 1.8):
            P.append(box(BLUE, x - 0.4, -1.23, 1.2, x + 0.4, -1.19, 1.9))
            P.append(box(WOOD, x - 0.03, -1.25, 1.2, x + 0.03, -1.2, 1.9))
        P.append(box(CREAM, -2.7, -2.6, 0.4, 2.7, -1.2, 0.85))
        for x in (-2.5, -0.9, 0.9, 2.5):
            P.append(rod(WHITE, (x, -2.45, 0.85), (x, -2.45, 2.75), 0.09, 8))
        # Mangalore-tile gable roof: two slopes with tile ridges
        for side in (-1, 1):
            r = prim("cube", roofc, loc=(0, -0.3 + side * 1.35, 3.55), rot=(side * math.radians(28), 0, 0), scale=(3.2, 1.6, 0.07))
            P.append(r)
            for k in range(8):
                P.append(prim("cube", MAROON, loc=(-2.8 + k * 0.8, -0.3 + side * 1.35, 3.6), rot=(side * math.radians(28), 0, 0), scale=(0.04, 1.6, 0.06)))
        P.append(rod(MAROON, (-3.2, -0.3, 4.3), (3.2, -0.3, 4.3), 0.09))
        for side in (-1, 1):  # gable ends: a wall triangle under each end of the roof
            P.append(gable(wall, side * 2.68, -0.3 - 1.35 - 0.1, -0.3 + 1.35 + 0.1, 2.9, 4.25))
        for k in range(11):
            x = -1.0 + k * 0.2
            P.append(prim("cone", LEAF if k % 2 else DGREEN, loc=(x, -1.27, 2.3), rot=(math.pi, 0, 0), vertices=3, radius1=0.08, radius2=0, depth=0.28))
        return P
    return fn


def thoranam(P, x0, x1, z, y=0.0, depth=0.35):
    """Mango-leaf garland string between x0..x1 at height z."""
    n = max(4, int((x1 - x0) / 0.22))
    for k in range(n + 1):
        x = x0 + (x1 - x0) * k / n
        P.append(prim("cone", LEAF if k % 2 else DGREEN, loc=(x, y, z - depth / 2), rot=(math.pi, 0, 0), vertices=3, radius1=0.1, radius2=0, depth=depth))
    P.append(rod(DWOOD, (x0, y, z), (x1, y, z), 0.015, 4))


def banana_post(x, h):
    """Banana plant tied at each side of an entrance (a festival custom)."""
    P = [rod(CANE, (x, 0, 0), (x, 0, h), 0.16, 8)]
    for k in range(6):
        a = k / 6 * 2 * math.pi
        leaf = prim("cube", LEAF if k % 2 else DGREEN, loc=(x + math.cos(a) * 0.55, math.sin(a) * 0.55, h + 0.25), rot=(0, 0, a), scale=(0.6, 0.16, 0.02))
        leaf.rotation_euler = (0, -0.5, 0); bpy.ops.object.transform_apply(rotation=True)
        P.append(leaf)
    P.append(prim("cone", MAROON, loc=(x + 0.25, 0, h - 0.4), rot=(math.pi, 0, 0), vertices=6, radius1=0.12, radius2=0.02, depth=0.4))  # banana flower
    return P


def checkpoint_arch():
    """Thoranam arch spanning the 9 m road: banana-plant posts, painted beam, mango leaves and marigold strings."""
    W = 5.2
    P = []
    for x in (-W, W):
        P += banana_post(x, 4.2)
        P.append(box(TURMERIC, x - 0.25, -0.25, 0, x + 0.25, 0.25, 0.6))
    P.append(box(MAROON, -W - 0.3, -0.12, 4.15, W + 0.3, 0.12, 4.55, bevel=0.03))
    P.append(box(GOLD, -W - 0.3, -0.13, 4.25, W + 0.3, -0.12, 4.32))
    thoranam(P, -W, W, 4.15, -0.15, 0.4)
    for k in range(7):  # hanging marigold strings
        x = -W + 0.6 + k * (2 * W - 1.2) / 6
        for j in range(5):
            P.append(prim("ico", MARIGOLD if j % 2 else TURMERIC, loc=(x, 0.0, 4.1 - j * 0.13), subdivisions=1, radius=0.06))
    return P


def entrance_arch():
    """Festival entrance (start/finish): two painted pillars, a curved top board, banners, thoranam, banana plants."""
    W = 6.0
    P = []
    for x in (-W, W):
        P.append(box(RED, x - 0.45, -0.45, 0, x + 0.45, 0.45, 5.5, bevel=0.05))
        for z in (1.0, 2.5, 4.0): P.append(box(GOLD, x - 0.47, -0.47, z, x + 0.47, 0.47, z + 0.15))
        P.append(prim("cone", GOLD, loc=(x, 0, 5.9), vertices=8, radius1=0.5, radius2=0.05, depth=0.8))
        P += banana_post(x + (0.9 if x > 0 else -0.9), 3.5)
    top = prim("cylinder" if False else "cyl", TURMERIC, loc=(0, 0, 4.2), rot=(math.pi / 2, 0, 0), vertices=32, radius=W + 0.1, depth=0.4)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="DESELECT"); bpy.ops.object.mode_set(mode="OBJECT")
    for v in top.data.vertices: v.select = v.co.z < 1.0 - 0.0 - 0.0 or abs(v.co.x) > W
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.delete(type="VERT"); bpy.ops.object.mode_set(mode="OBJECT")
    top.scale = (1, 1, 0.3); bpy.ops.object.transform_apply(scale=True)
    colour(top, TURMERIC); P.append(top)
    P.append(box(MAROON, -W, -0.25, 4.7, W, 0.25, 5.4, bevel=0.04))                     # name board (blank: no text in-world)
    P.append(box(GOLD, -W + 0.2, -0.27, 4.8, W - 0.2, -0.25, 5.3))
    for k in range(5):  # sugarcane, pots and sun symbols painted on the board
        x = -W + 1.2 + k * (2 * W - 2.4) / 4
        P.append(prim("sphere", [TERRA, RED, TERRA, RED, TERRA][k], loc=(x, -0.32, 5.05), segments=8, ring_count=5, radius=0.18, scale=(1, 0.3, 1)))
    thoranam(P, -W, W, 4.7, -0.3, 0.45)
    for x in (-W + 1, W - 1):                                                            # cloth banners
        P.append(box(PURPLE if x < 0 else TEAL, x - 0.35, -0.3, 2.6, x + 0.35, -0.26, 4.6))
        P.append(box(GOLD, x - 0.35, -0.31, 2.6, x + 0.35, -0.29, 2.75))
    return P


def stage():
    """Village festival stage (pandal): platform, pillars, striped canopy, backdrop, kolam front."""
    P = [box(STONE, -5, -3, 0, 5, 3, 0.9), box(RED, -5.05, -3.05, 0.75, 5.05, 3.05, 0.9)]
    for k in range(4):  # steps at the front
        P.append(box(STONE, -1.5, -3 - 0.35 * (k + 1), 0, 1.5, -3 - 0.35 * k, 0.9 - 0.22 * (k + 1)))
    for x in (-4.7, -1.6, 1.6, 4.7):
        for y in (-2.7, 2.7):
            P.append(rod(WOOD, (x, y, 0.9), (x, y, 4.2), 0.12, 8))
            P.append(prim("cone", GOLD, loc=(x, y, 0.95), vertices=8, radius1=0.2, radius2=0.12, depth=0.1))
    can = prim("cone", WHITE, loc=(0, 0, 4.9), rot=(0, 0, math.pi / 4), vertices=4, radius1=7.3, radius2=0.3, depth=1.5)
    can.scale = (1.0, 0.62, 1.0); bpy.ops.object.transform_apply(scale=True)
    colour(can, lambda p: RED if int((math.atan2(p.center.y, p.center.x) + 4) * 3) % 2 else TURMERIC)
    P.append(can)
    P.append(box(PURPLE, -4.6, 2.6, 0.9, 4.6, 2.75, 4.0))                               # backdrop cloth
    for k in range(9): P.append(box(GOLD if k % 2 else MARIGOLD, -4.6 + k * 1.15, 2.55, 3.6, -4.6 + k * 1.15 + 0.5, 2.6, 4.0))
    thoranam(P, -4.8, 4.8, 4.15, -2.8, 0.35)
    return P


def pongal_pot(boiling):
    """Clay pongal pot with a turmeric plant tied round the neck, painted kolam bands; optionally boiling over."""
    def fn():
        body = prim("sphere", TERRA, loc=(0, 0, 0.32), segments=16, ring_count=10, radius=0.34, scale=(1, 1, 0.92))
        P = [body,
             prim("cyl", TERRA, loc=(0, 0, 0.63), vertices=16, radius=0.2, depth=0.1),
             prim("torus", TERRA, loc=(0, 0, 0.69), major_radius=0.22, minor_radius=0.04, major_segments=16, minor_segments=5)]
        for z in (0.3, 0.42):                                                            # white painted bands
            P.append(prim("torus", WHITE, loc=(0, 0, z), major_radius=0.335 if z < 0.35 else 0.31, minor_radius=0.012, major_segments=16, minor_segments=3))
        for k in range(8):                                                               # dots between the bands
            a = k / 8 * 2 * math.pi
            P.append(prim("sphere", WHITE, loc=(math.cos(a) * 0.335, math.sin(a) * 0.335, 0.36), segments=4, ring_count=3, radius=0.018))
        for k in range(7):                                                               # turmeric plant leaves tied round the neck
            a = k / 7 * 2 * math.pi
            leaf = prim("cube", LEAF, loc=(math.cos(a) * 0.26, math.sin(a) * 0.26, 0.72), rot=(0, 0, a), scale=(0.05, 0.03, 0.2))
            leaf.rotation_euler = (math.cos(a) * 0.5, math.sin(a) * -0.5, 0); bpy.ops.object.transform_apply(rotation=True)
            P.append(leaf)
        P.append(prim("ico", TURMERIC, loc=(0.24, 0, 0.62), subdivisions=1, radius=0.05))  # turmeric root
        if boiling:
            P.append(prim("cyl", WHITE, loc=(0, 0, 0.72), vertices=16, radius=0.2, depth=0.04))
            for k in range(9):                                                           # milk and rice frothing over
                a = k / 9 * 2 * math.pi
                P.append(prim("ico", WHITE, loc=(math.cos(a) * 0.17, math.sin(a) * 0.17, 0.78 + 0.04 * (k % 3)), subdivisions=1, radius=0.09))
                P.append(prim("cone", WHITE, loc=(math.cos(a) * 0.25, math.sin(a) * 0.25, 0.6), rot=(math.pi, 0, 0), vertices=4, radius1=0.05, radius2=0.01, depth=0.2))
        return P
    return fn


def hearth():
    """Three-stone outdoor hearth with firewood (pot sits on top at z=0.32)."""
    P = []
    for k in range(3):
        a = k / 3 * 2 * math.pi
        P.append(prim("ico", STONE, loc=(math.cos(a) * 0.28, math.sin(a) * 0.28, 0.14), subdivisions=1, radius=0.17, scale=(1, 1, 1.1)))
    for k in range(4):
        a = k / 4 * math.pi + 0.3
        P.append(rod(DWOOD, (math.cos(a) * 0.7, math.sin(a) * 0.7, 0.06), (math.cos(a) * 0.05, math.sin(a) * 0.05, 0.12), 0.05))
    P.append(prim("cone", MARIGOLD, loc=(0, 0, 0.22), vertices=5, radius1=0.15, radius2=0, depth=0.25))
    P.append(prim("cone", TURMERIC, loc=(0.05, 0.02, 0.2), vertices=4, radius1=0.08, radius2=0, depth=0.18))
    return P


def sugarcane_bundle():
    """Sugarcane stalks leaning together (tied beside the pongal pot / at doors)."""
    P = []
    for k in range(4):
        a = k / 4 * 2 * math.pi
        top = (0.12 * math.cos(a), 0.12 * math.sin(a), 2.4)
        bot = (0.3 * math.cos(a), 0.3 * math.sin(a), 0)
        P.append(rod(CANE if k % 2 else DGREEN, bot, top, 0.04))
        for j in range(3):  # nodes
            t = 0.25 + j * 0.25
            P.append(prim("torus", DGREEN, loc=tuple(np.array(bot) * (1 - t) + np.array(top) * t), major_radius=0.042, minor_radius=0.012, major_segments=6, minor_segments=3))
        for j in range(3):
            b = a + j * 2.1
            P.append(prim("cone", LEAF, loc=(top[0] + 0.25 * math.cos(b), top[1] + 0.25 * math.sin(b), 2.55), rot=(0.9 * math.sin(b), -0.9 * math.cos(b), 0), vertices=4, radius1=0.05, radius2=0, depth=0.8))
    P.append(prim("torus", TURMERIC, loc=(0, 0, 1.2), major_radius=0.22, minor_radius=0.03, major_segments=10, minor_segments=3))
    return P


def sugarcane_pickup():
    """Collectible: one short glowing-green stalk with leaves (spins in Unity)."""
    P = [rod(CANE, (0, 0, 0), (0, 0, 1.0), 0.07)]
    for j in range(3):
        P.append(prim("torus", DGREEN, loc=(0, 0, 0.25 + j * 0.25), major_radius=0.075, minor_radius=0.02, major_segments=8, minor_segments=3))
    for j in range(4):
        b = j * 1.6
        P.append(prim("cone", LEAF, loc=(0.2 * math.cos(b), 0.2 * math.sin(b), 1.15), rot=(0.9 * math.sin(b), -0.9 * math.cos(b), 0), vertices=4, radius1=0.07, radius2=0, depth=0.6))
    P.append(prim("torus", TURMERIC, loc=(0, 0, 0.55), major_radius=0.1, minor_radius=0.03, major_segments=8, minor_segments=3))
    return P


def cane_field():
    """A 4 x 3 m block of sugarcane (field filler)."""
    random.seed(4); P = []
    for i in range(6):
        for j in range(4):
            x, y = -1.8 + i * 0.72 + random.uniform(-0.1, 0.1), -1.2 + j * 0.8 + random.uniform(-0.1, 0.1)
            h = random.uniform(2.0, 2.6)
            P.append(rod(CANE if (i + j) % 2 else DGREEN, (x, y, 0), (x + random.uniform(-0.1, 0.1), y, h), 0.04, 4))
            for k in range(2):
                b = random.uniform(0, 6.28)
                P.append(prim("cone", LEAF if k else DGREEN, loc=(x + 0.25 * math.cos(b), y + 0.25 * math.sin(b), h), rot=(0.9 * math.sin(b), -0.9 * math.cos(b), 0), vertices=3, radius1=0.06, radius2=0, depth=0.9))
    return P


def banana_plant():
    P = [rod(CANE, (0, 0, 0), (0, 0, 2.2), 0.16, 8), rod(LEAF, (0, 0, 0), (0.1, 0, 1.0), 0.19, 8)]
    for k in range(7):
        a = k / 7 * 2 * math.pi
        leaf = prim("cube", LEAF if k % 2 else DGREEN, loc=(math.cos(a) * 0.75, math.sin(a) * 0.75, 2.45), rot=(0, 0, a), scale=(0.85, 0.2, 0.02))
        leaf.rotation_euler = (0, -0.35 - 0.1 * (k % 3), 0)
        bpy.ops.object.transform_apply(rotation=True)
        P.append(leaf)
    P.append(prim("cone", MAROON, loc=(0.3, 0, 1.7), rot=(math.pi, 0, 0), vertices=6, radius1=0.14, radius2=0.02, depth=0.5))
    for k in range(4):  # a bunch of bananas
        P.append(prim("cube", TURMERIC if k % 2 else CANE, loc=(0.2, 0.05 * k - 0.07, 1.95 - 0.08 * k), scale=(0.05, 0.12, 0.04)))
    return P


def market_stall(cloth):
    def fn():
        P = [box(WOOD, -1.5, -0.8, 0.0, 1.5, 0.8, 0.85, bevel=0.02)]
        for x in (-1.45, 1.45):
            for y in (-0.75, 0.75):
                P.append(rod(DWOOD, (x, y, 0.85), (x, y, 2.4 if y < 0 else 2.0), 0.05))
        aw = prim("cube", cloth, loc=(0, -0.1, 2.25), rot=(math.radians(14), 0, 0), scale=(1.7, 1.05, 0.04))
        colour(aw, lambda p: cloth if int((p.center.x + 3) * 2.5) % 2 else WHITE); P.append(aw)
        for k in range(5):   # clay pots for sale
            P.append(prim("sphere", TERRA, loc=(-1.1 + k * 0.55, -0.35, 1.05), segments=10, ring_count=6, radius=0.2))
        for k in range(4):   # turmeric plants and sugarcane
            P.append(rod(CANE, (-1.2 + k * 0.8, 0.45, 0.85), (-1.2 + k * 0.8, 0.5, 2.3), 0.035, 4))
        P.append(box(TURMERIC, -0.6, 0.15, 0.85, 0.6, 0.55, 1.05))
        P.append(box(MARIGOLD, 0.7, 0.15, 0.85, 1.3, 0.55, 1.0))
        return P
    return fn


def bridge_rail():
    """4 m painted railing segment along X with posts (for the canal bridge)."""
    P = [box(WHITE, -2, -0.08, 0.55, 2, 0.08, 0.68), box(RED, -2, -0.09, 0.3, 2, 0.09, 0.38)]
    for x in (-1.9, -0.95, 0, 0.95, 1.9):
        P.append(box(WHITE, x - 0.1, -0.1, 0, x + 0.1, 0.1, 0.8))
        P.append(prim("cone", RED, loc=(x, 0, 0.88), vertices=4, radius1=0.12, radius2=0, depth=0.16))
    return P


def haystack():
    return [prim("cone", THATCH, loc=(0, 0, 1.0), vertices=10, radius1=1.2, radius2=0.15, depth=2.0),
            prim("cyl", THATCH, loc=(0, 0, 0.3), vertices=10, radius=1.25, depth=0.6),
            rod(DWOOD, (0, 0, 1.6), (0, 0, 2.4), 0.04, 4)]


def lotus():
    P = []
    random.seed(9)
    for k in range(6):
        a = random.uniform(0, 6.28); r = random.uniform(0.3, 1.4)
        pad = prim("cyl", DGREEN if k % 2 else LEAF, loc=(math.cos(a) * r, math.sin(a) * r, 0), vertices=10, radius=random.uniform(0.3, 0.45), depth=0.03)
        P.append(pad)
    for k in range(2):
        x, y = -0.5 + k * 1.0, 0.2
        for j in range(6):
            b = j / 6 * 2 * math.pi
            P.append(prim("cone", LOTUS, loc=(x + 0.1 * math.cos(b), y + 0.1 * math.sin(b), 0.15), rot=(0.5 * math.sin(b), -0.5 * math.cos(b), 0), vertices=4, radius1=0.08, radius2=0, depth=0.25))
        P.append(prim("sphere", TURMERIC, loc=(x, y, 0.12), segments=6, ring_count=4, radius=0.06))
    return P


def pond_steps():
    """Stone steps going down into the village pond (one 6 m wide flight, faces -Y down to the water)."""
    P = []
    for k in range(4):
        P.append(box(STONE if k % 2 else GREY, -3, -0.6 * k - 0.6, -0.35 * (k + 1), 3, -0.6 * k, -0.35 * k + 0.02))
    for x in (-3.2, 3.2):
        P.append(box(STONE, x - 0.2, -2.6, -1.4, x + 0.2, 0, 0.5))
    return P


def bunting(colours):
    """A 10 m string of triangular festival flags along X (hangs between posts)."""
    def fn():
        P = [rod(DARK, (-5, 0, 0), (5, 0, 0), 0.012, 4)]
        for k in range(20):
            x = -4.75 + k * 0.5; sag = -0.4 * (1 - (x / 5) ** 2)
            f = prim("cone", colours[k % len(colours)], loc=(x, 0, sag - 0.17), rot=(math.pi / 2, 0, 0), vertices=3, radius1=0.2, radius2=0, depth=0.02)
            f.rotation_euler = (0, math.pi, 0); bpy.ops.object.transform_apply(rotation=True)
            f.location.z += 0.0; P.append(f)
        return P
    return fn


def lamp_post():
    return [rod(DWOOD, (0, 0, 0), (0, 0, 3.0), 0.07, 6), box(DWOOD, -0.3, -0.04, 2.8, 0.3, 0.04, 2.88),
            prim("sphere", TURMERIC, loc=(0.28, 0, 2.62), segments=8, ring_count=5, radius=0.14, scale=(1, 1, 1.3)),
            prim("sphere", TURMERIC, loc=(-0.28, 0, 2.62), segments=8, ring_count=5, radius=0.14, scale=(1, 1, 1.3))]


# ------------------------------------------------------------------ festival clothing pieces (parented to the Kenney rig in Unity)
def sash(c, border):
    """Saree pallu / angavastram: a band from the left shoulder to the right hip, about 0.5 m tall, faces -Y."""
    def fn():
        P = [prim("cube", c, loc=(0, 0, 0), rot=(0, math.radians(38), 0), scale=(0.07, 0.17, 0.32))]
        P.append(prim("cube", border, loc=(0.0, 0, 0), rot=(0, math.radians(38), 0), scale=(0.075, 0.175, 0.03)))
        P.append(prim("cube", border, loc=(0.17, 0, -0.22), rot=(0, math.radians(38), 0), scale=(0.075, 0.175, 0.03)))
        return P
    return fn


def jasmine():
    """A string of jasmine flowers (malli) worn in the hair: an arc of small white buds."""
    P = []
    for k in range(11):
        a = math.pi * (0.15 + 0.7 * k / 10)
        P.append(prim("ico", WHITE, loc=(math.cos(a) * 0.16, 0, math.sin(a) * 0.16 - 0.16), subdivisions=1, radius=0.03))
    P.append(prim("ico", MARIGOLD, loc=(0.0, 0, 0.0), subdivisions=1, radius=0.035))
    return P


def thundu():
    """Cotton shoulder towel (thundu), white with a coloured border, draped over one shoulder."""
    return [box(WHITE, -0.07, -0.12, -0.35, 0.07, 0.12, 0.05), box(RED, -0.075, -0.125, -0.35, 0.075, 0.125, -0.31)]


os.makedirs(TEX, exist_ok=True); os.makedirs(ENV, exist_ok=True); os.makedirs(PROPS, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
kolam_textures()

for nm, b, t in (("Red", RED, TURMERIC), ("Blue", BLUE, WHITE), ("Green", LEAF, TURMERIC), ("Yellow", TURMERIC, RED), ("Purple", PURPLE, GOLD), ("Pink", PINK, WHITE)):
    build(PROPS, "PV_Cart_" + nm, cart(b, t))
build(PROPS, "PV_CartWheel", cart_wheel)
build(PROPS, "PV_BullockCart", bullock_cart)
build(ENV, "PV_HouseThatch_A", house_thatch(OCHRE))
build(ENV, "PV_HouseThatch_B", house_thatch(CREAM))
build(ENV, "PV_HouseTiled_A", house_tiled(CREAM, TERRA))
build(ENV, "PV_HouseTiled_B", house_tiled(AQUA, TERRA))
build(ENV, "PV_HouseTiled_C", house_tiled(PINK, MAROON))
build(ENV, "PV_CheckpointArch", checkpoint_arch)
build(ENV, "PV_EntranceArch", entrance_arch)
build(ENV, "PV_Stage", stage)
build(ENV, "PV_CaneField", cane_field)
build(ENV, "PV_PondSteps", pond_steps)
build(ENV, "PV_BridgeRail", bridge_rail)
build(PROPS, "PV_PongalPot", pongal_pot(False))
build(PROPS, "PV_PongalPotBoiling", pongal_pot(True))
build(PROPS, "PV_Hearth", hearth)
build(PROPS, "PV_SugarcaneBundle", sugarcane_bundle)
build(PROPS, "PV_SugarcanePickup", sugarcane_pickup)
build(PROPS, "PV_BananaPlant", banana_plant)
build(PROPS, "PV_MarketStall_A", market_stall(RED))
build(PROPS, "PV_MarketStall_B", market_stall(BLUE))
build(PROPS, "PV_Haystack", haystack)
build(PROPS, "PV_Lotus", lotus)
build(PROPS, "PV_Bunting_A", bunting([RED, TURMERIC, LEAF, PINK, BLUE]))
build(PROPS, "PV_Bunting_B", bunting([MARIGOLD, PURPLE, TEAL, RED]))
build(PROPS, "PV_LampPost", lamp_post)
for nm, c, b in (("Red", RED, GOLD), ("Green", DGREEN, GOLD), ("Purple", PURPLE, GOLD), ("Pink", PINK, GOLD), ("Teal", TEAL, GOLD), ("Cream", CREAM, GOLD)):
    build(PROPS, "PV_Sash_" + nm, sash(c, b))
build(PROPS, "PV_Jasmine", jasmine)
build(PROPS, "PV_Thundu", thundu)

print("[PV] Blender export (triangles):")
for k, v in report.items(): print(f"  {k}: {v}")

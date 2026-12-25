"""Props for the story. Run from the project root:
Blender -b --factory-startup -P Art/story_props.py
Set ONLY=Sled,PotLid to write just those models.
Chunky shapes with few sides and flat colours, like the rest of the game. Every material name matches a material in
Assets/Story/Materials."""
import bpy, bmesh, math, os, random
from mathutils import Matrix, Vector

OUT = os.path.abspath('Assets/Story/Models')
COLOURS = dict(Wood=(.36, .22, .13), WoodLight=(.62, .43, .26), Red=(.66, .13, .16), Blue=(.16, .25, .48),
               Cream=(.93, .85, .68), Stone=(.42, .42, .47), StoneLight=(.6, .6, .64), Dark=(.1, .09, .12),
               Gold=(.93, .66, .2), Glow=(1, .5, .12), GlowCore=(1, .86, .45), Snow=(.86, .92, 1),
               Orange=(.95, .45, .12), Green=(.24, .47, .3), Ice=(.6, .83, .95), Violet=(.45, .22, .66),
               Lilac=(.72, .5, .9), Birch=(.88, .78, .6))
random.seed(4)


def material(name):
    m = bpy.data.materials.get(name)
    if not m:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*COLOURS[name], 1)
        m.use_nodes = True
        m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*COLOURS[name], 1)
    return m


class Model:
    """Collects shapes, then writes them out as one mesh. Z is up here."""

    def __init__(self, name):
        self.name, self.bm, self.slots = name, bmesh.new(), []

    def slot(self, name):
        if name not in self.slots:
            self.slots.append(name)
        return self.slots.index(name)

    def paint(self, verts, matrix, colour):
        faces = {f for v in verts for f in v.link_faces}
        for f in faces:
            f.material_index = self.slot(colour)
        bmesh.ops.transform(self.bm, matrix=matrix, verts=list(verts))
        return faces

    def cone(self, colour, r1, r2, height, at=(0, 0, 0), turn=(0, 0, 0), sides=7, jitter=0):
        """Stands on `at`."""
        made = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=sides, radius1=r1, radius2=max(r2, .0001),
                                     depth=height)['verts']
        if jitter:
            for v in made:
                v.co += Vector([random.uniform(-jitter, jitter) for _ in range(3)])
        turn = Matrix.Rotation(turn[2], 4, 'Z') @ Matrix.Rotation(turn[1], 4, 'Y') @ Matrix.Rotation(turn[0], 4, 'X')
        return self.paint(made, Matrix.Translation(at) @ turn @ Matrix.Translation((0, 0, height / 2)), colour)

    def box(self, colour, size, at=(0, 0, 0), turn=(0, 0, 0), jitter=0):
        made = bmesh.ops.create_cube(self.bm, size=1)['verts']
        for v in made:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
            if jitter:
                v.co += Vector([random.uniform(-jitter, jitter) for _ in range(3)])
        turn = Matrix.Rotation(turn[2], 4, 'Z') @ Matrix.Rotation(turn[1], 4, 'Y') @ Matrix.Rotation(turn[0], 4, 'X')
        return self.paint(made, Matrix.Translation(at) @ turn, colour)

    def ball(self, colour, radius, at=(0, 0, 0), detail=1, squash=1, jitter=0):
        made = bmesh.ops.create_icosphere(self.bm, subdivisions=detail, radius=radius)['verts']
        for v in made:
            v.co.z *= squash
            if jitter:
                v.co *= 1 + random.uniform(-jitter, jitter)
        return self.paint(made, Matrix.Translation(at), colour)

    def rod(self, colour, start, end, radius, sides=5, end_radius=None):
        start, end = Vector(start), Vector(end)
        made = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=sides, radius1=radius,
                                     radius2=end_radius or radius, depth=(end - start).length)['verts']
        turn = (end - start).to_track_quat('Z', 'Y').to_matrix().to_4x4()
        return self.paint(made, Matrix.Translation((start + end) / 2) @ turn, colour)

    def save(self):
        # Unity numbers materials by first use, so keep each colour's faces together.
        self.bm.faces.sort(key=lambda f: f.material_index)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        self.bm.to_mesh(mesh)
        for name in self.slots:
            mesh.materials.append(material(name))
        thing = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(thing)
        bpy.ops.object.select_all(action='DESELECT')
        thing.select_set(True)
        bpy.context.view_layer.objects.active = thing
        if self.name in os.environ.get('ONLY', self.name).split(','):
            bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, self.name + '.fbx'), use_selection=True,
                                     apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                                     bake_space_transform=True, mesh_smooth_type='FACE', bake_anim=False)
        return thing


def star(m, colour, outer, inner, at, points=5, depth=.3):
    """A chubby star that faces the viewer."""
    ring = []
    for i in range(points * 2):
        a, r = math.pi / 2 + i * math.pi / points, outer if i % 2 == 0 else inner
        ring.append(m.bm.verts.new((at[0] + r * math.cos(a), at[1], at[2] + r * math.sin(a))))
    front = m.bm.verts.new((at[0], at[1] - depth, at[2]))
    back = m.bm.verts.new((at[0], at[1] + depth, at[2]))
    for i, v in enumerate(ring):
        n = ring[(i + 1) % len(ring)]
        m.bm.faces.new((v, n, front)).material_index = m.slot(colour)
        m.bm.faces.new((n, v, back)).material_index = m.slot(colour)


def hearth():
    m = Model('Hearth')
    m.cone('Stone', .95, .75, .35, sides=8, jitter=.05)
    m.cone('StoneLight', .5, .42, .7, (0, 0, .3), sides=7, jitter=.04)
    m.cone('Stone', .5, .85, .4, (0, 0, .95), sides=8, jitter=.04)
    m.cone('Dark', .62, .62, .04, (0, 0, 1.34), sides=8)
    for a in range(3):
        a = a * 2.1
        m.rod('Wood', (math.cos(a) * .5, math.sin(a) * .5, 1.4), (-math.cos(a) * .25, -math.sin(a) * .25, 1.75), .09)
    return m


def flame():
    m = Model('Flame')
    m.cone('Glow', .42, 0, 1.15, sides=5, turn=(0, .1, 0))
    m.cone('Glow', .24, 0, .7, (.26, .05, 0), (0, .35, 0), sides=4)
    m.cone('Glow', .24, 0, .75, (-.24, -.08, 0), (0, -.3, 0), sides=4)
    m.cone('GlowCore', .24, 0, .6, (0, -.24, 0), sides=5)
    return m


def ember():
    m = Model('Ember')
    star(m, 'Glow', .62, .36, (0, 0, 0), depth=.34)
    star(m, 'GlowCore', .36, .22, (0, -.12, 0), depth=.27)
    for x in (-.11, .11):
        m.ball('Dark', .055, (x, -.36, .05), squash=1.5)
    m.box('Dark', (.1, .03, .025), (0, -.37, -.07))
    return m


def toolbox():
    m = Model('Toolbox')
    m.box('Red', (1.1, .6, .45), (0, 0, .23))
    m.box('Gold', (1.16, .1, .5), (0, 0, .24))
    m.rod('Wood', (-.42, 0, .75), (.42, 0, .75), .06)
    for x in (-.42, .42):
        m.box('WoodLight', (.07, .35, .4), (x, 0, .6))
    m.rod('StoneLight', (.1, .12, .4), (.34, .12, .85), .05)
    m.box('StoneLight', (.28, .1, .12), (.36, .12, .9), (0, .5, 0))
    return m


def ladle():
    m = Model('Ladle')
    m.rod('WoodLight', (0, 0, .2), (.25, 0, 1.5), .06)
    m.cone('Wood', .16, .34, .28, (0, 0, 0), sides=7)
    m.cone('Dark', .27, .27, .02, (0, 0, .275), sides=7)
    return m


def rocket(name, burnt):
    m = Model(name)
    body, nose = ('Dark', 'Stone') if burnt else ('Red', 'Gold')
    m.cone(body, .2, .2, 1, (0, 0, .5), sides=7)
    m.cone('Cream', .215, .215, .16, (0, 0, .75), sides=7)
    if not burnt:
        m.cone(nose, .27, 0, .5, (0, 0, 1.5), sides=7)
    # The maker's mark: a small pine cone.
    m.cone('Wood', .07, .02, .15, (0, -.2, .76), sides=5)
    m.rod('WoodLight', (.2, 0, -.6), (.2, 0, 1.2), .035)
    for a in range(3):
        a = a * 2.094
        m.box('Gold' if not burnt else 'Dark', (.3, .04, .35), (math.cos(a) * .25, math.sin(a) * .25, .6), (0, 0, a))
    return m


def lens():
    m = Model('Lens')
    m.cone('Gold', .55, .55, .16, (0, .08, .55), (math.pi / 2, 0, 0), sides=10)
    m.cone('Ice', .43, .43, .22, (0, .11, .55), (math.pi / 2, 0, 0), sides=10)
    return m


def gate():
    m = Model('Gate')
    for x in (-2.4, 2.4):
        m.rod('WoodLight', (x, 0, -2.5), (x, 0, 2.7), .11)
        m.cone('Red', .3, 0, .5, (x, 0, 2.7), sides=5)
    last = None
    for i in range(9):
        t = i / 8
        p = (-2.4 + 4.8 * t, 0, 2.5 - 2.2 * t * (1 - t))
        if last:
            m.rod('Dark', last, p, .025, 4)
        if 0 < i < 8:
            m.cone(('Gold', 'Red', 'Blue')[i % 3], .02, .2, .3, (p[0], 0, p[2] - .3), sides=3)
        last = p
    return m


def windmill():
    m = Model('Windmill')
    m.cone('Cream', 1.5, .95, 3.6, sides=8, jitter=.04)
    m.cone('Stone', 1.65, 1.5, .5, sides=8, jitter=.05)
    m.cone('Red', 1.25, .12, 1.3, (0, 0, 3.55), sides=8)
    m.box('Wood', (.75, .12, 1.2), (0, -1.38, .8), (-.14, 0, 0))
    m.box('Dark', (.4, .1, .4), (0, -1.17, 2.4), (-.14, 0, 0))
    m.rod('Wood', (0, -.8, 3.3), (0, -1.55, 3.3), .12)
    m.save()
    r = Model('WindmillRotor')
    r.ball('Gold', .2)
    for i in range(4):
        a = i * math.pi / 2
        d = Vector((math.cos(a), 0, math.sin(a)))
        r.rod('Wood', (0, 0, 0), d * 2.2, .06)
        r.box('Cream', (1.5, .05, .5), d * 1.35 + Vector((-math.sin(a), 0, math.cos(a))) * .28, (0, -a, 0))
    return r


def snowman():
    m = Model('SnowmanFace')
    for x in (-.17, .17):
        m.ball('Dark', .06, (x, -.47, .14))
    m.cone('Orange', .09, 0, .45, (0, -.46, .02), (math.pi / 2, 0, 0), sides=5)
    for i in range(5):
        a = -.6 + i * .3
        m.ball('Dark', .035, (math.sin(a) * .26, -.45, -.1 - .08 * math.cos(a * 2)))
    m.cone('Dark', .55, .55, .06, (0, 0, .4), sides=8)
    m.cone('Dark', .36, .32, .5, (0, 0, .44), sides=8)
    m.cone('Red', .375, .37, .12, (0, 0, .46), sides=8)
    m.cone('Blue', .5, .46, .17, (0, 0, -.55), sides=8)
    m.box('Blue', (.17, .08, .5), (.2, -.48, -.7), (0, -.15, 0))
    return m


def easel():
    m = Model('Easel')
    for x in (-.5, .5):
        m.rod('Wood', (x * 1.2, -.1, 0), (x * .25, 0, 2), .05)
    m.rod('Wood', (0, .75, 0), (0, 0, 1.9), .05)
    m.box('Cream', (1.3, .06, 1), (0, -.12, 1.25))
    m.box('WoodLight', (1.4, .14, .08), (0, -.12, .72))
    m.cone('Gold', .26, .26, .03, (.12, -.14, 1.35), (math.pi / 2, 0, 0), sides=8)
    m.box('Blue', (1.2, .04, .3), (0, -.155, .95))
    m.cone('Red', .12, 0, .3, (-.35, -.17, 1.08), sides=3)
    return m


def sculpture():
    m = Model('Sculpture')
    m.cone('Stone', .85, .75, .4, sides=6, jitter=.04)
    m.cone('Ice', .5, .3, 1.3, (0, 0, .4), (0, .12, .3), sides=5, jitter=.05)
    m.cone('Ice', .2, .5, 1, (.1, 0, 1.55), (0, -.3, .9), sides=5, jitter=.05)
    m.ball('Ice', .4, (-.12, 0, 2.7), jitter=.06)
    return m


def workbench():
    m = Model('Workbench')
    m.box('WoodLight', (2, .9, .14), (0, 0, .95), jitter=.015)
    for x in (-.8, .8):
        for y in (-.32, .32):
            m.rod('Wood', (x * 1.08, y, 0), (x, y, .9), .08)
    m.box('Wood', (1.8, .08, .12), (0, .33, .4))
    m.rod('Wood', (-.6, -.1, 1.12), (.5, .1, 1.12), .11, 6)
    m.box('StoneLight', (.7, .03, .2), (.45, -.25, 1.1), (.3, 0, .4))
    m.box('Red', (.2, .06, .22), (.82, -.09, 1.12), (.3, 0, .4))
    return m


def woodpile():
    m = Model('Woodpile')
    for row, count in enumerate((4, 3, 2)):
        for i in range(count):
            x = (i - (count - 1) / 2) * .5
            m.rod('Wood' if (i + row) % 2 else 'WoodLight', (x, -.75, .24 + row * .42), (x + .04, .75, .24 + row * .42), .24, 7)
    m.rod('Wood', (-1.15, .2, 0), (-1.0, .2, .8), .07)
    m.rod('Wood', (1.15, .2, 0), (1.0, .2, .8), .07)
    return m


def blossom(name, petal, middle, petals, seed):
    """A tuft of small flowers, about knee-high to a hedgehog."""
    dice = random.Random(seed)
    m = Model(name)
    for i in range(4):
        turn = i * math.tau / 4 + dice.uniform(-.5, .5)
        lean, height = dice.uniform(.12, .3), dice.uniform(.45, .85)
        foot = Vector((math.cos(turn) * .08, math.sin(turn) * .08, -.1))
        top = Vector((math.cos(turn) * (.08 + lean), math.sin(turn) * (.08 + lean), height))
        m.rod('Green', foot, top, .03, 4)
        for k in range(petals):
            a = k * math.tau / petals + turn
            m.ball(petal, .085, top + Vector((math.cos(a) * .11, math.sin(a) * .11, .02)), 1, .55)
        m.ball(middle, .075, top + Vector((0, 0, .05)), 1, .8)
    for i in range(5):
        a = i * math.tau / 5 + .3
        m.cone('Green', .07, 0, .42, (math.cos(a) * .05, math.sin(a) * .05, -.05), (0, .75, a), 4)
    return m


def house():
    m = Model('House')
    m.box('WoodLight', (3, 2.6, 2), (0, 0, 1))
    m.box('Stone', (3.2, 2.8, .4), (0, 0, .15), jitter=.03)
    for s in (-1, 1):
        m.box('Red', (3.5, 1.95, .16), (0, s * .78, 2.62), (-s * .75, 0, 0))
        m.box('Wood', (.16, .16, 2), (1.5 * s, -1.32, 1))
    for x in (-1.42, 1.42):
        gable = [m.bm.verts.new((x, y, z)) for y, z in ((-1.3, 2), (1.3, 2), (0, 3.2))]
        for order in (gable, gable[::-1]):
            m.bm.faces.new([m.bm.verts.new(v.co) for v in order]).material_index = m.slot('WoodLight')
        bmesh.ops.delete(m.bm, geom=gable, context='VERTS')
    m.box('Wood', (.8, .1, 1.35), (-.5, -1.33, .85))
    m.box('GlowCore', (.6, .08, .55), (.7, -1.33, 1.2))
    m.box('Wood', (.7, .1, .08), (.7, -1.35, 1.2))
    m.box('Stone', (.5, .5, 1.3), (.9, .5, 3.1), jitter=.03)
    return m


def observatory():
    m = Model('Observatory')
    m.cone('Cream', 1.7, 1.6, 1.7, sides=10)
    m.cone('Stone', 1.8, 1.75, .35, sides=10, jitter=.04)
    m.cone('Blue', 1.75, 1.45, .75, (0, 0, 1.7), sides=10)
    m.cone('Blue', 1.45, .5, .7, (0, 0, 2.45), sides=10)
    m.cone('Gold', .5, .1, .15, (0, 0, 3.15), sides=10)
    m.rod('Gold', (0, -.5, 2.1), (0, -2.3, 3.1), .3, 8, .36)
    m.box('Wood', (.7, .12, 1.2), (.95, -1.3, .7), (0, 0, .62))
    return m


def ledge():
    """Planks somebody has wedged into the rock where the path is broken. The rock is towards +Y."""
    m = Model('Ledge')
    for i in range(6):
        x = -1 + i * .4
        m.box(('WoodLight', 'Wood')[i % 2], (.37, 2.15 + random.uniform(-.12, .12), .12), (x, random.uniform(-.06, .06), -.06),
              (0, 0, random.uniform(-.03, .03)))
    for x in (-.85, .85):
        m.rod('Wood', (x, -.85, -.2), (x, 1.6, -.2), .1)
        m.rod('Wood', (x, -.75, -.2), (x, 1.3, -1.9), .09)
    m.rod('Wood', (1.12, .6, -.35), (1.12, .6, 1.7), .06)
    m.box('Red', (.05, .75, .42), (1.12, .22, 1.45), (.12, 0, 0))
    return m


def garland():
    m = Model('Garland')
    for x in (-3, 3):
        m.rod('Wood', (x, 0, -.5), (x, 0, 3), .08)
    last = None
    for i in range(13):
        t = i / 12
        p = (-3 + 6 * t, 0, 2.9 - 2.8 * t * (1 - t))
        if last:
            m.rod('Dark', last, p, .02, 4)
        if i % 2:
            m.ball(('Glow', 'GlowCore')[i // 2 % 2], .15, (p[0], 0, p[2] - .18), squash=1.25)
        last = p
    return m


def target():
    m = Model('Target')
    m.rod('Wood', (0, .1, -2), (0, .1, 2.2), .1)
    for i, (r, c) in enumerate(((.95, 'Red'), (.68, 'Cream'), (.38, 'Red'))):
        m.cone(c, r, r, .1, (0, .05 - i * .05, 2.2), (math.pi / 2, 0, 0), sides=10)
    return m


def ring():
    """A hoop to jump through."""
    m = Model('Ring')
    points = [Vector((1.9 * math.cos(i * math.pi / 6), 0, 1.9 * math.sin(i * math.pi / 6))) for i in range(12)]
    for i, p in enumerate(points):
        m.rod(('Gold', 'Red')[i % 2], p, points[(i + 1) % 12], .17, 5)
    return m


def dot():
    """Marks a line to draw in the snow."""
    m = Model('Dot')
    m.ball('GlowCore', .42, squash=.45)
    m.cone('Glow', .6, .5, .08, (0, 0, -.1), sides=8)
    return m


def letter():
    m = Model('Letter')
    m.box('Cream', (.8, .08, .55), (0, 0, .4))
    m.box('WoodLight', (.5, .03, .03), (-.19, -.05, .53), (0, .6, 0))
    m.box('WoodLight', (.5, .03, .03), (.19, -.05, .53), (0, -.6, 0))
    m.cone('Red', .1, .1, .07, (0, -.08, .42), (math.pi / 2, 0, 0), sides=6)
    return m


def flower():
    m = Model('SpringFlower')
    m.rod('Green', (0, 0, 0), (.03, 0, .5), .035, 4)
    m.cone('Green', .1, 0, .3, (0, 0, .08), (0, 1, 0), sides=3)
    for i in range(5):
        a = i * 1.2566
        m.box(('Red', 'Cream')[i % 2 * 0], (.2, .13, .05), (math.cos(a) * .14, math.sin(a) * .14, .54), (0, -.3, a))
    m.ball('Gold', .085, (0, 0, .57))
    return m


def sign():
    m = Model('DigSpot')
    m.rod('Wood', (0, 0, -1.5), (0, 0, 1.6), .06)
    m.box('Red', (.75, .04, .42), (.4, 0, 1.35))
    m.box('Cream', (.4, .05, .09), (.38, 0, 1.35), (0, .75, 0))
    m.box('Cream', (.4, .05, .09), (.38, 0, 1.35), (0, -.75, 0))
    return m


def sled():
    """Loaded with planks and the sails of the mill. Points along -y."""
    m = Model('Sled')
    for x in (-.55, .55):
        m.rod('Wood', (x, 1.3, .09), (x, -1.2, .09), .09)
        m.rod('Wood', (x, -1.2, .09), (x, -1.7, .55), .09)
        for y in (.9, -.8):
            m.rod('Wood', (x, y, .1), (x * .9, y, .5), .07)
    m.rod('Red', (-.62, -1.7, .55), (.62, -1.7, .55), .08)
    m.box('Red', (1.3, 2.4, .1), (0, .05, .52))
    for i in range(6):
        m.box('WoodLight' if i % 2 else 'Wood', (.32, 2.6, .12), ((i % 3 - 1) * .36, .1, .64 + i // 3 * .14), (0, 0, .04 * (i % 3 - 1)))
    m.box('Cream', (.5, 1.9, .06), (-.22, .05, .9), (.02, 0, .12))
    m.box('Cream', (.5, 1.9, .06), (.2, .1, .96), (-.02, 0, -.16))
    for y in (-.55, .7):
        m.box('Blue', (1.2, .07, .56), (0, y, .74))
    return m


def pot_lid():
    m = Model('PotLid')
    m.cone('Dark', .62, .58, .08, sides=10)
    m.cone('Stone', .56, .14, .2, (0, 0, .07), sides=10)
    m.ball('WoodLight', .13, (0, 0, .34))
    return m


def beetle():
    """Fat and shiny. Looks along -y."""
    m = Model('Beetle')
    m.ball('Green', .3, (0, .06, .2), 2, .72)
    m.box('Dark', (.03, .56, .03), (0, .1, .41))
    m.ball('Dark', .19, (0, -.24, .17), 1, .8)
    for x in (-.09, .09):
        m.ball('Cream', .045, (x, -.38, .22))
        m.rod('Dark', (x, -.36, .28), (x * 2.4, -.52, .42), .018, 4)
    for x in (-1, 1):
        for y in (-.12, .08, .28):
            m.rod('Dark', (x * .2, y, .16), (x * .42, y * 1.3, .01), .028, 4)
    return m


def lid_tree():
    """A dead pine with one long branch along -y."""
    m = Model('LidTree')
    m.cone('Wood', .5, .16, 10.2, (0, 0, -.8), (.03, .02, 0), sides=7)
    m.cone('Wood', .75, .4, .9, (0, 0, -.6), sides=6, jitter=.05)
    m.rod('Wood', (0, -.1, 7.9), (0, -1.3, 8.5), .15, 5, .11)
    m.rod('Wood', (0, -1.3, 8.5), (0, -2.35, 8.2), .11, 5, .05)
    m.rod('Cream', (0, -2.1, 8.25), (0, -2.1, 7.75), .025, 4)
    for z, a, length in ((3.4, 1.9, .8), (4.9, -.6, 1), (6.1, 3.4, .9), (7.2, 1.2, .8), (8.8, 2.6, .5)):
        m.rod('Wood', (0, 0, z), (math.cos(a) * length, math.sin(a) * length, z + .35), .09, 4, .03)
    return m


bpy.ops.wm.read_factory_settings(use_empty=True)
os.makedirs(OUT, exist_ok=True)
def giant_pine():
    """The light pine: older than the islands, and lonely."""
    dice = random.Random(21)
    m = Model('GiantPine')
    m.cone('Birch', 1.35, 1.0, 5, (0, 0, -1), sides=9, jitter=.06)
    m.cone('Birch', 1.0, .55, 13, (0, 0, 4), sides=8)
    m.cone('WoodLight', 1.12, 1.06, .3, (0, 0, 2.6), sides=9)
    for a in range(5):
        a = a * math.tau / 5 + .3
        m.rod('Birch', (math.cos(a) * .9, math.sin(a) * .9, .9), (math.cos(a) * 2.3, math.sin(a) * 2.3, -.5), .42, 5, .16)
    for i in range(7):
        z, r = 8 + i * 2.35, 5.2 - i * .66
        m.cone('Gold' if i % 3 == 2 else 'Green', r, r * .24, 3.1, (dice.uniform(-.2, .2), dice.uniform(-.2, .2), z),
               (dice.uniform(-.05, .05), dice.uniform(-.05, .05), dice.uniform(0, 3)), 9)
    m.cone('Green', .9, 0, 2.6, (0, 0, 24), sides=7)
    return m


def giant_stump():
    m = Model('GiantStump')
    m.cone('Birch', 1.35, 1.12, 2.1, (0, 0, -1), sides=9)
    for i in range(9):
        a = i * math.tau / 9
        m.cone('Cream', .3, 0, .35 + .25 * (i % 3), (math.cos(a) * .8, math.sin(a) * .8, 1.05), sides=4)
    m.cone('Cream', 1.05, 1.0, .1, (0, 0, 1.05), sides=9)
    for a in range(5):
        a = a * math.tau / 5 + .3
        m.rod('Birch', (math.cos(a) * .9, math.sin(a) * .9, .9), (math.cos(a) * 2.3, math.sin(a) * 2.3, -.5), .42, 5, .16)
    return m


def light_log():
    m = Model('LightLog')
    m.rod('Birch', (-1.1, 0, 0), (1.1, 0, 0), .42, 8)
    for x in (-1.12, 1.12):
        m.rod('Cream', (x, 0, 0), (x * 1.01, 0, 0), .33, 8)
    m.rod('Birch', (.2, 0, .2), (.45, .1, .75), .12, 5)
    return m


def trail_flag():
    m = Model('TrailFlag')
    m.rod('WoodLight', (0, 0, -1), (.12, 0, 4.4), .1, 5)
    for i, colour in enumerate(('Red', 'Cream', 'Red', 'Cream')):
        x = .14 + i * .42
        m.box(colour, (.43, .05, .95 - i * .17), (x + .21, math.sin(i * 1.4) * .09, 3.82), (0, .06, 0))
    m.ball('Gold', .16, (.12, 0, 4.45))
    m.cone('Snow', .7, .15, .4, (0, 0, -.15), sides=7)
    return m


def violet_cone():
    m = Model('VioletCone')
    m.cone('Wood', .3, .12, .95, sides=7)
    for i in range(6):
        for k in range(6):
            a, r, z = k * math.tau / 6 + i * .52, .4 - i * .055, .06 + i * .15
            m.cone('Violet' if (i + k) % 2 else 'Lilac', .15, 0, .26, (math.cos(a) * r * .75, math.sin(a) * r * .75, z), (0, 1.0, a), 4)
    m.cone('Lilac', .12, 0, .25, (0, 0, .92), sides=5)
    return m


def violet_tree():
    """Blooms all over, like a cloud on a crooked stem."""
    dice = random.Random(8)
    m = Model('VioletTree')
    m.rod('Wood', (0, 0, -.8), (.5, .1, 3), .75, 8, .5)
    m.rod('Wood', (.5, .1, 2.9), (-.1, 0, 6.2), .5, 7, .34)
    crowns = [(-.1, 0, 8.4, 2.7)]
    for i in range(6):
        a = i * math.tau / 6 + .4
        end = Vector((math.cos(a) * 3.3, math.sin(a) * 3.3, 6.1 + (i % 3) * .75))
        m.rod('Wood', (0, 0, 4.6 + (i % 2) * .6), end, .25, 5, .12)
        crowns.append((*end, 1.75 + dice.uniform(0, .5)))
    for x, y, z, r in crowns:
        m.ball('Violet', r, (x, y, z), 2, .72, .07)
        for _ in range(int(r * 7)):
            a, up = dice.uniform(0, math.tau), dice.uniform(-.25, .95)
            flat = math.sqrt(max(0, 1 - up * up))
            m.ball('Lilac', dice.uniform(.24, .42), (x + math.cos(a) * flat * r * .95, y + math.sin(a) * flat * r * .95, z + up * r * .7), 1, .7)
    return m


def trophy():
    m = Model('Trophy')
    m.cone('Wood', .5, .42, .35, sides=8)
    m.cone('Gold', .16, .1, .45, (0, 0, .35), sides=7)
    m.cone('Gold', .2, .55, .75, (0, 0, .75), sides=8)
    m.cone('Dark', .44, .44, .02, (0, 0, 1.49), sides=8)
    for s in (-1, 1):
        m.rod('Gold', (s * .42, 0, 1.35), (s * .78, 0, 1.25), .055)
        m.rod('Gold', (s * .78, 0, 1.25), (s * .66, 0, .95), .055)
        m.rod('Gold', (s * .66, 0, .95), (s * .3, 0, .9), .055)
    star(m, 'Red', .2, .1, (0, -.45, 1.12), depth=.07)
    return m


def kite_frame():
    m = Model('KiteFrame')
    m.rod('Birch', (0, 0, -1.5), (0, 0, 1.2), .06)
    m.rod('Birch', (-1.15, 0, .35), (1.15, 0, .35), .06)
    corners = [(0, 0, 1.2), (1.15, 0, .35), (0, 0, -1.5), (-1.15, 0, .35)]
    for i in range(4):
        m.rod('WoodLight', corners[i], corners[(i + 1) % 4], .035, 4)
    return m


def kite():
    """A diamond of four cloths, with a sun on it."""
    m = Model('Kite')
    top, right, bottom, left = Vector((0, .1, 1.2)), Vector((1.15, .22, .35)), Vector((0, .1, -1.5)), Vector((-1.15, .22, .35))
    middle = Vector((0, -.06, .35))
    for a, b, colour in ((top, right, 'Violet'), (right, bottom, 'Red'), (bottom, left, 'Violet'), (left, top, 'Red')):
        back = Vector((0, .04, 0))
        for shift, flip in ((Vector(), False), (back, True)):
            v = [m.bm.verts.new(p + shift) for p in (a, b, middle)]
            m.bm.faces.new(v[::-1] if flip else v).material_index = m.slot(colour)
    m.rod('Birch', (0, .07, -1.5), (0, .07, 1.2), .05)
    m.rod('Birch', (-1.15, .24, .35), (1.15, .24, .35), .05)
    m.cone('Gold', .34, .3, .06, (0, -.03, .35), (math.pi / 2, 0, 0), 9)
    for i in range(8):
        a = i * math.tau / 8
        m.box('Gold', (.07, .04, .2), (math.sin(a) * .52, -.02, .35 + math.cos(a) * .52), (0, a, 0))
    return m


def star_piece():
    m = Model('StarPiece')
    star(m, 'GlowCore', .5, .25, (0, 0, 0), depth=.24)
    star(m, 'Glow', .3, .15, (0, -.1, 0), depth=.2)
    return m


def finish():
    m = Model('Finish')
    for x in (-4.6, 4.6):
        m.rod('WoodLight', (x, 0, -2.5), (x, 0, 5), .17)
        m.ball('Gold', .3, (x, 0, 5.1))
    for i in range(16):
        for k in range(2):
            m.box('Cream' if (i + k) % 2 else 'Dark', (.56, .08, .56), (-4.2 + i * .56, 0, 4.4 - k * .56))
    return m


models = [m if isinstance(m, bpy.types.Object) else m.save() for m in (
    f() for f in (hearth, flame, ember, toolbox, ladle, lambda: rocket('Rocket', False),
                  lambda: rocket('BurntRocket', True), lens, gate, windmill, snowman, easel, sculpture, workbench, woodpile,
                  house, observatory, garland, target, ring, dot, letter, flower, sign, sled, pot_lid, lid_tree, beetle,
                  lambda: blossom('BlossomRed', 'Red', 'Gold', 5, 1), lambda: blossom('BlossomGold', 'Gold', 'Orange', 6, 2),
                  lambda: blossom('BlossomCream', 'Cream', 'Gold', 6, 3), ledge,
                  giant_pine, giant_stump, light_log, trail_flag, violet_cone, violet_tree,
                  lambda: blossom('VioletBlossom', 'Lilac', 'Gold', 5, 4), trophy, kite_frame, kite, star_piece, finish))]

# Lay everything out for the .blend file and a picture of it.
for i, thing in enumerate(o for o in bpy.context.collection.objects):
    thing.location = (i % 6 * 6, -(i // 6) * 7, 0)
bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath('Art/story_props.blend'), compress=True)

if os.environ.get('PREVIEW'):
    scene = bpy.context.scene
    camera = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type, camera.data.ortho_scale = 'ORTHO', 38
    camera.location, camera.rotation_euler = (15, -48, 25), (math.radians(60), 0, 0)
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.render.resolution_x, scene.render.resolution_y = 1500, 1100
    scene.render.filepath = os.environ['PREVIEW']
    bpy.ops.render.render(write_still=True)

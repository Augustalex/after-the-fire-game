"""Models the loose log and the bridge log. Unit frame like Unity's cylinder: 1 wide, 2 long along Y,
because the bridge in Island_1 already holds box colliders of that size."""
import bpy, math, random, sys
from mathutils import Vector
fbx_dir, blend, preview = sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
def mat(n,c):
    m=bpy.data.materials.new(n); m.diffuse_color=(*[x**2.2 for x in c],1); return m
BARK, DARK, CUT = mat('bark',(.56,.36,.22)), mat('bark_dark',(.40,.25,.16)), mat('cut_wood',(.82,.643,.383))
W, L = .36, .67   # size of the unit frame in the game, to keep bevels even

def tube(verts, faces, rings, mats, bark_rows, dark=()):
    """rings: lists of points, joined in order; first and last are capped with cut wood."""
    n=len(rings[0]); base=len(verts)
    for r in rings: verts += r
    for i in range(len(rings)-1):
        for k in range(n):
            a,b=base+i*n+k, base+i*n+(k+1)%n
            faces.append((a,b,b+n,a+n)); mats.append(2 if i not in bark_rows else 1 if k in dark else 0)
    faces.append(tuple(base+k for k in reversed(range(n)))); mats.append(2)
    faces.append(tuple(base+(len(rings)-1)*n+k for k in range(n))); mats.append(2)

def make(name, seed, sides, rows, wobble, stub, dark, stretch=1, width=1):
    rnd=random.Random(seed); V=[];F=[];M=[]
    facet=[rnd.uniform(1-wobble,1) for _ in range(sides)]
    def ring(z,r,tilt=0,bend=0):
        out=[]
        for k in range(sides):
            a=2*math.pi*(k+.5)/sides; x,y=math.cos(a)*r*width*facet[k]*.5,math.sin(a)*r*width*facet[k]*.5
            out.append((x+bend, y, z+tilt*x))
        return out
    lip=.05/L*.7/stretch  # the bark stands a little proud of the cut
    body=[(-1+lip,.97),*[(-1+2*i/(rows+1),rnd.uniform(.9,1)) for i in range(1,rows+1)],(1-lip,.95)]
    rings=[ring(-1,.80,.10),ring(-1+lip*.35,.86,.10)]+[ring(z,r) for z,r in body]+[ring(1-lip*.35,.84,-.08),ring(1,.78,-.08)]
    tube(V,F,rings,M,set(range(2,2+len(body)-1)),dark)
    if stub:  # a snapped branch, built in game proportions and put back in the unit frame
        c=Vector((.40*W,.10*W,.28*L)); d=Vector((.85,.2,.62)).normalized(); u=d.orthogonal().normalized(); v=d.cross(u); S=[]
        for t,r in((0,.085),(.16,.065),(.175,.05)):
            S.append([tuple((p.x/W,p.y/W,p.z/L)) for k in range(5) for p in [c+d*t+(u*math.cos(k*math.tau/5)+v*math.sin(k*math.tau/5))*r]])
        tube(V,F,S,M,{0})
    order=sorted(range(len(F)),key=lambda i:M[i]); F=[F[i] for i in order]; M=[M[i] for i in order]  # Unity numbers submeshes by first use
    me=bpy.data.meshes.new(name); me.from_pydata(V,[],F)
    for m in (BARK,DARK,CUT): me.materials.append(m)
    for p,m in zip(me.polygons,M): p.material_index=m; p.use_smooth=False
    me.validate(); o=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active=o; o.select_set(True); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False); bpy.ops.uv.smart_project(); bpy.ops.object.mode_set(mode='OBJECT'); o.select_set(False)
    print('MODEL',name,'tris per material',[sum(len(p.vertices)-2 for p in me.polygons if p.material_index==i) for i in range(3)],'faces',len(me.polygons),'dims',[round(x,2) for x in o.dimensions]); return o

log=make('Log',5,8,2,.10,True,dark={0,3,4,6}); plank=make('BridgeLog',11,8,3,.08,False,dark={1,3,5,7},stretch=2.82,width=1.02)
for o in(log,plank):
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f'{fbx_dir}/{o.name}.fbx',use_selection=True,object_types={'MESH'},apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,mesh_smooth_type='FACE',add_leaf_bones=False,bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=blend)

# preview in game proportions, four planks side by side as on the bridge
def show(o,loc,rot,sc):
    d=bpy.data.objects.new('p',o.data); bpy.context.collection.objects.link(d); d.location=loc; d.rotation_euler=rot; d.scale=sc
log.hide_render=plank.hide_render=True
show(log,(0,0,0),(0,math.radians(90),math.radians(25)),(W,W,L)); show(log,(0,1.1,0),(math.radians(-70),0,math.radians(200)),(W,W,L))
for i in range(5): show(plank,(3.3,-.7+i*.34,0),(0,math.radians(90),0),(W,W*1.15,L*2.82))
s=bpy.context.scene; cam=bpy.data.cameras.new('c'); cam.type='ORTHO'; cam.ortho_scale=6.4; c=bpy.data.objects.new('c',cam); bpy.context.collection.objects.link(c)
c.rotation_euler=(math.radians(42),0,0); c.location=(2.1,-13.3,15); s.camera=c; s.render.engine='BLENDER_WORKBENCH'; sh=s.display.shading; sh.color_type='MATERIAL'; sh.light='STUDIO'; sh.show_shadows=True
w=bpy.data.worlds.new('w'); w.color=(.45,.58,.68); s.world=w; sh.background_type='WORLD'; s.view_settings.view_transform='Standard'
s.render.resolution_x=1300; s.render.resolution_y=520; s.render.filepath=preview; bpy.ops.render.render(write_still=True)

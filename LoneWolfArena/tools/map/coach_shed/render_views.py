"""COACH SHED: pictures of the models with the game's own light sum (WorldLighting.hlsl, WorldLook.hlsl), without Unity.

Blender's Cycles only finds what each pixel sees (its colour in the picture sheets, its normal, its place, whether the sun
reaches it); the light, the haze and the tone are then worked out here as the game's shaders do it.
usage: blender -b -t 2 --python render_views.py -- job.json
job: {"pieces": [{"glb": path, "at": [x, y, z], "turn": degrees}], "atlas": dir, "out": dir, "size": [w, h], "samples": n,
      "look": "today" | "monsoon", "shadows": true, "views": [{"name", "eye", "at", "fov"}]}
"""
import json
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shedlib as kit  # noqa: E402

LOOKS = {
    # the light of the first hall (MapBuilder.BuildEnvironment, MapLook, MapStyle)
    "today": dict(sun_dir=(-66, -36), sun=(1.0, 0.97, 0.92), sun_e=1.05, fill_dir=(-22, 144), fill=(0.88, 0.92, 1.0), fill_e=0.34,
                  amb0=(0.387851, 0.387491, 0.385639), below1=(0.223211, 0.235972, 0.268785), below2=(0.077678, 0.079719, 0.094917),
                  above1=(0.212624, 0.227292, 0.263314), above2=(-0.100257, -0.097495, -0.09968), fog=(0.78, 0.8, 0.83), f0=38.0, f1=75.0,
                  fd=0.35, contrast=1.06, sat=1.05, sky=((0.78, 0.8, 0.84), (0.9, 0.89, 0.86))),
    # what this hall is made for: a warm sun from the south, cool shade, haze after twenty metres
    "monsoon": dict(sun_dir=(-60, 0), sun=(1.0, 0.88, 0.72), sun_e=1.0, fill_dir=(-22, 180), fill=(0.80, 0.92, 1.0), fill_e=0.30,
                    amb0=(0.330, 0.372, 0.385), below1=(0.18, 0.21, 0.23), below2=(0.05, 0.06, 0.07), above1=(0.20, 0.23, 0.25),
                    above2=(-0.09, -0.10, -0.10), fog=(0.71, 0.73, 0.70), f0=20.0, f1=75.0, fd=0.42, contrast=1.06, sat=1.10,
                    sky=((0.50, 0.57, 0.62), (0.86, 0.83, 0.74))),
}


def direction(pitch, yaw):
    """The way a light shines (the game's rotation: first the pitch about x, then the yaw about y; it looks along -z)."""
    p, y = math.radians(pitch), math.radians(yaw)
    v = np.array([0.0, math.sin(p), -math.cos(p)])
    return np.array([v[0] * math.cos(y) + v[2] * math.sin(y), v[1], -v[0] * math.sin(y) + v[2] * math.cos(y)])


def to_linear(c):
    return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878)


def to_srgb(c):
    return np.maximum(1.055 * np.power(np.maximum(c, 0.0), 0.416666667) - 0.055, 0.0)


def filmic(x):
    a, b, c, d, e, f = 0.88, 0.6, 0.1, 0.2, 0.01, 0.3
    return ((x * (a * x + c * b) + d * e) / (x * (a * x + b) + d * f)) - e / f


def post(buf, look):
    c = filmic(to_linear(np.maximum(buf, 0.0))) / filmic(6.0)
    c = to_srgb(np.maximum(c, 0.0))
    c = 0.5 + (c - 0.5) * look["contrast"]
    m = c.mean(-1, keepdims=True)
    return np.clip(m + (c - m) * look["sat"], 0, 1)


def material(name, img, sheet):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    col = nt.nodes.new("ShaderNodeVertexColor")
    col.layer_name = "Col"
    mul = nt.nodes.new("ShaderNodeVectorMath")
    mul.operation = "MULTIPLY"
    nt.links.new(tex.outputs["Color"], mul.inputs[0])
    nt.links.new(col.outputs["Color"], mul.inputs[1])
    if sheet:                                   # the marks: their colour and strength alone
        em = nt.nodes.new("ShaderNodeEmission")
        tr = nt.nodes.new("ShaderNodeBsdfTransparent")
        mx = nt.nodes.new("ShaderNodeMixShader")
        al = nt.nodes.new("ShaderNodeMath")
        al.operation = "MULTIPLY"
        nt.links.new(tex.outputs["Alpha"], al.inputs[0])
        nt.links.new(col.outputs["Alpha"], al.inputs[1])
        nt.links.new(mul.outputs[0], em.inputs["Color"])
        nt.links.new(al.outputs[0], mx.inputs[0])
        nt.links.new(tr.outputs[0], mx.inputs[1])
        nt.links.new(em.outputs[0], mx.inputs[2])
        nt.links.new(mx.outputs[0], out.inputs[0])
        return m
    # a face seen from behind is not there, as in the game
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    front = nt.nodes.new("ShaderNodeMath")
    front.operation = "SUBTRACT"
    front.inputs[0].default_value = 1.0
    nt.links.new(geo.outputs["Backfacing"], front.inputs[1])
    dif = nt.nodes.new("ShaderNodeBsdfDiffuse")
    dif.inputs["Color"].default_value = (1, 1, 1, 1)
    tr = nt.nodes.new("ShaderNodeBsdfTransparent")
    mx = nt.nodes.new("ShaderNodeMixShader")
    nt.links.new(front.outputs[0], mx.inputs[0])
    nt.links.new(tr.outputs[0], mx.inputs[1])
    nt.links.new(dif.outputs[0], mx.inputs[2])
    nt.links.new(mx.outputs[0], out.inputs[0])
    seen = nt.nodes.new("ShaderNodeVectorMath")
    seen.operation = "SCALE"
    nt.links.new(mul.outputs[0], seen.inputs[0])
    nt.links.new(front.outputs[0], seen.inputs["Scale"])
    n = nt.nodes.new("ShaderNodeOutputAOV")
    n.aov_name = "alb"
    nt.links.new(seen.outputs[0], n.inputs["Color"])
    n = nt.nodes.new("ShaderNodeOutputAOV")
    n.aov_name = "glow"
    if name == "ShedGlow":
        nt.links.new(front.outputs[0], n.inputs["Value"])
    else:
        n.inputs["Value"].default_value = 0.0
    return m


def image(path, white=False):
    if path and os.path.exists(path) and not white:
        img = bpy.data.images.load(path)
    else:
        img = bpy.data.images.new("white", 4, 4)
        img.generated_color = (0.92, 0.92, 0.92, 1.0)
    img.colorspace_settings.name = "Non-Color"
    img.alpha_mode = "CHANNEL_PACKED"
    return img


def turned(v):
    return np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)      # the game's space -> Blender's


def main():
    job = json.load(open(sys.argv[sys.argv.index("--") + 1]))
    look = LOOKS[job.get("look", "monsoon")]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    w, h = job.get("size", [960, 540])
    plain = job.get("plain", False)
    atlas = job.get("atlas", kit.OUT)
    floor = job.get("floor", os.path.normpath(os.path.join(kit.OUT, "..", "..", "Textures", "floor_concrete.png")))
    imgs = {"Shed": image(os.path.join(atlas, "shed_atlas.png"), plain), "ShedFloor": image(floor, plain),
            "ShedMarks": image(os.path.join(atlas, "shed_marks.png"))}
    imgs["ShedGlow"] = imgs["Shed"]
    mats = {k: material(k, v, k == "ShedMarks") for k, v in imgs.items()}
    solid, marks = [], []
    for p in job["pieces"]:
        r = kit.rot("y", p.get("turn", 0))
        t = np.array(p.get("at", [0, 0, 0]), float)
        for part in kit.read_glb(p["glb"]):
            P, N = part["P"] @ r.T + t, part["N"] @ r.T
            me = bpy.data.meshes.new(part["name"])
            F = part["F"]
            me.vertices.add(len(P))
            me.vertices.foreach_set("co", turned(P).astype("f4").ravel())
            me.loops.add(F.size)
            me.loops.foreach_set("vertex_index", F.astype("i4").ravel())
            me.polygons.add(len(F))
            me.polygons.foreach_set("loop_start", np.arange(0, F.size, 3, dtype="i4"))
            uv = me.uv_layers.new(name="UV")
            T = part["T"].copy()
            T[:, 1] = 1.0 - T[:, 1]
            uv.data.foreach_set("uv", T[F.ravel()].astype("f4").ravel())
            ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
            ca.data.foreach_set("color", part["C"].astype("f4").ravel())
            me.update()
            me.validate()
            me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
            me.normals_split_custom_set_from_vertices([tuple(v) for v in turned(N)])
            me.materials.append(mats[part["name"]])
            ob = bpy.data.objects.new(part["name"], me)
            sc.collection.objects.link(ob)
            (marks if part["name"] == "ShedMarks" else solid).append(ob)
            if part["name"] == "ShedGlow" or p.get("no_shadow"):
                ob.visible_shadow = False
    sd = direction(*look["sun_dir"])
    lamp = bpy.data.lights.new("sun", "SUN")
    lamp.energy = math.pi
    lamp.angle = math.radians(0.8)
    lo = bpy.data.objects.new("sun", lamp)
    from mathutils import Vector
    lo.rotation_euler = Vector((sd[0], -sd[2], sd[1])).to_track_quat("-Z", "Y").to_euler()
    sc.collection.objects.link(lo)
    if not job.get("shadows", True):
        for o in solid:
            o.visible_shadow = False
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = job.get("samples", 8)
    sc.cycles.use_adaptive_sampling = False
    sc.cycles.max_bounces = 0
    sc.cycles.transparent_max_bounces = 12
    sc.cycles.min_transparent_bounces = 12      # else thin paint comes out as dots
    sc.cycles.use_denoising = False
    sc.render.film_transparent = True
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.render.resolution_percentage = 100
    sc.render.use_persistent_data = True
    vl = sc.view_layers[0]
    vl.use_pass_normal = vl.use_pass_position = vl.use_pass_diffuse_direct = True
    for nm, ty in (("alb", "COLOR"), ("glow", "VALUE")):
        a = vl.aovs.add()
        a.name, a.type = nm, ty
    try:
        sc.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
    except (AttributeError, TypeError):
        pass
    sc.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"
    sc.render.image_settings.color_depth = "32"
    cam = bpy.data.cameras.new("c")
    co = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(co)
    sc.camera = co
    cam.sensor_fit = "VERTICAL"
    cam.clip_start, cam.clip_end = 0.05, 400
    import OpenImageIO as oiio
    os.makedirs(job["out"], exist_ok=True)

    def shoot(tag):
        path = os.path.join(job["out"], "_" + tag + ".exr")
        sc.render.filepath = path
        bpy.ops.render.render(write_still=True)
        f = oiio.ImageInput.open(path)
        names, layers, k = [], [], 0
        while f.seek_subimage(k, 0):            # one part for each pass
            sp = f.spec()
            layers.append(np.asarray(f.read_image(k, 0, 0, sp.nchannels, "float")).reshape(sp.height, sp.width, sp.nchannels))
            names += list(sp.channelnames)
            k += 1
        px = np.concatenate(layers, -1)
        if os.environ.get("SHED_DEBUG"):
            print("CHANNELS", [(n, round(float(px[..., i].max()), 3)) for i, n in enumerate(names)], flush=True)
        f.close()
        os.remove(path)

        def get(key, chans):
            return np.stack([px[..., [i for i, n in enumerate(names) if n.endswith(key + "." + c)][0]] for c in chans], -1)
        return get

    for v in job["views"]:
        eye, at = np.array(v["eye"], float), np.array(v["at"], float)
        co.location = (eye[0], -eye[2], eye[1])
        d = at - eye
        co.rotation_euler = Vector((d[0], -d[2], d[1])).to_track_quat("-Z", "Y").to_euler()
        cam.angle_y = math.radians(v.get("fov", 60))
        for o in marks:
            o.hide_render = True
        for o in solid:
            o.is_holdout = False
        g = shoot("a")
        rgba = g("Combined", "RGBA")
        cover = np.clip(rgba[..., 3:], 0, 1)
        safe = np.maximum(cover, 1e-4)
        alb, nrm, pos = g("alb", "RGB") / safe, g("Normal", "XYZ"), g("Position", "XYZ") / safe
        glow = g("glow", "X") / safe
        sun = g("Diffuse Direct", "RGB")[..., :1] / safe
        nrm = np.stack([nrm[..., 0], nrm[..., 2], -nrm[..., 1]], -1)
        nrm /= np.maximum(np.linalg.norm(nrm, axis=-1, keepdims=True), 1e-6)
        pos = np.stack([pos[..., 0], pos[..., 2], -pos[..., 1]], -1)
        layer = np.zeros(rgba.shape)
        if marks:
            for o in marks:
                o.hide_render = False
            for o in solid:
                o.is_holdout = True
            layer = shoot("m")("Combined", "RGBA")
        L = np.array
        dist = np.linalg.norm(pos - eye, axis=-1, keepdims=True)
        t = np.clip((dist - look["f0"]) / (look["f1"] - look["f0"]), 0, 1)
        fog = t * t * (3 - 2 * t) * look["fd"]
        fogc = np.where(L(look["fog"]) < 0.04045, L(look["fog"]) / 12.92, ((L(look["fog"]) + 0.055) / 1.055) ** 2.4)
        y = nrm[..., 1:2]
        amb = np.where(y < 0, L(look["amb0"]) + (L(look["below1"]) + L(look["below2"]) * y) * y,
                       L(look["amb0"]) + (L(look["above1"]) + L(look["above2"]) * y) * y)
        fd = -direction(*look["fill_dir"])
        fill = np.maximum(nrm @ fd, 0)[..., None] * L(look["fill"]) * look["fill_e"]
        sunl = np.maximum(sun, 0) * L(look["sun"]) * look["sun_e"]

        def buffer(albedo_srgb, lit):
            a = to_linear(np.clip(albedo_srgb, 0, 4))
            base = np.where(lit > 0.5, a * (amb + fill), a)
            s = np.where(lit > 0.5, a * sunl, 0)
            if job.get("shadows", True):
                return to_srgb(base * (1 - fog) + fogc * fog) + to_srgb(s * (1 - fog))
            return np.minimum(to_srgb((base + s) * (1 - fog) + fogc * fog), 1.0)

        buf = buffer(alb * np.where(glow > 0.5, job.get("glow", 1.25), 1.0), 1.0 - glow)
        ma = np.clip(layer[..., 3:], 0, 1)
        mb = buffer(layer[..., :3] / np.maximum(ma, 1e-4), np.ones_like(ma))
        buf = buf * (1 - ma) + mb * ma
        # the sky behind the open sides
        ys, xs = np.mgrid[0:h, 0:w]
        fy = math.tan(math.radians(v.get("fov", 60)) / 2)
        f = kit.unit(d)
        rt = kit.unit(np.cross(f, [0, 1, 0]))
        up = np.cross(rt, f)
        ray = f + rt * ((xs + 0.5) / w * 2 - 1)[..., None] * fy * w / h - up * ((ys + 0.5) / h * 2 - 1)[..., None] * fy
        ray /= np.linalg.norm(ray, axis=-1, keepdims=True)
        k = np.clip(ray[..., 1:2], 0, 1) ** 0.5
        sky = to_srgb(to_linear(L(look["sky"][1]) * (1 - k) + L(look["sky"][0]) * k))
        buf = buf * cover + sky * (1 - cover)
        pic = post(buf, look)
        from PIL import Image
        Image.fromarray((pic * 255 + 0.5).astype("u1")).save(os.path.join(job["out"], v["name"] + ".png"))
        print("PIC", v["name"], flush=True)


main()

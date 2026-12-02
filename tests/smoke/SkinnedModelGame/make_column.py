#!/usr/bin/env python3
"""Writes Content/column.dae and Content/checker.png: a test model for skinned animation (a
square column 30 units tall with two bones, the upper one bending 60 degrees over a second in
the clip "Take 001") in Collada, which MonoGame's importer (Assimp) reads with skin and
animation. The XNA samples' dude.fbx is FBX 6.1, which MonoGame 3.8 cannot import.

  python3 make_column.py
"""
import math
import os
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SEG, H, R = 12, 30.0, 3.0


def mat(m):
    return " ".join("%g" % v for row in m for v in row)


def translate(x, y, z):
    return [[1, 0, 0, x], [0, 1, 0, y], [0, 0, 1, z], [0, 0, 0, 1]]


def rot_z(deg, ty):
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    return [[c, -s, 0, 0], [s, c, 0, ty], [0, 0, 1, 0], [0, 0, 0, 1]]


def main():
    pos, nrm, uv, joints, weights, tris = [], [], [], [], [], []
    corners = [(-R, -R), (R, -R), (R, R), (-R, R)]
    for face in range(4):
        (ax, az), (bx, bz) = corners[face], corners[(face + 1) % 4]
        nx, nz = ax + bx, az + bz
        ln = math.hypot(nx, nz)
        base = len(pos)
        for s in range(SEG + 1):
            y = H * s / SEG
            w1 = min(max((y - H / 3) / (H / 3), 0.0), 1.0)
            for k, (cx, cz) in enumerate(((ax, az), (bx, bz))):
                pos.append((cx, y, cz))
                nrm.append((nx / ln, 0, nz / ln))
                uv.append((k, 2 * y / H))
                weights.append((1 - w1, w1))
        for s in range(SEG):
            b = base + s * 2
            tris += [b, b + 1, b + 3, b, b + 3, b + 2]
    n = len(pos)
    wlist = []
    vcount, v = [], []
    for i, (w0, w1) in enumerate(weights):
        pairs = [(j, w) for j, w in ((0, w0), (1, w1)) if w > 0]
        vcount.append(len(pairs))
        for j, w in pairs:
            v += [j, len(wlist)]
            wlist.append(w)
    tri_idx = " ".join("%d %d %d" % (t, t, t) for t in tris)
    bind_inv = [translate(0, 0, 0), translate(0, -H / 2, 0)]
    # baked at 30 keys a second, as exporters do: XNA's AnimationPlayer does not interpolate
    times = [i / 30.0 for i in range(31)]
    keys = [rot_z(60.0 * t, H / 2) for t in times]
    doc = f'''<?xml version="1.0" encoding="utf-8"?>
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
  <asset><unit name="meter" meter="1"/><up_axis>Y_UP</up_axis></asset>
  <library_images><image id="checker"><init_from>checker.png</init_from></image></library_images>
  <library_effects><effect id="fx"><profile_COMMON>
    <newparam sid="surf"><surface type="2D"><init_from>checker</init_from></surface></newparam>
    <newparam sid="samp"><sampler2D><source>surf</source></sampler2D></newparam>
    <technique sid="common"><phong><diffuse><texture texture="samp" texcoord="UV"/></diffuse></phong></technique>
  </profile_COMMON></effect></library_effects>
  <library_materials><material id="mat"><instance_effect url="#fx"/></material></library_materials>
  <library_geometries><geometry id="mesh"><mesh>
    <source id="p"><float_array id="pa" count="{n*3}">{" ".join("%g %g %g" % p for p in pos)}</float_array>
      <technique_common><accessor source="#pa" count="{n}" stride="3"><param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/></accessor></technique_common></source>
    <source id="n"><float_array id="na" count="{n*3}">{" ".join("%g %g %g" % p for p in nrm)}</float_array>
      <technique_common><accessor source="#na" count="{n}" stride="3"><param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/></accessor></technique_common></source>
    <source id="t"><float_array id="ta" count="{n*2}">{" ".join("%g %g" % p for p in uv)}</float_array>
      <technique_common><accessor source="#ta" count="{n}" stride="2"><param name="S" type="float"/><param name="T" type="float"/></accessor></technique_common></source>
    <vertices id="v"><input semantic="POSITION" source="#p"/></vertices>
    <triangles material="m" count="{len(tris)//3}">
      <input semantic="VERTEX" source="#v" offset="0"/><input semantic="NORMAL" source="#n" offset="1"/><input semantic="TEXCOORD" source="#t" offset="2" set="0"/>
      <p>{tri_idx}</p></triangles>
  </mesh></geometry></library_geometries>
  <library_controllers><controller id="skin"><skin source="#mesh">
    <bind_shape_matrix>{mat(translate(0, 0, 0))}</bind_shape_matrix>
    <source id="j"><Name_array id="ja" count="2">Bone0 Bone1</Name_array>
      <technique_common><accessor source="#ja" count="2"><param name="JOINT" type="name"/></accessor></technique_common></source>
    <source id="ib"><float_array id="iba" count="32">{mat(bind_inv[0])} {mat(bind_inv[1])}</float_array>
      <technique_common><accessor source="#iba" count="2" stride="16"><param name="TRANSFORM" type="float4x4"/></accessor></technique_common></source>
    <source id="w"><float_array id="wa" count="{len(wlist)}">{" ".join("%g" % x for x in wlist)}</float_array>
      <technique_common><accessor source="#wa" count="{len(wlist)}"><param name="WEIGHT" type="float"/></accessor></technique_common></source>
    <joints><input semantic="JOINT" source="#j"/><input semantic="INV_BIND_MATRIX" source="#ib"/></joints>
    <vertex_weights count="{n}"><input semantic="JOINT" source="#j" offset="0"/><input semantic="WEIGHT" source="#w" offset="1"/>
      <vcount>{" ".join(map(str, vcount))}</vcount><v>{" ".join(map(str, v))}</v></vertex_weights>
  </skin></controller></library_controllers>
  <library_animations><animation id="bend">
    <source id="at"><float_array id="ata" count="{len(times)}">{" ".join("%g" % t for t in times)}</float_array>
      <technique_common><accessor source="#ata" count="{len(times)}"><param name="TIME" type="float"/></accessor></technique_common></source>
    <source id="ao"><float_array id="aoa" count="{16 * len(times)}">{" ".join(mat(k) for k in keys)}</float_array>
      <technique_common><accessor source="#aoa" count="{len(times)}" stride="16"><param name="TRANSFORM" type="float4x4"/></accessor></technique_common></source>
    <source id="ai"><Name_array id="aia" count="{len(times)}">{" ".join(["LINEAR"] * len(times))}</Name_array>
      <technique_common><accessor source="#aia" count="{len(times)}"><param name="INTERPOLATION" type="name"/></accessor></technique_common></source>
    <sampler id="as"><input semantic="INPUT" source="#at"/><input semantic="OUTPUT" source="#ao"/><input semantic="INTERPOLATION" source="#ai"/></sampler>
    <channel source="#as" target="Bone1/transform"/>
  </animation></library_animations>
  <library_animation_clips><animation_clip id="Take 001" name="Take 001" start="0" end="1"><instance_animation url="#bend"/></animation_clip></library_animation_clips>
  <library_visual_scenes><visual_scene id="scene">
    <node id="Bone0" name="Bone0" sid="Bone0" type="JOINT"><matrix sid="transform">{mat(translate(0, 0, 0))}</matrix>
      <node id="Bone1" name="Bone1" sid="Bone1" type="JOINT"><matrix sid="transform">{mat(translate(0, H / 2, 0))}</matrix></node>
    </node>
    <node id="Column" name="Column"><instance_controller url="#skin"><skeleton>#Bone0</skeleton>
      <bind_material><technique_common><instance_material symbol="m" target="#mat"><bind_vertex_input semantic="UV" input_semantic="TEXCOORD" input_set="0"/></instance_material></technique_common></bind_material>
    </instance_controller></node>
  </visual_scene></library_visual_scenes>
  <scene><instance_visual_scene url="#scene"/></scene>
</COLLADA>
'''
    open(os.path.join(HERE, "Content", "column.dae"), "w").write(doc)
    img = Image.new("RGB", (64, 64))
    for y in range(64):
        for x in range(64):
            img.putpixel((x, y), (230, 200, 150) if ((x // 16) + (y // 16)) % 2 == 0 else (90, 140, 220))
    img.save(os.path.join(HERE, "Content", "checker.png"))


if __name__ == "__main__":
    main()

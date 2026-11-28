# Converteste seturile ambientCG (2K JPG) in formatul hartii: <Set>_A.jpg (culoare, cu AO), <Set>_N.jpg (normal
# OpenGL, copiat), <Set>_M.png (R = metalic, A = luciu = 1 - rugozitate, 1024 px).
# Culoarea e adusa la luminozitatea medie a texturii procedurale vechi (materialele au nuanta din generator).
# Ruleaza: blender -b --factory-startup --python k17_cc0_textures.py -- <zip-uri dezarhivate> <iesire> <Assets/_Project/Art/Textures/K17>
# <raw>/<AssetId>/ contine fisierele din arhiva 2K-JPG de pe ambientCG (https://ambientcg.com/get?file=<AssetId>_2K-JPG.zip).
import os
import shutil
import sys

import bpy
import numpy as np

raw, out, k17 = sys.argv[sys.argv.index("--") + 1:][:3]

# seturi trecute in gri (nuanta vine din materialul hartii) si luciu redus
DESATURATE = {"PaintedMetal"}
SMOOTHNESS = {"LabTiles": 0.7, "PaintedMetal": 0.85}

SETS = {
    "Concrete": "Concrete030",
    "ConcreteDark": "Concrete031",
    "ConcreteFloor": "Concrete042A",
    "Asphalt": "Road012A",
    "Gravel": "Gravel040",
    "CheckerPlate": "DiamondPlate001",
    "Steel": "Metal032",
    "PaintedMetal": "PaintedMetal004",
    "Plaster": "Plaster002",
    "Wood": "Planks023A",
    "LabTiles": "Tiles107",
}


def load(path, colorspace):
    img = bpy.data.images.load(path, check_existing=False)
    img.colorspace_settings.name = colorspace
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4), w, h


def save(px, w, h, path, fmt, colorspace):
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = colorspace
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = fmt
    img.save()
    bpy.data.images.remove(img)


def find(folder, suffix):
    for name in os.listdir(folder):
        if name.endswith(suffix):
            return os.path.join(folder, name)
    return None


for set_name, asset in SETS.items():
    folder = os.path.join(raw, asset)

    color, w, h = load(find(folder, "_Color.jpg"), "sRGB")
    ao_path = find(folder, "_AmbientOcclusion.jpg")
    if ao_path:
        ao, _, _ = load(ao_path, "Non-Color")
        color[..., :3] *= 1.0 - 0.6 * (1.0 - ao[..., :1])

    # luminozitatea medie ca la textura veche (pixels din Blender sunt liniare)
    old_path = os.path.join(k17, f"{set_name}_A.png")
    gain = 1.0
    if os.path.exists(old_path):
        old, _, _ = load(old_path, "sRGB")
        gain = float(old[..., :3].mean() / max(1e-4, color[..., :3].mean()))
        gain = min(max(gain, 0.6), 2.2)
    if set_name in DESATURATE:
        luma = color[..., 0] * 0.2126 + color[..., 1] * 0.7152 + color[..., 2] * 0.0722
        color[..., 0] = color[..., 1] = color[..., 2] = luma
        if os.path.exists(old_path):
            gain = min(max(float(old[..., :3].mean() / max(1e-4, luma.mean())), 0.6), 3.0)
    color[..., :3] = np.clip(color[..., :3] * gain, 0.0, 1.0)
    color[..., 3] = 1.0
    save(color, w, h, os.path.join(out, f"{set_name}_A.jpg"), "JPEG", "sRGB")

    shutil.copyfile(find(folder, "_NormalGL.jpg"), os.path.join(out, f"{set_name}_N.jpg"))

    rough, rw, rh = load(find(folder, "_Roughness.jpg"), "Non-Color")
    metal_path = find(folder, "_Metalness.jpg")
    metal = load(metal_path, "Non-Color")[0][..., 0] if metal_path else np.zeros((rh, rw), dtype=np.float32)
    mask = np.zeros((rh, rw, 4), dtype=np.float32)
    mask[..., 0] = metal
    mask[..., 3] = np.clip((1.0 - rough[..., 0]) * SMOOTHNESS.get(set_name, 1.0), 0.0, 1.0)
    m_path = os.path.join(out, f"{set_name}_M.png")
    save(mask, rw, rh, m_path, "PNG", "Non-Color")
    small = bpy.data.images.load(m_path, check_existing=False)
    small.colorspace_settings.name = "Non-Color"
    small.scale(1024, 1024)
    small.save()
    bpy.data.images.remove(small)

    print(f"{set_name}: {asset} {w}x{h} gain={gain:.2f} ao={'da' if ao_path else 'nu'} metal={'da' if metal_path else 'nu'}")

import bpy, os, sys
a = sys.argv[sys.argv.index("--") + 1:]
src, dst = a[0], a[1]
os.makedirs(dst, exist_ok=True)
for f in sorted(os.listdir(src)):
    if not f.startswith(("ea_", "sel_", "m16_")) or not f.endswith(".png"):
        continue
    img = bpy.data.images.load(os.path.join(src, f))
    img.file_format = "JPEG"
    s = bpy.context.scene
    s.render.image_settings.file_format = "JPEG"
    s.render.image_settings.quality = 90
    img.save_render(os.path.join(dst, f[:-4] + ".jpg"), scene=s)
    bpy.data.images.remove(img)
print("converted")

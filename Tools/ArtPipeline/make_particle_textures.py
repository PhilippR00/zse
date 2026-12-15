"""Generates crisp soft-alpha particle textures for URP Particles/Unlit (Zero hard squares!)."""
import os
import numpy as np
from PIL import Image

out_dir = "C:/Atlas/code/zse/Assets/_Project/Art/Textures"
os.makedirs(out_dir, exist_ok=True)

# 1. Soft radial smoke / flare glow puff (256x256 RGBA)
n = 256
y, x = np.mgrid[-1:1:complex(0, n), -1:1:complex(0, n)]
r = np.sqrt(x * x + y * y)
# Smooth wispy falloff
alpha = np.clip(1.0 - r, 0.0, 1.0) ** 2.2
# Subtle organic cloud variation
ang = np.arctan2(y, x)
wisp = 0.88 + 0.12 * np.sin(ang * 3.0 + r * 4.0) * np.cos(ang * 5.0 - r * 3.0)
alpha = np.clip(alpha * wisp, 0.0, 1.0)
smoke = np.zeros((n, n, 4), dtype=np.uint8)
smoke[:, :, 0] = 255
smoke[:, :, 1] = 255
smoke[:, :, 2] = 255
smoke[:, :, 3] = (alpha * 255).astype(np.uint8)
Image.fromarray(smoke, mode="RGBA").save(os.path.join(out_dir, "T_Particle_SoftSmoke.png"))

# 2. Crisp stylized late-autumn leaf silhouette with alpha (128x128 RGBA)
m = 128
yy, xx = np.mgrid[-1:1:complex(0, m), -1:1:complex(0, m)]
# Pointed oval leaf equation
leaf_mask = ((xx * 1.55) ** 2 + (yy * 1.05) ** 2) < (0.85 - 0.18 * np.abs(yy))
# Soft anti-aliased edge
dist = np.sqrt((xx * 1.55) ** 2 + (yy * 1.05) ** 2) - (0.82 - 0.16 * np.abs(yy))
leaf_alpha = np.clip(1.0 - dist * 10.0, 0.0, 1.0)
# Subtle warm leaf shading (vein darker, tip brighter)
vein = np.exp(-np.abs(xx) * 18.0) * 0.15
shade = np.clip(0.85 + 0.15 * yy - vein, 0.5, 1.0)
leaf = np.zeros((m, m, 4), dtype=np.uint8)
leaf[:, :, 0] = np.clip(shade * 245, 0, 255).astype(np.uint8)
leaf[:, :, 1] = np.clip(shade * 195, 0, 255).astype(np.uint8)
leaf[:, :, 2] = np.clip(shade * 125, 0, 255).astype(np.uint8)
leaf[:, :, 3] = (leaf_alpha * 255).astype(np.uint8)
Image.fromarray(leaf, mode="RGBA").save(os.path.join(out_dir, "T_Particle_AutumnLeaf.png"))
print("[OK] Particle alpha textures generated.")

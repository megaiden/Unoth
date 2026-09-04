"""Basic crop/trim pass for the generated placeholder enemy sheet."""
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/Art/Enemies/Placeholders/EnemyPlaceholderSheet.png"
OUTPUT = ROOT / "Assets/Resources/EnemyPlaceholders"
OUTPUT.mkdir(parents=True, exist_ok=True)

regions = {
    "GoblinSword": (0, 0, 365, 724),
    "GoblinBow": (365, 0, 715, 724),
    "GoblinStaff": (715, 0, 1070, 724),
    "Cyclops": (1040, 0, 1695, 724),
    "SpikesDemon": (1680, 0, 2172, 724),
}

sheet = Image.open(SOURCE).convert("RGBA")
for name, box in regions.items():
    sprite = sheet.crop(box)
    alpha_box = sprite.getchannel("A").getbbox()
    if alpha_box:
        sprite = sprite.crop(alpha_box)
    sprite.save(OUTPUT / f"{name}.png")

projectile_sheet = Image.open(
    ROOT / "Assets/Art/Enemies/Placeholders/ProjectilePlaceholderSheet.png"
).convert("RGBA")
projectile_output = ROOT / "Assets/Resources/EnemyProjectiles"
projectile_output.mkdir(parents=True, exist_ok=True)
projectile_regions = {
    "WebProjectile": (0, 0, 724, 724),
    "ArrowProjectile": (724, 0, 1448, 724),
    "MagicProjectile": (1448, 0, 2172, 724),
}
for name, box in projectile_regions.items():
    sprite = projectile_sheet.crop(box)
    alpha_box = sprite.getchannel("A").getbbox()
    if alpha_box:
        sprite = sprite.crop(alpha_box)
    sprite.save(projectile_output / f"{name}.png")

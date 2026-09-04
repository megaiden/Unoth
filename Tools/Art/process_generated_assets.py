from pathlib import Path
from PIL import Image


ROOT = Path(__file__).resolve().parents[2]


def isolate_cell(source, box, target_size, content_size):
    cell = source.crop(box)
    alpha_box = cell.getchannel("A").getbbox()
    if alpha_box is None:
        return Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))

    content = cell.crop(alpha_box)
    scale = min(content_size / content.width, content_size / content.height)
    scaled_size = (
        max(1, round(content.width * scale)),
        max(1, round(content.height * scale)),
    )
    content = content.resize(scaled_size, Image.Resampling.NEAREST)
    output = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    output.alpha_composite(
        content,
        ((target_size - content.width) // 2, (target_size - content.height) // 2),
    )
    return output


def split_grid(source_path, destination, names, columns, rows, target_size, content_size):
    source = Image.open(source_path).convert("RGBA")
    cell_width = source.width // columns
    cell_height = source.height // rows
    destination.mkdir(parents=True, exist_ok=True)

    for index, name in enumerate(names):
        column = index % columns
        row = index // columns
        box = (
            column * cell_width,
            row * cell_height,
            (column + 1) * cell_width,
            (row + 1) * cell_height,
        )
        isolate_cell(source, box, target_size, content_size).save(destination / f"{name}.png")


split_grid(
    ROOT / "Assets/Resources/Inventory/Icons/Source_ItemIcons.png",
    ROOT / "Assets/Resources/Inventory/Icons",
    ["DungeonKey", "Backpack", "SmallHealthPotion", "LargeHealthPotion"],
    2,
    2,
    64,
    54,
)

split_grid(
    ROOT / "Assets/Art/Enemies/Spider/Source_SpiderSheet.png",
    ROOT / "Assets/Art/Enemies/Spider",
    [
        "Spider_Patrol_0", "Spider_Patrol_1", "Spider_Patrol_2", "Spider_Patrol_3",
        "Spider_Chase_0", "Spider_Chase_1", "Spider_Chase_2", "Spider_Chase_3",
        "Spider_Attack_0", "Spider_Attack_1", "Spider_Attack_2", "Spider_Attack_3",
        "Spider_Death_0", "Spider_Death_1", "Spider_Death_2", "Spider_Death_3",
    ],
    4,
    4,
    64,
    56,
)

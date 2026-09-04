"""Generate the three visual damage meshes for Orgate's BreakableWall.

The source FBX contains five disconnected horizontal wooden planks.  This tool
reads that geometry directly, preserves its UVs and polygon normals, applies the
source FBX's -90 degree X geometric rotation, and exports three deterministic
OBJ variants.  No third-party model or texture is used.
"""

from __future__ import annotations

import math
import struct
import zlib
from dataclasses import dataclass
from pathlib import Path
from typing import BinaryIO, Iterable


PROJECT_ROOT = Path(__file__).resolve().parents[2]
SOURCE_FBX = (
    PROJECT_ROOT
    / "Assets"
    / "ZerinLabs_enviroKit_RetroBundleDungeons"
    / "Meshes"
    / "Meshes_sewers"
    / "deco_sewers_woodenFence_longBig.FBX"
)
OUTPUT_DIRECTORY = PROJECT_ROOT / "Assets" / "Resources" / "BreakableWall"


@dataclass
class FbxNode:
    name: str
    properties: list[object]
    children: list["FbxNode"]


@dataclass(frozen=True)
class PlankTransform:
    angle_degrees: float = 0.0
    horizontal_offset: float = 0.0
    depth_offset: float = 0.0
    vertical_offset: float = 0.0
    horizontal_scale: float = 1.0
    vertical_scale: float = 1.0
    depth_scale: float = 1.0


class BinaryFbxReader:
    def __init__(self, stream: BinaryIO):
        self.stream = stream
        magic = stream.read(23)
        if magic != b"Kaydara FBX Binary  \x00\x1a\x00":
            raise ValueError("Only binary FBX files are supported.")

        self.version = struct.unpack("<I", stream.read(4))[0]
        self.uses_wide_offsets = self.version >= 7500
        self.null_record_size = 25 if self.uses_wide_offsets else 13

    def read_all(self) -> list[FbxNode]:
        nodes: list[FbxNode] = []
        while True:
            node = self._read_node()
            if node is None:
                return nodes
            nodes.append(node)

    def _read_node(self) -> FbxNode | None:
        if self.uses_wide_offsets:
            end_offset, property_count, _ = struct.unpack(
                "<QQQ", self.stream.read(24)
            )
        else:
            end_offset, property_count, _ = struct.unpack(
                "<III", self.stream.read(12)
            )

        name_length = struct.unpack("<B", self.stream.read(1))[0]
        if end_offset == 0:
            return None

        name = self.stream.read(name_length).decode("utf-8", "replace")
        properties = [self._read_property() for _ in range(property_count)]
        children: list[FbxNode] = []

        while self.stream.tell() < end_offset - self.null_record_size:
            child = self._read_node()
            if child is None:
                break
            children.append(child)

        self.stream.seek(end_offset)
        return FbxNode(name, properties, children)

    def _read_property(self) -> object:
        property_type = self.stream.read(1).decode("ascii")
        scalar_types = {
            "Y": ("h", 2),
            "C": ("B", 1),
            "I": ("i", 4),
            "F": ("f", 4),
            "D": ("d", 8),
            "L": ("q", 8),
        }

        if property_type in scalar_types:
            format_code, byte_count = scalar_types[property_type]
            value = struct.unpack(
                "<" + format_code, self.stream.read(byte_count)
            )[0]
            return bool(value) if property_type == "C" else value

        if property_type in "fdlib":
            length, encoding, compressed_length = struct.unpack(
                "<III", self.stream.read(12)
            )
            raw_data = self.stream.read(compressed_length)
            if encoding == 1:
                raw_data = zlib.decompress(raw_data)
            elif encoding != 0:
                raise ValueError(f"Unknown FBX array encoding: {encoding}")

            format_code = {
                "f": "f",
                "d": "d",
                "l": "q",
                "i": "i",
                "b": "b",
            }[property_type]
            return list(struct.unpack("<" + format_code * length, raw_data))

        if property_type in "SR":
            length = struct.unpack("<I", self.stream.read(4))[0]
            raw_data = self.stream.read(length)
            if property_type == "S":
                return raw_data.decode("utf-8", "replace")
            return raw_data

        raise ValueError(f"Unsupported FBX property type: {property_type}")


def walk_nodes(nodes: Iterable[FbxNode]) -> Iterable[FbxNode]:
    for node in nodes:
        yield node
        yield from walk_nodes(node.children)


def child_array(node: FbxNode, name: str) -> list[float] | list[int]:
    child = next(child for child in node.children if child.name == name)
    value = child.properties[0]
    if not isinstance(value, list):
        raise ValueError(f"FBX node {name} is not an array.")
    return value


def child_string(node: FbxNode, name: str) -> str:
    child = next(child for child in node.children if child.name == name)
    value = child.properties[0]
    if not isinstance(value, str):
        raise ValueError(f"FBX node {name} is not a string.")
    return value


def decode_polygons(indices: list[int]) -> tuple[list[list[int]], list[list[int]]]:
    polygons: list[list[int]] = []
    polygon_vertex_offsets: list[list[int]] = []
    polygon: list[int] = []
    offsets: list[int] = []

    for offset, encoded_index in enumerate(indices):
        polygon.append(~encoded_index if encoded_index < 0 else encoded_index)
        offsets.append(offset)
        if encoded_index < 0:
            polygons.append(polygon)
            polygon_vertex_offsets.append(offsets)
            polygon = []
            offsets = []

    if polygon:
        raise ValueError("FBX polygon index array ended without a terminator.")

    return polygons, polygon_vertex_offsets


def find_components(vertex_count: int, polygons: list[list[int]]) -> list[list[int]]:
    adjacency = [set() for _ in range(vertex_count)]
    for polygon in polygons:
        for vertex_index in polygon:
            adjacency[vertex_index].update(polygon)

    visited: set[int] = set()
    components: list[list[int]] = []
    for start_index in range(vertex_count):
        if start_index in visited:
            continue

        component: list[int] = []
        pending = [start_index]
        visited.add(start_index)
        while pending:
            vertex_index = pending.pop()
            component.append(vertex_index)
            for neighbour in adjacency[vertex_index]:
                if neighbour not in visited:
                    visited.add(neighbour)
                    pending.append(neighbour)
        components.append(component)

    return components


def vector_bounds(
    vertices: list[tuple[float, float, float]], indices: list[int]
) -> tuple[list[float], list[float]]:
    minimum = [min(vertices[index][axis] for index in indices) for axis in range(3)]
    maximum = [max(vertices[index][axis] for index in indices) for axis in range(3)]
    return minimum, maximum


def transform_vector(
    vector: tuple[float, float, float],
    centre: tuple[float, float, float],
    transform: PlankTransform,
    horizontal_axis: int,
    depth_axis: int,
    vertical_axis: int,
    is_normal: bool,
) -> tuple[float, float, float]:
    result = list(vector)
    angle = math.radians(transform.angle_degrees)
    cosine = math.cos(angle)
    sine = math.sin(angle)

    if is_normal:
        horizontal = vector[horizontal_axis] / transform.horizontal_scale
        vertical = vector[vertical_axis] / transform.vertical_scale
        depth = vector[depth_axis] / transform.depth_scale
    else:
        horizontal = (
            vector[horizontal_axis] - centre[horizontal_axis]
        ) * transform.horizontal_scale
        vertical = (
            vector[vertical_axis] - centre[vertical_axis]
        ) * transform.vertical_scale
        depth = (
            vector[depth_axis] - centre[depth_axis]
        ) * transform.depth_scale

    rotated_horizontal = cosine * horizontal - sine * vertical
    rotated_vertical = sine * horizontal + cosine * vertical

    if is_normal:
        result[horizontal_axis] = rotated_horizontal
        result[vertical_axis] = rotated_vertical
        result[depth_axis] = depth
        magnitude = math.sqrt(sum(value * value for value in result))
        if magnitude > 0.0:
            result = [value / magnitude for value in result]
    else:
        result[horizontal_axis] = (
            centre[horizontal_axis]
            + rotated_horizontal
            + transform.horizontal_offset
        )
        result[vertical_axis] = (
            centre[vertical_axis]
            + rotated_vertical
            + transform.vertical_offset
        )
        result[depth_axis] = (
            centre[depth_axis] + depth + transform.depth_offset
        )

    return result[0], result[1], result[2]


def apply_source_geometric_rotation(
    vector: tuple[float, float, float]
) -> tuple[float, float, float]:
    """Match the -90 degree X GeometricRotation stored in the source FBX.

    Unity applies this FBX-only transform while importing the original mesh.
    OBJ has no equivalent model metadata, so it must be baked into both vertex
    positions and normals or replacement meshes appear lying on the floor.
    """
    x, y, z = vector
    return x, z, -y


def write_obj(
    path: Path,
    object_name: str,
    vertices: list[tuple[float, float, float]],
    polygons: list[list[int]],
    polygon_vertex_offsets: list[list[int]],
    normals: list[tuple[float, float, float]],
    uvs: list[tuple[float, float]],
    uv_indices: list[int],
    component_for_vertex: list[int],
    component_centres: list[tuple[float, float, float]],
    transforms: dict[int, PlankTransform],
    horizontal_axis: int,
    depth_axis: int,
    vertical_axis: int,
) -> None:
    transformed_vertices = []
    for vertex_index, vertex in enumerate(vertices):
        component_index = component_for_vertex[vertex_index]
        transformed_vertices.append(
            transform_vector(
                vertex,
                component_centres[component_index],
                transforms.get(component_index, PlankTransform()),
                horizontal_axis,
                depth_axis,
                vertical_axis,
                False,
            )
        )

    transformed_normals = []
    for polygon, offsets in zip(polygons, polygon_vertex_offsets):
        for vertex_index, offset in zip(polygon, offsets):
            component_index = component_for_vertex[vertex_index]
            transformed_normals.append(
                transform_vector(
                    normals[offset],
                    (0.0, 0.0, 0.0),
                    transforms.get(component_index, PlankTransform()),
                    horizontal_axis,
                    depth_axis,
                    vertical_axis,
                    True,
                )
            )

    transformed_vertices = [
        apply_source_geometric_rotation(vertex)
        for vertex in transformed_vertices
    ]
    transformed_normals = [
        apply_source_geometric_rotation(normal)
        for normal in transformed_normals
    ]

    lines = [
        "# Generated from the existing Unoth wooden wall FBX.",
        f"o {object_name}",
    ]
    lines.extend(f"v {x:.7f} {y:.7f} {z:.7f}" for x, y, z in transformed_vertices)
    lines.extend(f"vt {u:.7f} {v:.7f}" for u, v in uvs)
    lines.extend(f"vn {x:.7f} {y:.7f} {z:.7f}" for x, y, z in transformed_normals)
    lines.append("s off")

    normal_index = 1
    for polygon, offsets in zip(polygons, polygon_vertex_offsets):
        face_vertices = []
        for vertex_index, offset in zip(polygon, offsets):
            uv_index = uv_indices[offset] + 1
            face_vertices.append(f"{vertex_index + 1}/{uv_index}/{normal_index}")
            normal_index += 1
        lines.append("f " + " ".join(face_vertices))

    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")

    minimum = [min(vertex[axis] for vertex in transformed_vertices) for axis in range(3)]
    maximum = [max(vertex[axis] for vertex in transformed_vertices) for axis in range(3)]
    print(
        f"{path}: {len(transformed_vertices)} vertices, {len(polygons)} polygons, "
        f"bounds min={tuple(round(value, 3) for value in minimum)} "
        f"max={tuple(round(value, 3) for value in maximum)}"
    )


def main() -> None:
    with SOURCE_FBX.open("rb") as stream:
        roots = BinaryFbxReader(stream).read_all()

    geometry = next(
        node
        for node in walk_nodes(roots)
        if node.name == "Geometry" and len(node.properties) >= 3 and node.properties[2] == "Mesh"
    )

    raw_vertices = child_array(geometry, "Vertices")
    vertices = list(zip(raw_vertices[0::3], raw_vertices[1::3], raw_vertices[2::3]))
    polygons, polygon_vertex_offsets = decode_polygons(
        child_array(geometry, "PolygonVertexIndex")
    )

    normal_layer = next(
        child for child in geometry.children if child.name == "LayerElementNormal"
    )
    if child_string(normal_layer, "MappingInformationType") != "ByPolygonVertex":
        raise ValueError("Expected polygon-vertex normals in the source FBX.")
    raw_normals = child_array(normal_layer, "Normals")
    normals = list(zip(raw_normals[0::3], raw_normals[1::3], raw_normals[2::3]))

    uv_layer = next(
        child for child in geometry.children if child.name == "LayerElementUV"
    )
    if child_string(uv_layer, "MappingInformationType") != "ByPolygonVertex":
        raise ValueError("Expected polygon-vertex UVs in the source FBX.")
    raw_uvs = child_array(uv_layer, "UV")
    uvs = list(zip(raw_uvs[0::2], raw_uvs[1::2]))
    uv_indices = child_array(uv_layer, "UVIndex")

    components = find_components(len(vertices), polygons)
    if len(components) != 5:
        raise ValueError(f"Expected five wooden planks, found {len(components)}.")

    full_minimum, full_maximum = vector_bounds(vertices, list(range(len(vertices))))
    axis_sizes = [full_maximum[axis] - full_minimum[axis] for axis in range(3)]
    depth_axis = min(range(3), key=lambda axis: axis_sizes[axis])
    horizontal_axis = max(range(3), key=lambda axis: axis_sizes[axis])
    vertical_axis = next(
        axis for axis in range(3) if axis not in (depth_axis, horizontal_axis)
    )

    component_centres: list[tuple[float, float, float]] = []
    for component in components:
        minimum, maximum = vector_bounds(vertices, component)
        component_centres.append(
            tuple((minimum[axis] + maximum[axis]) * 0.5 for axis in range(3))
        )

    vertical_order = sorted(
        range(len(components)), key=lambda index: component_centres[index][vertical_axis]
    )
    rank_to_component = {
        rank: component_index for rank, component_index in enumerate(vertical_order)
    }

    component_for_vertex = [0] * len(vertices)
    for component_index, component in enumerate(components):
        for vertex_index in component:
            component_for_vertex[vertex_index] = component_index

    state_transforms = {
        "BreakableWall_Damaged_01": {
            rank_to_component[2]: PlankTransform(
                angle_degrees=4.5,
                horizontal_offset=0.05,
                depth_offset=-0.025,
                vertical_offset=-0.045,
            ),
            rank_to_component[3]: PlankTransform(
                angle_degrees=-2.5,
                horizontal_offset=-0.035,
                depth_offset=0.02,
                vertical_offset=0.015,
            ),
        },
        "BreakableWall_Damaged_02": {
            rank_to_component[1]: PlankTransform(
                angle_degrees=-6.5,
                horizontal_offset=-0.08,
                depth_offset=-0.035,
                vertical_offset=-0.09,
            ),
            rank_to_component[2]: PlankTransform(
                angle_degrees=11.5,
                horizontal_offset=0.14,
                depth_offset=0.05,
                vertical_offset=-0.18,
                horizontal_scale=0.97,
            ),
            rank_to_component[3]: PlankTransform(
                angle_degrees=-5.0,
                horizontal_offset=-0.10,
                depth_offset=-0.015,
                vertical_offset=-0.06,
            ),
            rank_to_component[4]: PlankTransform(
                angle_degrees=2.0,
                horizontal_offset=0.04,
            ),
        },
        "BreakableWall_Broken": {
            rank_to_component[0]: PlankTransform(
                angle_degrees=-17.0,
                horizontal_offset=-1.28,
                depth_offset=-0.08,
                vertical_offset=-0.22,
                horizontal_scale=0.32,
            ),
            rank_to_component[1]: PlankTransform(
                angle_degrees=24.0,
                horizontal_offset=1.28,
                depth_offset=0.08,
                vertical_offset=-0.83,
                horizontal_scale=0.32,
            ),
            rank_to_component[2]: PlankTransform(
                angle_degrees=-29.0,
                horizontal_offset=-1.28,
                depth_offset=0.02,
                vertical_offset=-1.52,
                horizontal_scale=0.32,
            ),
            rank_to_component[3]: PlankTransform(
                angle_degrees=32.0,
                horizontal_offset=1.28,
                depth_offset=-0.045,
                vertical_offset=-2.18,
                horizontal_scale=0.32,
            ),
            rank_to_component[4]: PlankTransform(
                angle_degrees=-3.5,
                horizontal_offset=-0.04,
                vertical_offset=-0.04,
            ),
        },
    }

    for object_name, transforms in state_transforms.items():
        write_obj(
            OUTPUT_DIRECTORY / f"{object_name}.obj",
            object_name,
            vertices,
            polygons,
            polygon_vertex_offsets,
            normals,
            uvs,
            uv_indices,
            component_for_vertex,
            component_centres,
            transforms,
            horizontal_axis,
            depth_axis,
            vertical_axis,
        )


if __name__ == "__main__":
    main()

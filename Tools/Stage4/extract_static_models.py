"""Prepare owned Unity bundle meshes and icons, or build the project's original whitebox set.

The optional source map has Models and Icons objects keyed by the output stable keys.
A model can declare SourceFamily, PrefabAddress, Mesh {CAB, PathID}, and Textures
{Albedo|Normal|Mask: {CAB, PathID}}. An icon has CAB and PathID directly. PathID is
a signed 64-bit integer. The map explicitly identifies owned source objects so an
ambiguous bundle match is reported instead of selecting assets by similar names.
"""

import argparse
import hashlib
import io
import json
from pathlib import Path
import subprocess
import tempfile

from PIL import Image, ImageDraw, ImageFont


MODELS = {
    "bloodRustedSword": ((0.10, 0.95, 0.04), "RightHandWeaponSocket", (0, 0, 0), (0, 0, 0)),
    "shatteredSun": ((0.18, 1.55, 0.07), "RightHandWeaponSocket", (0, 0, 0), (0, 0, 0)),
    "shortBow": ((0.08, 1.15, 0.26), "RightHandWeaponSocket", (0, 0.015, -0.010), (0, 0, 0)),
    "woodenShield": ((0.55, 0.70, 0.09), "LeftHandShieldSocket", (0, 0, 0), (0, 0, 0)),
    "glacialGreatshield": ((0.78, 1.15, 0.12), "LeftHandShieldSocket", (0, 0, 0), (0, 0, 0)),
    "simpleTorch": ((0.09, 0.55, 0.09), "LeftHandShieldSocket", (0, -0.025, 0.040), (0, 0, -12)),
    "copperPickaxe": ((0.42, 0.85, 0.12), "ToolSocket", (0, 0, 0), (0, 0, 0)),
    "copperWoodcuttersAxe": ((0.34, 0.75, 0.11), "ToolSocket", (0, 0, 0), (0, 0, 0)),
    "copperShovel": ((0.30, 0.90, 0.10), "ToolSocket", (0, 0.020, 0), (0, 0, 0)),
    "smallChest": ((0.80, 0.55, 0.60), "", (0, 0, 0), (0, 0, 0)),
    "cerimWhisper": ((0.65, 1.10, 0.65), "", (0, 0, 0), (0, 0, 0)),
    "ladder": ((0.80, 7.0, 0.18), "", (0, 0, 0), (0, 0, 0)),
    "copperOre": ((0.85, 0.70, 0.80), "", (0, 0, 0), (0, 0, 0)),
    "cuttableTree": ((0.40, 3.00, 0.40), "", (0, 0, 0), (0, 0, 0)),
    "digSpot": ((0.80, 0.10, 0.80), "", (0, 0, 0), (0, 0, 0)),
}

ICONS = {
    "bloodRustedSword": ("SWD", 0x6C7886), "shatteredSun": ("GRT", 0x9B7140),
    "shortBow": ("BOW", 0x815C3D), "woodenShield": ("SHD", 0x856F52),
    "glacialGreatshield": ("GSH", 0x537C91), "simpleTorch": ("FIR", 0xA9502E),
    "recklessTallbearHelmet": ("HD", 0x666B70), "ashenKnightArmor": ("CH", 0x4B6578),
    "heroPrologueCerimPants": ("LG", 0x715582), "stalkingJaysHands": ("HN", 0x80573C),
    "agilityRing": ("AGI", 0x3A786B), "scarletRing": ("SCA", 0x9A3D51), "solaceRing": ("SOL", 0x847334),
    "copperWoodcuttersAxe": ("AXE", 0x877655), "copperPickaxe": ("PCK", 0x9A7057),
    "copperShovel": ("SHV", 0x847454), "mushroomSoup": ("SUP", 0x765846),
    "rancidMeatJerky": ("JRK", 0x7F4E3F), "smallVialOfFocus": ("VIL", 0x4A6392),
    "flamescaleOil": ("OIL", 0x926743), "concussiveBomb": ("BMB", 0x5D625A),
    "standardArrow": ("ARR", 0x766B58), "copperOre": ("ORE", 0x9D6954),
    "wood": ("LOG", 0x6C553A), "excavatedLoot": ("DIG", 0x635D7D),
}


class Unavailable(Exception):
    """An absent, ambiguous, or unreadable mapped source."""

    def __init__(self, code, detail):
        self.code = code
        self.detail = detail
        super().__init__(detail)


def vector(values):
    return dict(zip("xyzw", (float(value) for value in values)))


def mesh_data(positions, normals, tangents, uv, groups):
    if not positions or not groups or not any(groups):
        raise ValueError("Mesh has no vertices or triangles")
    return {
        "Positions": [vector(row) for row in positions],
        "Normals": [vector(row) for row in normals],
        "Tangents": [vector(row) for row in tangents],
        "UV": [vector(row) for row in uv],
        "Submeshes": [
            {"Triangles": indices, "Material": index} for index, indices in enumerate(groups)
        ],
    }


def boxes(key, size):
    x, y, z = size
    if key == "ladder":
        for side in (-1, 1):
            yield (side * (x / 2 - 0.045), y / 2, 0), (0.09, y, z)
        for rung in range(1, 25):
            yield (0, rung * 0.28, 0), (x - 0.10, 0.075, 0.12)
    elif key in ("bloodRustedSword", "shatteredSun"):
        yield (0, y * 0.59, 0), (x * 0.62, y * 0.82, z * 0.60)
        yield (0, y * 0.175, 0), (x, y * 0.05, z)
        yield (0, y * 0.075, 0), (x * 0.32, y * 0.15, z * 0.8)
    elif key == "shortBow":
        yield (0, 0, -z * 0.31), (x, y * 0.75, z * 0.38)
        for side in (-1, 1):
            yield (0, side * y * 0.425, -z * 0.05), (x * 0.8, y * 0.15, z * 0.55)
            yield (0, side * y * 0.48, z * 0.26), (x * 0.6, y * 0.04, z * 0.48)
        yield (0, 0, z * 0.44), (x * 0.14, y * 0.94, z * 0.12)
    elif key in ("copperPickaxe", "copperWoodcuttersAxe", "copperShovel"):
        yield (0, y * 0.41, 0), (x * 0.15, y * 0.82, z * 0.62)
        yield (0, y * 0.87, 0), (x, y * 0.26, z)
    elif key == "simpleTorch":
        yield (0, y * 0.375, 0), (x * 0.56, y * 0.75, z * 0.56)
        yield (0, y * 0.84, 0), (x, y * 0.32, z)
    else:
        center_y = 0 if MODELS[key][1] else y / 2
        yield (0, center_y, 0), size


def whitebox(key, size):
    positions, normals, tangents, uv, indices = [], [], [], [], []
    for center, extent in boxes(key, size):
        for axis in range(3):
            for sign in (-1, 1):
                normal = [0, 0, 0]
                normal[axis] = sign
                u_axis, v_axis = (axis + 1) % 3, (axis + 2) % 3
                tangent = [0, 0, 0, 1]
                tangent[u_axis] = sign
                first = len(positions)
                for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                    point = list(center)
                    point[axis] += sign * extent[axis] / 2
                    point[u_axis] += sign * (u - 0.5) * extent[u_axis]
                    point[v_axis] += (v - 0.5) * extent[v_axis]
                    positions.append(point)
                    normals.append(normal)
                    tangents.append(tangent)
                    uv.append((u, v))
                indices.extend(first + i for i in (0, 1, 2, 0, 2, 3))
    return mesh_data(positions, normals, tangents, uv, [indices])


def placeholder_icon(label, color):
    rgb = tuple(color >> shift & 255 for shift in (16, 8, 0))
    image = Image.new("RGBA", (64, 64), (21, 25, 31, 255))
    draw = ImageDraw.Draw(image)
    draw.polygon([(32, 4), (59, 19), (59, 45), (32, 60), (5, 45), (5, 19)], fill=rgb)
    draw.rounded_rectangle((8, 22, 56, 42), radius=3, fill=(21, 25, 31, 246))
    draw.text((32, 32), label, fill=(246, 244, 241), anchor="mm", font=ImageFont.load_default())
    return png(image)


def png(image):
    with io.BytesIO() as output:
        image.save(output, "PNG")
        return output.getvalue()


def write_cached(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.exists() and path.read_bytes() == data:
        return
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as pending:
        pending.write(data)
    Path(pending.name).replace(path)


def encode(value):
    return (json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def identity(reference):
    path_id = int(reference["PathID"])
    if not -(1 << 63) <= path_id < 1 << 63 or not reference["CAB"]:
        raise ValueError("A source entry needs CAB and a signed 64-bit PathID")
    return (reference["CAB"], path_id)


class UnityPySources:
    def __init__(self, root, wanted):
        import UnityPy

        self.environment = UnityPy.load(str(root))
        self.index = {}
        for reader in self.environment.objects:
            key = (reader.assets_file.name, reader.path_id)
            if key in wanted:
                self.index.setdefault(key, []).append(reader)

    def get(self, reference, is_mesh):
        from UnityPy.helpers.MeshHelper import MeshHandler

        key = identity(reference)
        matches = self.index.get(key, ())
        if not matches:
            raise Unavailable("MissingMesh" if is_mesh else "MissingTexture", repr(key))
        unique = {hashlib.sha256(reader.get_raw_data()).hexdigest(): reader for reader in matches}
        if len(unique) != 1:
            raise Unavailable("AmbiguousSource", repr(key))
        digest, reader = next(iter(unique.items()))
        allowed = {"Mesh"} if is_mesh else {"Texture2D", "Sprite"}
        if reader.type.name not in allowed:
            raise Unavailable("MissingMesh" if is_mesh else "MissingTexture", f"{key}: {reader.type.name}")

        try:
            obj = reader.read()
            if not is_mesh:
                return png(obj.image), digest
            mesh = MeshHandler(obj)
            mesh.process()
            groups = [[i for face in submesh for i in face] for submesh in mesh.get_triangles()]
            return encode(mesh_data(mesh.m_Vertices, mesh.m_Normals or [], mesh.m_Tangents or [], mesh.m_UV0 or [], groups)), digest
        except (AttributeError, IndexError, ValueError, RuntimeError, OSError) as error:
            raise Unavailable("MissingMesh" if is_mesh else "MissingTexture", f"{key}: {error}") from error


def obj_mesh(path):
    positions, uv, normals = [], [], []
    out_pos, out_uv, out_normals = [], [], []
    groups, faces, vertices = [], [], {}
    for raw in path.read_text(encoding="utf-8-sig").splitlines():
        parts = raw.split()
        if not parts or parts[0].startswith("#"):
            continue
        command, *args = parts
        if command == "v":
            positions.append(tuple(map(float, args[:3])))
        elif command == "vt":
            uv.append(tuple(map(float, args[:2])))
        elif command == "vn":
            normals.append(tuple(map(float, args[:3])))
        elif command in ("g", "usemtl") and faces:
            groups.append(faces)
            faces = []
        elif command == "f":
            polygon = []
            for fields in args:
                parts = fields.split("/") + ["", ""]
                ids = tuple((int(token) - 1 if int(token) > 0 else length + int(token)) if token else None
                            for token, length in zip(parts, (len(positions), len(uv), len(normals))))
                if ids not in vertices:
                    vertices[ids] = len(out_pos)
                    px, py, pz = positions[ids[0]]
                    out_pos.append((-px, py, pz))
                    out_uv.append(uv[ids[1]] if ids[1] is not None else (0, 0))
                    if ids[2] is not None:
                        nx, ny, nz = normals[ids[2]]
                        out_normals.append((-nx, ny, nz))
                polygon.append(vertices[ids])
            for index in range(1, len(polygon) - 1):
                faces.extend((polygon[0], polygon[index + 1], polygon[index]))
    if faces:
        groups.append(faces)
    if len(out_normals) != len(out_pos):
        out_normals = []
    return encode(mesh_data(out_pos, out_normals, [], out_uv, groups))


class AssetStudioSources:
    def __init__(self, root, wanted, executable, output):
        self.index = {}
        self.identities = {}
        for cab, path_id in wanted:
            self.identities.setdefault(path_id, set()).add(cab)
        ids = ",".join(str(path_id) for path_id in sorted(self.identities))
        if not ids:
            return
        subprocess.run([str(executable), str(root), "-m", "export", "-t", "tex2d,sprite,mesh",
                        "-g", "containerFull", "-f", "pathID", "-o", str(output),
                        "--filter-by-pathid", ids, "--log-level", "warning", "--image-format", "png"],
                       check=True)
        for path in output.rglob("*"):
            if path.suffix.lower() in {".obj", ".png"} and path.stem.lstrip("-").isdigit():
                self.index.setdefault(int(path.stem), []).append(path)

    def get(self, reference, is_mesh):
        cab, path_id = identity(reference)
        expected_suffix = ".obj" if is_mesh else ".png"
        candidates = [path for path in self.index.get(path_id, ()) if path.suffix.lower() == expected_suffix]
        unique = {hashlib.sha256(path.read_bytes()).hexdigest(): path for path in candidates}
        if len(unique) > 1 or len(self.identities.get(path_id, ())) > 1:
            raise Unavailable("AmbiguousSource", repr((cab, path_id)))
        if not unique:
            raise Unavailable("MissingMesh" if is_mesh else "MissingTexture", repr((cab, path_id)))
        digest, file = next(iter(unique.items()))
        try:
            return obj_mesh(file) if is_mesh else file.read_bytes(), digest
        except (ValueError, IndexError, OSError) as error:
            raise Unavailable("MissingMesh" if is_mesh else "MissingTexture", str(error)) from error


def stage(output, relative, data, reference=None, digest=""):
    write_cached(output / relative, data)
    cab, path_id = identity(reference) if reference else ("", 0)
    return {"File": relative, "CAB": cab, "PathID": path_id, "SHA256": digest,
            "ExportSHA256": hashlib.sha256(data).hexdigest()}


def stage_model(output, key, reference, source):
    size, socket, position, euler = MODELS[key]
    base = f"models/{key}/"
    textures = []
    fallback = ""
    detail = ""
    try:
        if not reference or source is None:
            raise Unavailable("MissingSource", "No owned bundle object mapped")
        mesh_ref = reference.get("Mesh")
        if not mesh_ref:
            raise Unavailable("MissingMesh", "No identified Mesh")
        data, digest = source.get(mesh_ref, True)
        for channel, texture_ref in sorted(reference.get("Textures", {}).items()):
            if channel not in ("Albedo", "Normal", "Mask"):
                raise ValueError(f"Unsupported texture channel: {channel}")
            texture, texture_digest = source.get(texture_ref, False)
            textures.append({"Channel": channel, **stage(output, f"{base}{channel}.png", texture,
                                                          texture_ref, texture_digest)})
        mesh = stage(output, f"{base}mesh.json", data, mesh_ref, digest)
    except Unavailable as error:
        fallback, detail = error.code, error.detail
        mesh = stage(output, f"{base}mesh.json", encode(whitebox(key, size)))
        textures = []
    return {
        "Schema": 1, "StableAssetKey": key, "SourceFamily": "ProjectWhitebox" if fallback else reference.get("SourceFamily", "OwnedUnityBundle"),
        "PrefabAddress": reference.get("PrefabAddress", ""), "Mesh": mesh, "Textures": textures,
        "Units": "m", "Axis": "UnityLeftHanded", "Size": vector(size), "Socket": socket,
        "Position": vector(position), "Euler": vector(euler), "FallbackCode": fallback, "Detail": detail,
    }


def stage_icon(output, key, reference, source):
    label, color = ICONS[key]
    fallback = ""
    detail = ""
    try:
        if not reference or source is None:
            raise Unavailable("MissingSource", "No owned bundle object mapped")
        data, digest = source.get(reference, False)
    except Unavailable as error:
        fallback, detail = error.code, error.detail
        data, digest, reference = placeholder_icon(label, color), "", None
    return {
        "Schema": 1, "StableAssetKey": key,
        "Texture": stage(output, f"icons/{key}.png", data, reference, digest),
        "FallbackCode": fallback, "Detail": detail,
    }


def source_ids(models, icons):
    ids = {identity(icon) for icon in icons.values()}
    for model in models.values():
        if "Mesh" in model:
            ids.add(identity(model["Mesh"]))
        ids.update(identity(texture) for texture in model.get("Textures", {}).values())
    return ids


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bundle-root", type=Path, help="Directory of owned Unity bundle files")
    parser.add_argument("--source-map", type=Path, help="Explicit CAB/PathID map for owned source objects")
    parser.add_argument("--qdb", type=Path, help="Optional owned source data file to fingerprint for provenance")
    parser.add_argument("--animation-root", type=Path, help="Optional related animation directory recorded for provenance")
    parser.add_argument("--extractor", choices=("unitypy", "assetstudio"), default="unitypy")
    parser.add_argument("--assetstudio-cli", type=Path, default=Path("F:/Tools/AssetStudioModCLI_net9_win64/AssetStudioModCLI.exe"))
    parser.add_argument("--output", type=Path, default=Path("Library/Stage4Import"))
    args = parser.parse_args()
    if (args.bundle_root is None) != (args.source_map is None):
        parser.error("--bundle-root and --source-map must be supplied together")
    if args.bundle_root is not None and not args.bundle_root.is_dir():
        parser.error("--bundle-root must be an existing directory")
    if args.animation_root is not None and not args.animation_root.is_dir():
        parser.error("--animation-root must be an existing directory")
    selection = json.loads(args.source_map.read_text(encoding="utf-8-sig")) if args.source_map else {}
    models = selection.get("Models", {})
    icons = selection.get("Icons", {})
    if models.keys() - MODELS.keys() or icons.keys() - ICONS.keys():
        parser.error("The source map contains unsupported stable keys")
    wanted = source_ids(models, icons)
    args.output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="stage4-", dir=args.output) as exported:
        source = None
        if args.bundle_root and wanted:
            source = (UnityPySources(args.bundle_root, wanted) if args.extractor == "unitypy"
                      else AssetStudioSources(args.bundle_root, wanted, args.assetstudio_cli, Path(exported)))
        manifest = {
            "Schema": 1, "Extractor": args.extractor if source else "ProjectWhitebox",
            "QdbSHA256": "", "AnimationRoot": str(args.animation_root) if args.animation_root else "",
            "Models": [stage_model(args.output, key, models.get(key, {}), source) for key in MODELS],
            "Icons": [stage_icon(args.output, key, icons.get(key), source) for key in ICONS],
        }
        if args.qdb:
            with args.qdb.open("rb") as stream:
                manifest["QdbSHA256"] = hashlib.file_digest(stream, "sha256").hexdigest()

    path = args.output / "static-models.json"
    write_cached(path, encode(manifest))
    for kind in ("Models", "Icons"):
        records = manifest[kind]
        print(f"{kind}: {sum(not record['FallbackCode'] for record in records)}/{len(records)} "
              "mapped source objects; fallback:")
        for record in records:
            if record["FallbackCode"]:
                print(f"  {record['StableAssetKey']}: {record['FallbackCode']}")
    print(path)


if __name__ == "__main__":
    main()

"""Helper of the interoperability tests of Eleris.XisfNet (see InteropTests.cs).

It uses the reference Python implementation of XISF (the `xisf` package) and python-lz4, the way another program would.
Commands, each given a work folder:

    versions                   print the versions of Python and of the packages as JSON
    check-written DIR          read the files that Eleris.XisfNet wrote (DIR/manifest.json) and compare them
    produce DIR                write files with the Python package, with their expected content in DIR/manifest.json
    lz4-check DIR              decompress the raw LZ4 blocks that Eleris.XisfNet wrote
    lz4-produce DIR            write raw LZ4 blocks that Eleris.XisfNet has to decompress

Exit status 0 means everything matched. Every difference is printed, one per line, on the standard output.

Manifest: {"files": [file, ...], "lz4": [...]} where a file is
    {"name": "a.xisf", "corrupt": false, "metadata": {id: property}, "images": [image, ...]} and an image is
    {"id", "dtype": "uint16", "dimensions": [x, y, ...], "channels": 3, "data": "a.0.bin" (planar, little endian), "codec": "zlib+sh"|null,
     "subblocks": false, "checksum": "sha-256"|null, "storage": "Planar", "fits": [{"name", "value", "comment"}], "properties": {id: property}}
A property is {"type", "bytes": hex} (numbers, vectors, matrices: "length", or "rows" and "columns"), {"type": "String", "text"},
{"type": "Boolean", "value"} or {"type": "TimePoint", "microseconds": since 1970-01-01T00:00:00Z}.
"""

import datetime
import json
import os
import sys
import warnings

import lz4.block
import numpy as np
import xisf as xisf_module
import zstandard
from xisf import XISF

SCALAR_DTYPES = {
    "Int8": "int8", "UInt8": "uint8", "Int16": "int16", "UInt16": "uint16", "Int32": "int32", "UInt32": "uint32",
    "Int64": "int64", "UInt64": "uint64", "Float32": "float32", "Float64": "float64",
}
VECTOR_PREFIXES = {
    "I8": "int8", "UI8": "uint8", "I16": "int16", "UI16": "uint16", "I32": "int32", "UI32": "uint32", "I64": "int64", "UI64": "uint64",
    "F32": "float32", "F64": "float64", "C32": "complex64", "C64": "complex128",
}
EPOCH = datetime.datetime(1970, 1, 1, tzinfo=datetime.timezone.utc)


def dtype_of(type_name):
    if type_name in SCALAR_DTYPES:
        return np.dtype(SCALAR_DTYPES[type_name])
    for suffix in ("Vector", "Matrix"):
        if type_name.endswith(suffix) and type_name[: -len(suffix)] in VECTOR_PREFIXES:
            return np.dtype(VECTOR_PREFIXES[type_name[: -len(suffix)]])
    raise KeyError(type_name)


def microseconds(text):
    """Microseconds since the epoch of an ISO 8601 time point (a time without zone is UTC, as in XISF)."""
    moment = datetime.datetime.fromisoformat(text)
    if moment.tzinfo is None:
        moment = moment.replace(tzinfo=datetime.timezone.utc)
    delta = moment - EPOCH
    return (delta.days * 86400 + delta.seconds) * 1000000 + delta.microseconds


# ---------------------------------------------------------------------------------------------------------------------
# Comparison of what the Python package read with what the manifest expects.


def compare_property(where, got, expected, problems):
    """Add to problems every difference between a property read by the Python package and the expected one."""
    name = f"{where} property {expected.get('id', '?')}"
    type_name = expected["type"]
    if got["type"] != expected.get("written_as", type_name):
        problems.append(f"{name}: type {got['type']!r}, expected {expected.get('written_as', type_name)!r}")
        return
    value = got["value"]
    if type_name == "String":
        if (value or "") != expected["text"]:  # the package reads an empty element as None
            problems.append(f"{name}: string {value!r}, expected {expected['text']!r}")
    elif type_name == "Boolean":
        if value is not expected["value"]:
            problems.append(f"{name}: boolean {value!r}, expected {expected['value']!r}")
    elif type_name == "TimePoint":
        if microseconds(value) != expected["microseconds"]:
            problems.append(f"{name}: time point {value!r} is {microseconds(value)} us, expected {expected['microseconds']} us")
    elif type_name.endswith(("Vector", "Matrix")):
        raw = bytes.fromhex(expected["bytes"])
        if np.ascontiguousarray(value).tobytes() != raw:
            problems.append(f"{name}: the items of {type_name} differ")
        if type_name.endswith("Vector") and len(value) != expected["length"]:
            problems.append(f"{name}: length {len(value)}, expected {expected['length']}")
        if type_name.endswith("Matrix") and tuple(value.shape) != (expected["rows"], expected["columns"]):
            problems.append(f"{name}: shape {tuple(value.shape)}, expected {(expected['rows'], expected['columns'])}")
    elif type_name in ("Complex32", "Complex64"):
        # The package keeps the text of the value, "(real,imaginary)", as a tuple.
        dtype = np.dtype("complex64" if type_name == "Complex32" else "complex128")
        number = np.array(complex(*value), dtype=dtype)
        if number.tobytes() != bytes.fromhex(expected["bytes"]):
            problems.append(f"{name}: complex {value!r}, expected bytes {expected['bytes']}")
    else:
        dtype = dtype_of(type_name)
        if np.array(value, dtype=dtype).tobytes() != bytes.fromhex(expected["bytes"]):
            problems.append(f"{name}: value {value!r}, expected bytes {expected['bytes']}")


def compare_properties(where, got, expected, problems):
    for prop_id, prop in expected.items():
        if prop_id not in got:
            problems.append(f"{where}: property {prop_id} is missing (has {sorted(got)})")
            continue
        compare_property(where, got[prop_id], {**prop, "id": prop_id}, problems)


def compare_fits(where, got, expected, problems):
    wanted = {}
    for keyword in expected:
        wanted.setdefault(keyword["name"], []).append({"value": keyword["value"].strip("'").strip(" "), "comment": keyword["comment"]})
    if got != wanted:
        problems.append(f"{where}: FITS keywords {got!r}, expected {wanted!r}")


def check_file(folder, entry, problems):
    name = entry["name"]
    path = os.path.join(folder, name)
    with warnings.catch_warnings(record=True) as caught:
        warnings.simplefilter("always")
        try:
            reader = XISF(path)
            if entry.get("must_fail"):
                for index in range(len(entry["images"])):
                    reader.read_image(index)
                problems.append(f"{name}: the damaged file was read without error")
            else:
                check_content(folder, name, reader, entry, problems)
        except Exception as error:  # noqa: BLE001 - every error is a difference, whatever its type
            if not entry.get("must_fail"):
                problems.append(f"{name}: {type(error).__name__}: {error}")
            elif not (isinstance(error, xisf_module.XISFError) and "checksum" in str(error).lower()):
                problems.append(f"{name}: the damaged file was refused, but not for its checksum: {type(error).__name__}: {error}")
    if not entry.get("must_fail"):
        for warning in caught:
            if issubclass(warning.category, xisf_module.XISFWarning):
                problems.append(f"{name}: warning of the xisf package: {warning.message}")


def check_content(folder, name, reader, entry, problems):
    metas = reader.get_images_metadata()
    if len(metas) != len(entry["images"]):
        problems.append(f"{name}: {len(metas)} images, expected {len(entry['images'])}")
        return
    compare_properties(f"{name} metadata", reader.get_file_metadata(), entry.get("metadata", {}), problems)
    for index, expected in enumerate(entry["images"]):
        where = f"{name} image {index}"
        meta = metas[index]
        if "unavailable" in meta:
            problems.append(f"{where}: unavailable, {meta['unavailable']}")
            continue
        if meta.get("id") != expected.get("id"):
            problems.append(f"{where}: id {meta.get('id')!r}, expected {expected.get('id')!r}")
        if list(meta["geometry"]) != expected["dimensions"] + [expected["channels"]]:
            problems.append(f"{where}: geometry {meta['geometry']}, expected {expected['dimensions']} x {expected['channels']}")
        if meta["dtype"] != np.dtype(expected["dtype"]):
            problems.append(f"{where}: dtype {meta['dtype']}, expected {expected['dtype']}")
        if meta["pixelStorage"] != expected.get("storage", "Planar"):
            problems.append(f"{where}: pixel storage {meta['pixelStorage']}, expected {expected.get('storage', 'Planar')}")
        if expected.get("colorSpace") and meta.get("colorSpace") != expected["colorSpace"]:
            problems.append(f"{where}: color space {meta.get('colorSpace')}, expected {expected['colorSpace']}")
        codec = meta["compression"][0] if "compression" in meta else None
        if codec != expected.get("codec"):
            problems.append(f"{where}: codec {codec!r}, expected {expected.get('codec')!r}")
        if expected.get("subblocks") and "subblocks" not in meta:
            problems.append(f"{where}: no sub-blocks, expected some")
        if expected.get("checksum") and not str(meta.get("checksum", "")).lower().startswith(expected["checksum"] + ":"):
            problems.append(f"{where}: checksum {meta.get('checksum')!r}, expected {expected['checksum']}")
        compare_fits(where, meta["FITSKeywords"], expected.get("fits", []), problems)
        compare_properties(where, meta["XISFProperties"], expected.get("properties", {}), problems)

        pixels = reader.read_image(index, data_format="channels_first")
        with open(os.path.join(folder, expected["data"]), "rb") as stream:
            wanted = stream.read()
        if np.ascontiguousarray(pixels).tobytes() != wanted:
            problems.append(f"{where}: the pixels differ")
        channels_last = reader.read_image(index, data_format="channels_last")
        if np.ascontiguousarray(np.moveaxis(channels_last, -1, 0)).tobytes() != wanted:
            problems.append(f"{where}: the pixels differ in the channels-last view")


def command_check_written(folder):
    with open(os.path.join(folder, "manifest.json"), encoding="utf-8") as stream:
        manifest = json.load(stream)
    problems = []
    for entry in manifest["files"]:
        check_file(folder, entry, problems)
    return problems


# ---------------------------------------------------------------------------------------------------------------------
# Files written by the Python package, for Eleris.XisfNet to read.


def hex_of(array):
    return np.ascontiguousarray(array).tobytes().hex()


def image_data(rng, dtype_name, planar_shape):
    """A picture with a smooth part and some noise, so that it compresses, and the values that are hard for a format."""
    dtype = np.dtype(dtype_name)
    count = int(np.prod(planar_shape))
    ramp = (np.arange(count) % 997) / 997.0
    if dtype.kind == "f":
        data = (np.sin(np.arange(count) / 37.0) + ramp + rng.normal(0, 0.01, count)).astype(dtype)
        if count > 8:
            data[:5] = [0.0, -0.0, np.inf, -np.inf, np.nan]
            data[5] = np.finfo(dtype).tiny
            data[6] = np.finfo(dtype).max
    else:
        top = int(np.iinfo(dtype).max)
        data = (ramp * top * 0.5 + rng.integers(0, max(3, top // 500), count)).astype(dtype)
        if count > 4:
            data[0], data[1] = 0, top
    return data.reshape(planar_shape)


def prop_expectation(type_name, value, written_as=None):
    """The dictionary that the Python package writes for a property, and the manifest entry that describes it."""
    if type_name == "String":
        return {"type": type_name, "text": value}
    if type_name == "Boolean":
        return {"type": type_name, "value": value}
    if type_name == "TimePoint":
        return {"type": type_name, "microseconds": microseconds(value)}
    if isinstance(value, np.ndarray):
        entry = {"type": type_name, "bytes": hex_of(value)}
        if value.ndim == 2:
            entry.update(rows=value.shape[0], columns=value.shape[1])
        else:
            entry["length"] = int(value.size)
        return entry
    return {"type": type_name, "bytes": hex_of(np.array(value, dtype=dtype_of(type_name)))}


def build_properties(rng, include_big):
    """Properties of every type the package writes (name -> (type name written, type name expected, value))."""
    props = {}

    def add(prop_id, written, value, canonical=None):
        props[prop_id] = (written, canonical or written, value)

    add("T:Bool1", "Boolean", True)
    add("T:Bool2", "Boolean", False)
    for type_name, low, high in (("Int8", -128, 127), ("UInt8", 0, 255), ("Int16", -32768, 32767), ("UInt16", 0, 65535),
                                 ("Int32", -2**31, 2**31 - 1), ("UInt32", 0, 2**32 - 1), ("Int64", -2**63, 2**63 - 1),
                                 ("UInt64", 0, 2**64 - 1)):
        add(f"T:{type_name}Low", type_name, low)
        add(f"T:{type_name}High", type_name, high)
    add("T:Float32", "Float32", 0.1)
    add("T:Float32b", "Float32", -3.4028234663852886e38)
    add("T:Float64", "Float64", 3.141592653589793)
    add("T:Float64b", "Float64", 1e-300)
    # Alternate names of the specification (the package writes the name it is given).
    add("T:AltInt", "Int", -123456, "Int32")
    add("T:AltUInt", "UInt", 4000000000, "UInt32")
    add("T:AltFloat", "Float", 1.5, "Float32")
    add("T:AltByte", "Byte", 200, "UInt8")
    add("T:AltShort", "Short", -300, "Int16")
    add("T:AltUShort", "UShort", 60000, "UInt16")
    add("T:Text", "String", "M42 \"Orion\" <nebula> & co, café 星")
    add("T:Lines", "String", "first line\n  second line with spaces  \nthird")
    add("T:Empty", "String", "")
    add("T:Padded", "String", "  padded  ")
    add("T:Moment", "TimePoint", "2025-08-22T11:08:07.123Z")
    add("T:MomentNoZone", "TimePoint", "2024-02-29T23:59:59")
    for prefix, dtype_name in VECTOR_PREFIXES.items():
        dtype = np.dtype(dtype_name)
        if dtype.kind == "f":
            vector = (rng.normal(0, 100, 5)).astype(dtype)
        elif dtype.kind == "c":
            vector = (rng.normal(0, 10, 5) + 1j * rng.normal(0, 10, 5)).astype(dtype)
        else:
            info = np.iinfo(dtype)
            vector = np.array([info.min, info.max, 0, 1, 7], dtype=dtype)
        add(f"T:{prefix}Vector", f"{prefix}Vector", vector)
        add(f"T:{prefix}Matrix", f"{prefix}Matrix", np.stack([vector, vector[::-1], vector]).reshape(3, 5))
    if include_big:
        add("T:BigVector", "F64Vector", rng.normal(0, 1, 2000))
        add("T:BigMatrix", "UI16Matrix", rng.integers(0, 65535, (40, 50)).astype("uint16"))
        add("T:BigString", "String", "star " * 1500 + "é星")
    return props


def python_properties(props):
    return {prop_id: {"id": prop_id, "type": written, "value": value} for prop_id, (written, _, value) in props.items()}


def manifest_properties(props):
    return {prop_id: {**prop_expectation(canonical, value), **({"written_as": written} if written != canonical else {})}
            for prop_id, (written, canonical, value) in props.items()}


FITS_KEYWORDS = {
    "TELESCOP": [{"value": "'Vespera Pro'", "comment": "the instrument & its \"name\""}],
    "EXPTIME": [{"value": "30.5", "comment": "seconds"}],
    "NAXIS": [{"value": "2", "comment": ""}],
    "OBJECT": [{"value": "'M 42'", "comment": "Orion nebula"}],
    "HISTORY": [{"value": "", "comment": "first step"}, {"value": "", "comment": "second step"}],
    "COMMENT": [{"value": "", "comment": "a comment <with> special & characters"}],
    "XPIXSZ": [{"value": "2.9", "comment": "um"}, {"value": "3.1", "comment": "repeated"}],
}


def write_case(folder, manifest, name, array, *, pixel_storage=None, image_id="image", codec=None, shuffle=False, level=None,
               checksum="sha-1", properties=None, fits=None, metadata=None, creator=None, expected_planar=None, inline_limit=None):
    path = os.path.join(folder, name)
    image_metadata = {"id": image_id}
    if properties:
        image_metadata["XISFProperties"] = python_properties(properties)
    if fits:
        image_metadata["FITSKeywords"] = fits
    file_metadata = {}
    if metadata:
        file_metadata.update(python_properties(metadata))
    if inline_limit is not None:
        file_metadata["XISF:MaxInlineBlockSize"] = {"id": "XISF:MaxInlineBlockSize", "type": "UInt16", "value": inline_limit}
    _, codec_used = XISF.write(path, array, creator_app=creator, image_metadata=image_metadata, xisf_metadata=file_metadata, codec=codec,
                               shuffle=shuffle, level=level, pixel_storage=pixel_storage, checksum=checksum)
    # What the file has to contain, whatever the package read back: the planar samples, the geometry, the codec.
    planar = expected_planar if expected_planar is not None else array
    if expected_planar is None and array.ndim >= 2 and pixel_storage == "normal":
        planar = np.moveaxis(array, -1, 0)
    reader = XISF(path)
    geometry = list(reader.get_images_metadata()[0]["geometry"])
    with open(os.path.join(folder, name + ".0.bin"), "wb") as stream:
        stream.write(np.ascontiguousarray(planar).tobytes())
    entry = {
        "name": name,
        "images": [{
            "id": image_id, "dtype": array.dtype.name, "dimensions": geometry[:-1], "channels": geometry[-1],
            "data": name + ".0.bin", "codec": (codec_used if codec_used else None), "checksum": checksum if checksum else None,
            "colorSpace": "RGB" if geometry[-1] == 3 else "Gray", "storage": "Planar",
            "fits": [{"name": key, "value": value["value"], "comment": value["comment"]} for key, values in (fits or {}).items() for value in values],
            "properties": manifest_properties(properties) if properties else {},
        }],
        "metadata": manifest_properties(metadata) if metadata else {},
    }
    if creator:
        entry["metadata"]["XISF:CreatorApplication"] = {"type": "String", "text": creator}
    manifest["files"].append(entry)


def command_produce(folder):
    rng = np.random.default_rng(20250822)
    manifest = {"files": []}

    # Every sample format, in gray and in color, with one to four dimensions.
    for dtype_name in ("uint8", "uint16", "uint32", "float32", "float64"):
        write_case(folder, manifest, f"gray_{dtype_name}.xisf", image_data(rng, dtype_name, (23, 37)))
        write_case(folder, manifest, f"rgb_{dtype_name}.xisf", image_data(rng, dtype_name, (3, 17, 29)), pixel_storage="planar")
        write_case(folder, manifest, f"rgb_normal_input_{dtype_name}.xisf", image_data(rng, dtype_name, (17, 29, 3)), pixel_storage="normal")
    write_case(folder, manifest, "line.xisf", image_data(rng, "uint16", (301,)))
    write_case(folder, manifest, "volume.xisf", image_data(rng, "float32", (5, 6, 7)))
    write_case(folder, manifest, "hypercube.xisf", image_data(rng, "uint8", (3, 4, 5, 6)))
    write_case(folder, manifest, "four_channels.xisf", image_data(rng, "float32", (4, 11, 13)), pixel_storage="planar")
    write_case(folder, manifest, "one_pixel.xisf", np.array([[42]], dtype="uint16"))
    write_case(folder, manifest, "tiny_inline.xisf", np.arange(6, dtype="uint8").reshape(2, 3))

    # Every codec, with and without byte shuffling, at several levels.
    levels = {"zlib": (None, 1, 9), "lz4": (None,), "lz4hc": (None, 1, 12), "zstd": (None, 1, 19)}
    for codec, codec_levels in levels.items():
        for shuffle in (False, True):
            for level in codec_levels:
                for dtype_name in ("uint8", "uint16", "float32", "float64"):
                    array = image_data(rng, dtype_name, (3, 61, 47))
                    tag = f"{codec}{'_sh' if shuffle else ''}_l{level}_{dtype_name}"
                    write_case(folder, manifest, f"codec_{tag}.xisf", array, pixel_storage="planar", codec=codec, shuffle=shuffle, level=level)
    write_case(folder, manifest, "incompressible.xisf", rng.integers(0, 256, (64, 64)).astype("uint8"), codec="zstd", shuffle=True)

    # Checksums.
    for algorithm in ("sha-1", "sha-256", "sha-512", "sha3-256", "sha3-512", None):
        write_case(folder, manifest, f"checksum_{algorithm or 'none'}.xisf", image_data(rng, "uint16", (40, 50)), checksum=algorithm,
                   codec="lz4hc", shuffle=True)
        write_case(folder, manifest, f"checksum_plain_{algorithm or 'none'}.xisf", image_data(rng, "uint16", (40, 50)), checksum=algorithm)

    # Properties and FITS keywords: attached blocks and, with a large limit, inline ones.
    props = build_properties(rng, include_big=True)
    custom = {"Custom:Note": ("String", "String", "written by python"), "Custom:Answer": ("Int32", "Int32", 42),
              "Custom:Vector": ("F32Vector", "F32Vector", np.array([1.5, 2.5], dtype="float32"))}
    write_case(folder, manifest, "properties.xisf", image_data(rng, "uint16", (30, 30)), image_id="Light_001", properties=props, fits=FITS_KEYWORDS,
               metadata=custom, creator="interop test")
    write_case(folder, manifest, "properties_inline.xisf", image_data(rng, "uint16", (30, 30)), properties=props, fits=FITS_KEYWORDS,
               metadata=custom, inline_limit=65535)
    write_case(folder, manifest, "properties_attached.xisf", image_data(rng, "uint16", (30, 30)), properties=props, fits=FITS_KEYWORDS,
               metadata=custom, inline_limit=0)
    write_case(folder, manifest, "properties_compressed.xisf", image_data(rng, "float32", (2, 30, 30)), pixel_storage="planar",
               properties=props, codec="zstd", shuffle=True, checksum="sha-256")
    write_case(folder, manifest, "image_ids.xisf", image_data(rng, "uint8", (8, 8)), image_id="_a1", fits={"HISTORY": [{"value": "", "comment": ""}]})

    with open(os.path.join(folder, "manifest.json"), "w", encoding="utf-8") as stream:
        json.dump(manifest, stream)
    return []


# ---------------------------------------------------------------------------------------------------------------------
# Raw LZ4 blocks.


def lz4_samples():
    rng = np.random.default_rng(7)
    samples = {
        "zeros": bytes(5000),
        "text": (b"the quick brown fox jumps over the lazy dog " * 300),
        "short": b"abc",
        "random": rng.integers(0, 256, 4000, dtype=np.uint8).tobytes(),
        "ramp16": (np.arange(20000) % 3001).astype("<u2").tobytes(),
        "noisy": (rng.normal(1000, 20, 8000)).astype("<f4").tobytes(),
        "window": (np.arange(300000) % 30011).astype("<u2").tobytes(),
        "thirteen": b"0123456789abc",
        "twelve": b"0123456789ab",
        "long_matches": (bytes(range(256)) * 40 + rng.integers(0, 256, 700, dtype=np.uint8).tobytes()) * 3,
    }
    return samples


def command_lz4_produce(folder):
    manifest = {"lz4": []}
    for name, data in lz4_samples().items():
        entry = {"name": name, "size": len(data), "blocks": {}}
        with open(os.path.join(folder, f"{name}.raw"), "wb") as stream:
            stream.write(data)
        blocks = {"fast": lz4.block.compress(data, mode="default", store_size=False)}
        for level in range(1, 13):
            blocks[f"hc{level}"] = lz4.block.compress(data, mode="high_compression", compression=level, store_size=False)
        for kind, block in blocks.items():
            file_name = f"{name}.py.{kind}"
            with open(os.path.join(folder, file_name), "wb") as stream:
                stream.write(block)
            entry["blocks"][kind] = file_name
        entry["raw"] = f"{name}.raw"
        manifest["lz4"].append(entry)
    with open(os.path.join(folder, "manifest.json"), "w", encoding="utf-8") as stream:
        json.dump(manifest, stream)
    return []


def command_lz4_check(folder):
    problems = []
    with open(os.path.join(folder, "manifest.json"), encoding="utf-8") as stream:
        manifest = json.load(stream)
    for entry in manifest["lz4"]:
        with open(os.path.join(folder, entry["raw"]), "rb") as stream:
            data = stream.read()
        for kind, file_name in entry["blocks"].items():
            with open(os.path.join(folder, file_name), "rb") as stream:
                block = stream.read()
            try:
                if lz4.block.decompress(block, uncompressed_size=len(data)) != data:
                    problems.append(f"{file_name}: python-lz4 decompresses it to other bytes")
            except Exception as error:  # noqa: BLE001
                problems.append(f"{file_name}: {type(error).__name__}: {error}")
    return problems


def command_versions(_):
    import importlib.metadata as metadata

    if sys.version_info < (3, 12):
        raise SystemExit("Python 3.12 or later is needed")
    print(json.dumps({"python": sys.version.split()[0], **{name: metadata.version(name) for name in ("xisf", "numpy", "lz4", "zstandard")}}))
    return []


COMMANDS = {
    "versions": command_versions,
    "check-written": command_check_written,
    "produce": command_produce,
    "lz4-check": command_lz4_check,
    "lz4-produce": command_lz4_produce,
}


def main(argv):
    if len(argv) != 3 and not (len(argv) == 2 and argv[1] == "versions") or argv[1] not in COMMANDS:
        print(__doc__)
        return 2
    problems = COMMANDS[argv[1]](argv[2] if len(argv) > 2 else None)
    for problem in problems:
        print(problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

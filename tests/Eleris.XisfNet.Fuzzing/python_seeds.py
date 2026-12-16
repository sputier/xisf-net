"""Writes the seeds of the fuzzer that come from the reference Python implementation of XISF (package xisf, see
tests/Eleris.XisfNet.Tests/Interop/requirements.txt) into Corpus/python. The files are small on purpose: the fuzzer mutates them
thousands of times per second.

    python -I python_seeds.py
"""

import os
import sys

import numpy as np
from xisf import XISF

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Corpus", "python")


def metadata(extra=None):
    """Small block alignment, so that a file is not mostly padding."""
    m = {"XISF:BlockAlignmentSize": {"id": "XISF:BlockAlignmentSize", "type": "UInt16", "value": 16}}
    if extra:
        m.update(extra)
    return m


def data(dtype, shape):
    count = int(np.prod(shape))
    d = np.dtype(dtype)
    if d.kind == "f":
        values = np.sin(np.arange(count) / 3.0).astype(d)
        values[:3] = [np.nan, np.inf, -0.0]
    else:
        values = (np.arange(count) * 37 % int(np.iinfo(d).max)).astype(d)
    return values.reshape(shape)


def props():
    p = {}

    def add(pid, ptype, value):
        p[pid] = {"id": pid, "type": ptype, "value": value}

    add("P:Bool", "Boolean", True)
    for t, v in (("Int8", -5), ("UInt8", 200), ("Int16", -300), ("UInt16", 60000), ("Int32", -70000), ("UInt32", 4000000000),
                 ("Int64", -2**40), ("UInt64", 2**63), ("Float32", 0.5), ("Float64", 1e-300)):
        add("P:" + t, t, v)
    add("P:Text", "String", "M42 <Orion> & \"co\"")
    add("P:Time", "TimePoint", "2025-08-22T11:08:07.123Z")
    add("P:F32V", "F32Vector", np.array([1.5, -2.5, 3.5], dtype="float32"))
    add("P:I16V", "I16Vector", np.array([-1, 2, -3], dtype="int16"))
    add("P:C64V", "C64Vector", np.array([1 + 2j, -3j], dtype="complex128"))
    add("P:UI8M", "UI8Matrix", np.arange(6, dtype="uint8").reshape(2, 3))
    add("P:F64M", "F64Matrix", np.eye(2))
    return p


def write(name, array, **kwargs):
    xisf_metadata = metadata(kwargs.pop("extra", None))
    XISF.write(os.path.join(OUT, name), array, xisf_metadata=xisf_metadata, **kwargs)


def main():
    os.makedirs(OUT, exist_ok=True)
    for dtype in ("uint8", "uint16", "uint32", "float32", "float64"):
        write(f"gray-{dtype}.xisf", data(dtype, (5, 7)), checksum=None)
    write("rgb-planar.xisf", data("uint16", (3, 4, 6)), pixel_storage="planar", checksum="sha-256")
    write("rgb-normal.xisf", data("float32", (4, 6, 3)), pixel_storage="normal", checksum="sha3-512")
    write("line.xisf", data("uint16", (17,)), checksum="sha-512")
    write("hypercube.xisf", data("uint8", (2, 3, 2, 2)), checksum="sha3-256")
    for codec in ("zlib", "lz4", "lz4hc", "zstd"):
        for shuffle in (False, True):
            # A ramp compresses: the codec is kept.
            ramp = (np.arange(3 * 16 * 12) % 50).astype("uint16").reshape(3, 16, 12)
            write(f"{codec}{'-sh' if shuffle else ''}.xisf", ramp, pixel_storage="planar", codec=codec, shuffle=shuffle, checksum="sha-1")
    write("properties.xisf", data("uint8", (4, 4)), image_metadata={"id": "Light_001", "XISFProperties": props(),
          "FITSKeywords": {"OBJECT": [{"value": "'M 42'", "comment": "the object"}], "HISTORY": [{"value": "", "comment": "a step"}]}},
          checksum=None)
    write("properties-attached.xisf", data("uint8", (4, 4)), image_metadata={"XISFProperties": props()}, checksum="sha-1",
          extra={"XISF:MaxInlineBlockSize": {"id": "XISF:MaxInlineBlockSize", "type": "UInt16", "value": 0}})
    write("properties-zstd.xisf", data("float64", (2, 5, 5)), pixel_storage="planar", image_metadata={"XISFProperties": props()},
          codec="zstd", shuffle=True, checksum="sha-256",
          extra={"XISF:MaxInlineBlockSize": {"id": "XISF:MaxInlineBlockSize", "type": "UInt16", "value": 8}})
    return 0


if __name__ == "__main__":
    sys.exit(main())

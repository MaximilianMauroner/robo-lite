"""Pin the parts of Google's SDK archives that Robo-Lite needs (Packages.Generated.cs).

Usage: python tools/packages.py <folder with the original archives>
Every archive must match its published SHA-256 before any part is pinned.
Needs a C compiler (cc) for tools/entries.c.
"""
import hashlib
import re
import struct
import subprocess
import sys
import tempfile
import zipfile
import zlib
from pathlib import Path

CHUNK = 4 << 20
GAP = 64 << 10
# The launcher always starts qemu-system-x86_64-headless. Other CPU architectures,
# the Qt interface, sample scenes and developer tools are never loaded.
UNUSED = re.compile(r"emulator/(qemu/windows-x86_64/qemu-system-((aarch64|armel|i386).*|x86_64\.exe)|lib64/qt/.*"
                    r"|qsn\.exe|nimble_bridge\.exe|crashreport\.exe|resources/.*|include/.*|lib/[^/]*\.lib"
                    r"|lib64/vulkan/(layers/.*|glslang.*))")
ARCHIVES = [
    ("Emulator", "emulator-windows_x64-16970787.zip",
     "d069eab462ea1da4a18e21b0887c4f95ea240ffba26a1760db056a6f1b0c0338"),
    ("Android14", "sys-img/android/x86_64-34_r04.zip",
     "b57f6386af25b0fe5488e77196b43c03778c6760e6f4311611d090391b9cb2b3"),
    ("Android14Google", "sys-img/google_apis/x86_64-34_r14.zip",
     "783a40134baf4f3012d4464fbe1571b1612a0dbd2e7a44d14bd8328923443833"),
]


# Android boots from this file while it is still arriving (LiveImage.cs).
LIVE = {"Android14": "x86_64/system.img"}


def entry_points(path, start, packed, size):
    """Places where unpacking can begin with nothing but zeros as history."""
    with tempfile.TemporaryDirectory() as folder:
        tool = f"{folder}/entries"
        subprocess.run(["cc", "-O2", "-w", "-o", tool, Path(__file__).with_name("entries.c")], check=True)
        rows = subprocess.run([tool, path, str(start), str(packed)], check=True, capture_output=True, text=True).stdout
    points = []
    for row in rows.splitlines():
        bit, out, _, used = map(int, row.split())
        if bit % 8 == 0 and used == 0 and (not points or bit // 8 - points[-1][0] >= CHUNK):
            points.append((bit // 8, out))
    # Prove every segment on its own against a normal, continuous unpack.
    zeros = b"\0\x00\x80\xff\x7f" + bytes(32768)
    whole = zlib.decompressobj(-15)
    with path.open("rb") as file:
        file.seek(start)
        for (a, out), (b, end) in zip(points, points[1:] + [(packed, size)]):
            data = file.read(b - a)
            alone = zlib.decompressobj(-15).decompress(zeros + data)[32768:]
            if len(alone) < end - out or alone[:end - out] != whole.decompress(data)[:end - out]:
                sys.exit(f"Segment {a} is not independent")
    return points


def pin(name, url, digest, folder):
    path = folder / Path(url).name
    with path.open("rb") as file:
        if hashlib.file_digest(file, "sha256").hexdigest() != digest:
            sys.exit(f"Wrong archive: {path}")
        files, segments, live, cuts = [], [], [], set()
        with zipfile.ZipFile(path) as archive:
            for item in sorted(archive.infolist(), key=lambda i: i.header_offset):
                if item.is_dir() or UNUSED.fullmatch(item.filename):
                    continue
                if item.compress_type not in (0, 8) or not re.fullmatch(r"[\w.+/ -]+", item.filename) \
                        or ".." in item.filename or item.filename.startswith("/"):
                    sys.exit(f"Unsupported entry: {item.filename}")
                file.seek(item.header_offset + 26)
                start = item.header_offset + 30 + sum(struct.unpack("<HH", file.read(4)))
                end = start + item.compress_size
                files.append(f"{item.filename}|{start}|{item.compress_size}|{item.file_size}|{item.compress_type}")
                if item.compress_size == 0:
                    continue
                if LIVE.get(name) == item.filename:
                    live = entry_points(path, start, item.compress_size, item.file_size)
                    cuts = {start + at for at, _ in live} | {end}
                if segments and start - segments[-1][1] < GAP:
                    segments[-1][1] = end
                else:
                    segments.append([start, end])
        chunks = []
        for start, end in segments:
            # Parts never cross an entry point, so that segments can be fetched on their own.
            edges = sorted({start, end} | {c for c in cuts if start < c < end})
            for low, high in zip(edges, edges[1:]):
                for at in range(low, high, CHUNK):
                    size = min(CHUNK, high - at)
                    file.seek(at)
                    chunks.append(f"{at}|{size}|{hashlib.sha256(file.read(size)).hexdigest()}")
    order = Path(__file__).with_name("boot-order.txt").read_text().splitlines()
    rank = {int(o): i for i, o in enumerate(l for l in order if l and l[0] != "#")}
    total = sum(int(c.split("|")[1]) for c in chunks)
    print(f"{name}: {len(files)} files, {len(chunks)} parts, {total/1e6:.1f} of {path.stat().st_size/1e6:.1f} MB")
    rows = lambda items: ",\n".join(f'        "{i}"' for i in items)
    return (f'    public static readonly Archive {name}=new Archive("{url}",{path.stat().st_size}L,new[]{{\n'
            f"{rows(files)}\n    }},new[]{{\n{rows(chunks)}\n    }});"
            + (f"\n    public static readonly string[] {name}Live={{\n" + rows(f"{a}|{o}|{rank.get(o, len(live))}" for a, o in live) + "\n    };" if live else ""))


def main():
    folder = Path(sys.argv[1])
    body = "\n".join(pin(*archive, folder) for archive in ARCHIVES)
    target = Path(__file__).resolve().parents[1] / "Packages.Generated.cs"
    target.write_text("// Generated by tools/packages.py from the original Google archives. Do not edit.\n"
                      f"static class Packages {{\n{body}\n}}\n", encoding="utf-8")


main()

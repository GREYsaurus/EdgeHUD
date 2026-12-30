"""Reads single files out of the game's own data folder on disk. Read-only, offline, and never touches the running game."""
import bisect
import struct
import zlib
from pathlib import Path


class Casc:
    def __init__(self, game: Path, product: str):
        self.data = game / "Data"
        lines = (game / ".build.info").read_text().splitlines()
        columns = [c.split("!")[0] for c in lines[0].split("|")]
        rows = [dict(zip(columns, line.split("|"))) for line in lines[1:]]
        build = next(r for r in rows if r["Product"] == product)
        self.version = build["Version"]
        key = build["Build Key"]
        config = {}
        for line in (self.data / "config" / key[:2] / key[2:4] / key).read_text().splitlines():
            if " = " in line:
                name, value = line.split(" = ", 1)
                config[name] = value.split()
        self._load_index()
        self._load_encoding(self.read_encoded(bytes.fromhex(config["encoding"][1])))
        self._load_root(self.read_content(bytes.fromhex(config["root"][0])))

    def _load_index(self):
        self.index = {}
        newest = {}
        for path in (self.data / "data").glob("*.idx"):
            bucket, version = path.stem[:2], path.stem[2:]
            if version > newest.get(bucket, ("",))[0]:
                newest[bucket] = (version, path)
        for _, path in newest.values():
            raw = path.read_bytes()
            header = struct.unpack_from("<I", raw, 0)[0]
            start = (8 + header + 15) & ~15
            size = struct.unpack_from("<I", raw, start)[0]
            for at in range(start + 8, start + 8 + size, 18):
                place = int.from_bytes(raw[at + 9:at + 14], "big")
                self.index[raw[at:at + 9]] = (place >> 30, place & 0x3FFFFFFF, struct.unpack_from("<I", raw, at + 14)[0])

    def read_encoded(self, ekey: bytes) -> bytes:
        archive, offset, size = self.index[ekey[:9]]
        with open(self.data / "data" / f"data.{archive:03}", "rb") as f:
            f.seek(offset + 30)
            return self._unpack(f.read(size - 30))

    def _unpack(self, raw: bytes) -> bytes:
        if raw[:4] != b"BLTE":
            raise ValueError("not a BLTE file")
        header = int.from_bytes(raw[4:8], "big")
        if header == 0:
            return self._chunk(raw[8:])
        count = int.from_bytes(raw[9:12], "big")
        out, at = [], header
        for i in range(count):
            size = int.from_bytes(raw[12 + i * 24:16 + i * 24], "big")
            out.append(self._chunk(raw[at:at + size]))
            at += size
        return b"".join(out)

    def _chunk(self, raw: bytes) -> bytes:
        kind = raw[:1]
        if kind == b"N":
            return raw[1:]
        if kind == b"Z":
            return zlib.decompress(raw[1:])
        if kind == b"F":
            return self._unpack(raw[1:])
        raise ValueError("encrypted" if kind == b"E" else f"unknown chunk {kind!r}")

    def _load_encoding(self, raw: bytes):
        if raw[:2] != b"EN":
            raise ValueError("not an encoding file")
        self.page_size = int.from_bytes(raw[5:7], "big") * 1024
        pages = int.from_bytes(raw[9:13], "big")
        strings = int.from_bytes(raw[18:22], "big")
        table = 22 + strings
        self.page_keys = [raw[table + i * 32:table + i * 32 + 16] for i in range(pages)]
        self.pages_at, self.encoding = table + pages * 32, raw

    def read_content(self, ckey: bytes) -> bytes:
        page = bisect.bisect_right(self.page_keys, ckey) - 1
        at = self.pages_at + page * self.page_size
        end = at + self.page_size
        while at < end and self.encoding[at]:
            count = self.encoding[at]
            if self.encoding[at + 6:at + 22] == ckey:
                for i in range(count):
                    ekey = self.encoding[at + 22 + i * 16:at + 38 + i * 16]
                    if ekey[:9] in self.index:
                        return self.read_encoded(ekey)
                raise KeyError("not installed")
            at += 22 + count * 16
        raise KeyError("unknown content")

    def _load_root(self, raw: bytes):
        at, version = 0, 0
        if raw[:4] == b"TSFM":
            size, version = struct.unpack_from("<II", raw, 4)
            at = size if size < 1000 else 12
            if size >= 1000:
                version = 0
        self.files = {}
        self.blocks = []
        while at < len(raw):
            if version >= 2:
                count, locale, flags, flags2, flags3 = struct.unpack_from("<IIIIB", raw, at)
                flags |= flags2 | flags3 << 17
                at += 17
            else:
                count, flags, locale = struct.unpack_from("<III", raw, at)
                at += 12
            self.blocks.append((count, locale, flags, at))
            at += count * 4 + count * 16 + (0 if flags & 0x10000000 else count * 8)
        self.root = raw

    def find(self, wanted: set[int]) -> dict[int, bytes]:
        """The content key of each wanted file id, the US English one when there are several."""
        found = {}
        for count, locale, flags, at in self.blocks:
            if not locale & 0x2:
                continue
            file_id = -1
            keys = at + count * 4
            for i, delta in enumerate(struct.unpack_from(f"<{count}i", self.root, at)):
                file_id += delta + 1
                if file_id in wanted and file_id not in found:
                    found[file_id] = self.root[keys + i * 16:keys + i * 16 + 16]
        return found

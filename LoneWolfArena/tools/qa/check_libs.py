#!/usr/bin/env python3
"""Checks the 64-bit libraries inside an APK or an App Bundle for phones with 16 KB memory pages.

zipalign -P 16 looks only at where a library lies in the zip. Such a phone also needs, in each
library (developer.android.com, "Support 16 KB page sizes"; Google Play takes no update without it
from 1 February 2027 on):
  - every LOAD segment aligned to 16 KB or more
  - the part that turns read-only once it is loaded (GNU_RELRO) ends on a 16 KB boundary or together
    with its LOAD segment: whatever else lay on that page could not be written any more, and the
    game would crash
An update of the engine or of a plugin can break either one. Both release builds ask this
(tools/build_apk.sh, Unity/Tools/build_apk.sh). Tests: tools/qa/test_release_tools.py.

  check_libs.py <app.apk | app.aab>     exit 1 with an ERROR line for each library that is not right
"""
import re
import struct
import sys
import zipfile

LIBRARY = re.compile(r"^(?:[^/]+/)?lib/(?:arm64-v8a|x86_64)/[^/]+\.so$")
PAGE = 0x4000
LOAD, RELRO = 1, 0x6474E552


def segments(lib):
    """The library's program headers: [(type, address, size in memory, alignment)]."""
    head = lib.read(1 << 16)
    if len(head) < 64 or head[:6] != b"\x7fELF\x02\x01":
        raise ValueError("no 64-bit library")
    at = struct.unpack_from("<Q", head, 32)[0]
    size, count = struct.unpack_from("<HH", head, 54)
    if at + size * count > len(head):
        head += lib.read()
    out = []
    for i in range(count):
        kind, _flags, _offset, address, _physical, _in_file, memory, align = struct.unpack_from("<IIQQQQQQ", head, at + i * size)
        out.append((kind, address, memory, align))
    return out


def problems(headers):
    """What is wrong with one library for 16 KB pages (an empty list when nothing is)."""
    loads = [h for h in headers if h[0] == LOAD]
    if not loads:
        return ["has no LOAD segment"]
    out = []
    least = min(align for _kind, _address, _size, align in loads)
    if least < PAGE:
        out.append("has a LOAD segment aligned to %d bytes, not 16384" % least)
    for kind, start, size, _align in headers:
        end = start + size
        if kind == RELRO and end % PAGE and not any(a <= start and a + s == end for _k, a, s, _l in loads):
            out.append("has writable data on the 16 KB page where its read-only part (GNU_RELRO) ends")
    return out


def check(path):
    out, count = [], 0
    with zipfile.ZipFile(path) as package:
        for entry in package.infolist():
            if not LIBRARY.match(entry.filename):
                continue
            count += 1
            try:
                with package.open(entry) as lib:
                    found = problems(segments(lib))
            except (ValueError, struct.error) as e:
                found = ["cannot be read (%s)" % e]
            out += ["%s %s" % (entry.filename, problem) for problem in found]
    if not count:
        out.append("no 64-bit library in " + path)
    return out, count


def main(argv):
    if len(argv) != 2:
        print(__doc__)
        return 2
    found, count = check(argv[1])
    for problem in found:
        print("ERROR: " + problem)
    if not found:
        print("16 KB pages: ok (%d 64-bit libraries)" % count)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

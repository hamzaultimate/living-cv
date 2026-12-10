"""Builds src/Portfolio.Web/Assets/Fonts/NotoSansCJK-Subset.otf: the Simplified Chinese face of Noto Sans CJK reduced to
  - the 3,755 level-1 hanzi of GB2312 (the everyday set; covers about 99.5% of running simplified Chinese text),
  - hiragana and katakana (U+3040-30FF), CJK punctuation and symbols (U+3000-303F) and the full-width forms (U+FF00-FFEF),
  - the general punctuation a CJK line uses (curly quotes, ellipsis, middle dot).
No layout features and no hinting. About 850 KB. Not covered on purpose: Hangul, traditional-only hanzi, the rarer
hanzi, and Japanese kanji outside GB2312 level 1 (the full face is 16 MB per weight, far over the repository's size budget).

The family name stays "Noto Sans CJK SC": the licence (SIL OFL 1.1) names no Reserved Font Name, so a subset may keep it.

Usage: python tools/fonts/make-cjk-subset.py <NotoSansCJK-Regular.ttc, or NotoSansCJKsc-Regular.otf> <output .otf>
Needs: pip install fonttools
Source used: Noto Sans CJK 2.004 (https://github.com/notofonts/noto-cjk), the "Noto Sans CJK SC" face.
"""
import sys
from fontTools import subset
from fontTools.ttLib import TTCollection, TTFont

source, target = sys.argv[1], sys.argv[2]


def gb2312_level1():
    """The 3,755 hanzi in rows 16-55 of GB2312 (lead bytes 0xB0-0xD7)."""
    chars = []
    for lead in range(0xB0, 0xD8):
        for trail in range(0xA1, 0xFF):
            try:
                chars.append(bytes([lead, trail]).decode("gb2312"))
            except UnicodeDecodeError:
                pass  # a few cells of the last row are unassigned
    return "".join(chars)


def load(path):
    if path.lower().endswith(".ttc"):
        for face in TTCollection(path).fonts:
            if face["name"].getDebugName(1) == "Noto Sans CJK SC":
                return face
        raise SystemExit("no 'Noto Sans CJK SC' face in " + path)
    return TTFont(path)


hanzi = gb2312_level1()
assert len(hanzi) == 3755, len(hanzi)
unicodes = {ord(c) for c in hanzi}
unicodes |= set(range(0x3000, 0x3040)) | set(range(0x3040, 0x3100)) | set(range(0xFF00, 0xFFF0))
unicodes |= {0x00B7, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026}

options = subset.Options()
options.layout_features = []
options.hinting = False
options.notdef_outline = True
options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14]

font = load(source)
subsetter = subset.Subsetter(options)
subsetter.populate(unicodes=sorted(unicodes))
subsetter.subset(font)
font.save(target)

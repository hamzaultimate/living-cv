"""Builds src/Portfolio.Web/Assets/Fonts/CvSymbols-Regular.ttf: DejaVu Sans reduced to the one glyph the CV prints
(U+25B8) and renamed "Cv Symbols", because the DejaVu licence requires a modified font to drop the original name.

Usage: python tools/fonts/make-cv-symbols.py <path to DejaVuSans.ttf> <output .ttf>
Needs: pip install fonttools
"""
import sys
from fontTools import subset
from fontTools.ttLib import TTFont

source, target = sys.argv[1], sys.argv[2]
options = subset.Options()
options.layout_features = []
options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14]
options.notdef_outline = True

font = TTFont(source)
subsetter = subset.Subsetter(options)
subsetter.populate(unicodes=[0x25B8])
subsetter.subset(font)

for record in font["name"].names:
    if record.nameID in (1, 16, 4):
        record.string = "Cv Symbols"
    elif record.nameID in (2, 17):
        record.string = "Regular"
    elif record.nameID == 6:
        record.string = "CvSymbols-Regular"
    elif record.nameID == 3:
        record.string = "CvSymbols-Regular-1"
font.save(target)

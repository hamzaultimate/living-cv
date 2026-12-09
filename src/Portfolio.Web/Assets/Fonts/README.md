# Fonts for the PDF CV and the share image

QuestPDF 2026.x reads no system fonts, so these ship with the app and are found by scanning the application folder.

| File | Source | Licence |
|---|---|---|
| `Inter-Regular.ttf`, `Inter-Bold.ttf` | Inter 4.1, `extras/ttf` of https://github.com/rsms/inter/releases/tag/v4.1 | SIL Open Font License 1.1 (`Inter-OFL.txt`) |
| `CvSymbols-Regular.ttf` | DejaVu Sans 2.37 reduced to U+25B8 and renamed "Cv Symbols" by `tools/fonts/make-cv-symbols.py` | Bitstream Vera / DejaVu licence (`CvSymbols-LICENSE.txt`) |
| `NotoSansCJK-Subset.otf` | Noto Sans CJK 2.004, the "Noto Sans CJK SC" face (https://github.com/notofonts/noto-cjk), reduced by `tools/fonts/make-cjk-subset.py` (about 850 KB) | SIL Open Font License 1.1, no Reserved Font Name (`NotoSansCJK-OFL.txt`) |

Inter has no "▸" glyph; the symbol font supplies it as a fallback. To change a font, replace the file, keep the family
names in `Services/PdfFonts.cs` in step with the names stored in the files, and run `PdfFontsTests`.

## What the CJK fallback covers (and what it does not)

`PdfFonts.Stack` lists the families in order, and QuestPDF draws each character with the first family that has it: Inter for Latin,
Greek and Cyrillic, "Cv Symbols" for "▸", then Noto Sans CJK SC. The subset has the 3,755 level-1 hanzi of GB2312 (everyday simplified
Chinese), hiragana and katakana, CJK punctuation and the full-width forms. It is regular weight only, so a bold name gets the
Chinese characters in regular weight.

It does **not** have Hangul, most traditional-only hanzi, rarer hanzi, or the Japanese kanji outside GB2312 level 1. Those, and Arabic,
Hebrew, Indic scripts, Thai and emoji, still print as boxes. The owner's CV check (`CvScriptCheck`, `/admin/cv`) lists the stored
fields that contain such characters, by asking the bundled fonts themselves (`PdfFonts.Undrawable`), so it stays right if a font is
added or replaced.

Size budget: 2 MB of font files in the repository in total (`PdfFontsTests`). The full CJK face is 16 MB per weight, which is why this
is a subset. Every font file needs its licence file beside it (`PdfFontsTests` checks that too).

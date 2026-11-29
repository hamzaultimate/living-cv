# Fonts for the PDF CV and the share image

QuestPDF 2026.x reads no system fonts, so these ship with the app and are found by scanning the application folder.

| File | Source | Licence |
|---|---|---|
| `Inter-Regular.ttf`, `Inter-Bold.ttf` | Inter 4.1, `extras/ttf` of https://github.com/rsms/inter/releases/tag/v4.1 | SIL Open Font License 1.1 (`Inter-OFL.txt`) |
| `CvSymbols-Regular.ttf` | DejaVu Sans 2.37 reduced to U+25B8 and renamed "Cv Symbols" by `tools/fonts/make-cv-symbols.py` | Bitstream Vera / DejaVu licence (`CvSymbols-LICENSE.txt`) |

Inter has no "▸" glyph; the symbol font supplies it as a fallback. To change a font, replace the file, keep the family
names in `Services/PdfFonts.cs` in step with the names stored in the files, and run `PdfFontsTests`.

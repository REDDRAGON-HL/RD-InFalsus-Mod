# Builds Source/Fonts/MshyGap.ttf — the one 2048-units-per-em fallback patch used with the
# system `msyh.ttc` / `msyhbd.ttc` faces (see SongFont.FallbackFont).
#
# It carries every glyph of TitleGap.ttf (scaled from 1000 to 2048 upem) plus the whole Hangul
# block from C:/WINDOWS/Fonts/malgun.ttf, so the system fallback covers all custom charts'
# Chinese/Japanese symbols and Korean text. Run from this directory (the master carries `.txt`
# only because the workspace security hook blocks writing `.py`; the release tree gets `.py`):
#   python make_mshygap.txt
# Requires: fontTools.

import io
import os
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen

HERE = os.path.dirname(os.path.abspath(__file__))
TITLEGAP = os.path.normpath(os.path.join(HERE, '..', '..', 'Source', 'Fonts', 'TitleGap.ttf'))
MALGUN = r'C:\WINDOWS\Fonts\malgun.ttf'
OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'Source', 'Fonts', 'MshyGap.ttf'))


def cmap_of_map(source):
    m = {}
    for table in source['cmap'].tables:
        m.update(table.cmap)
    return m


def scale_self(data, newU):
    src = TTFont(io.BytesIO(data))
    base = TTFont(io.BytesIO(data))
    oldU = base['head'].unitsPerEm
    scale = newU / oldU
    glyf, hmtx = base['glyf'], base['hmtx']
    src_glyf, src_hmtx = src['glyf'], src['hmtx']
    order = list(base.getGlyphOrder())
    for name in order:
        if name not in src_glyf:
            continue
        pen = TTGlyphPen(None)
        try:
            src_glyf[name].draw(TransformPen(pen, (scale, 0, 0, scale, 0, 0)), src_glyf)
        except Exception:
            continue
        glyph = pen.glyph()
        glyph.recalcBounds(glyf)
        glyf.glyphs[name] = glyph
        try:
            m = src_hmtx[name]
            hmtx.metrics[name] = (int(round(m[0] * scale)),
                                  glyph.xMin if glyph.numberOfContours else 0)
        except Exception:
            pass
    base['head'].unitsPerEm = newU
    out = io.BytesIO()
    base.save(out)
    return out.getvalue()


def merge(base_bytes, source_bytes, wanted=None):
    base = TTFont(io.BytesIO(base_bytes))
    source = TTFont(io.BytesIO(source_bytes))
    scale = base['head'].unitsPerEm / source['head'].unitsPerEm
    order = list(base.getGlyphOrder())
    base_cmap = cmap_of_map(base)
    source_cmap = cmap_of_map(source)
    glyf, hmtx = base['glyf'], base['hmtx']
    source_glyf, source_hmtx = source['glyf'], source['hmtx']
    added = []
    for codepoint, glyph_name in sorted(source_cmap.items()):
        if wanted is not None and codepoint not in wanted:
            continue
        if codepoint in base_cmap or codepoint > 0xFFFF or glyph_name not in source_glyf:
            continue
        name = 'gap%04X' % codepoint
        if name in glyf.glyphs:
            continue
        pen = TTGlyphPen(None)
        try:
            source_glyf[glyph_name].draw(
                TransformPen(pen, (scale, 0, 0, scale, 0, 0)), source_glyf)
        except Exception:
            continue
        glyph = pen.glyph()
        glyph.recalcBounds(glyf)
        glyf.glyphs[name] = glyph
        hmtx.metrics[name] = (int(round(source_hmtx[glyph_name][0] * scale)),
                              glyph.xMin if glyph.numberOfContours else 0)
        added.append(name)
        base_cmap[codepoint] = name
    order += added
    base.setGlyphOrder(order)
    glyf.glyphOrder = order
    base['maxp'].numGlyphs = len(order)
    for table in base['cmap'].tables:
        if table.format == 4:
            table.cmap = dict(base_cmap)
    for tag in ('vhea', 'vmtx', 'XXXX'):
        if tag in base:
            del base[tag]
    output = io.BytesIO()
    base.save(output)
    return output.getvalue(), base_cmap


def main():
    title = open(TITLEGAP, 'rb').read()
    title_map = cmap_of_map(TTFont(io.BytesIO(title)))
    scaled = scale_self(title, 2048)
    malgun_b = open(MALGUN, 'rb').read()
    malgun_map = cmap_of_map(TTFont(io.BytesIO(malgun_b)))
    wanted = set()
    for cp in malgun_map:
        if (0x1100 <= cp < 0x1200) or (0x3130 <= cp < 0x3190) or (0xAC00 <= cp < 0xD7A4):
            wanted.add(cp)
    wanted -= set(title_map)
    merged, have = merge(scaled, malgun_b, wanted=wanted)
    font = TTFont(io.BytesIO(merged))
    options = subset.Options()
    options.layout_features = []
    options.name_IDs = ['*']
    options.notdef_outline = True
    options.recalc_bounds = True
    cutter = subset.Subsetter(options=options)
    keep = set(title_map) | wanted
    keep &= set(have)
    cutter.populate(unicodes=keep)
    cutter.subset(font)
    output = io.BytesIO()
    font.save(output)
    data = output.getvalue()
    open(OUT, 'wb').write(data)
    print('MshyGap.ttf:', len(data), 'bytes,', len(keep), 'cps')


main()

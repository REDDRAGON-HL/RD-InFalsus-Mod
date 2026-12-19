# Builds the 1.5 Shingo display faces with the missing glyphs merged in.
#
# The 1.5 game's Shingo faces are OpenType/CFF; the mod cannot append glyphs into CFF at
# run time. This tool draws every needed character from the 1.5 Shingo face (and a few
# missing CJK from the shipped vivoSans face, TitleGap for the rest) into a TrueType face
# and writes it to Source/Fonts.  Source faces are the raw 1.5 assets dumped from the
# running game into _scratch/font_dump.

import glob
import io
import os
import sys

from fontTools.ttLib import TTFont
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen

ROOT = r'D:\-ZM\storehouse\py\In Falsus'
GAME = os.path.join('D:' + os.sep, 'Steam', 'steamapps', 'common', 'In Falsus')
DUMP = os.path.join(ROOT, '_scratch', 'font_dump')
OUT = os.path.join(ROOT, 'custom_song', 'Source', 'Fonts')
GAP = os.path.join(OUT, 'TitleGap.ttf')


def wanted_characters():
    chars = set(range(0x20, 0x7F))
    info = os.path.join(ROOT, 'Resource', 'output', 'info')
    for name in ('dynamic_string_mapping.json', 'songs.json'):
        try:
            txt = open(os.path.join(info, name), encoding='utf-8-sig').read()
        except Exception:
            continue
        for ch in txt:
            cp = ord(ch)
            if cp >= 0x80:
                chars.add(cp)
    for f in glob.glob(os.path.join(GAME, 'Charts', '**', 'if'), recursive=True):
        try:
            txt = open(f, encoding='utf-8-sig').read()
        except Exception:
            continue
        for ch in txt:
            cp = ord(ch)
            if cp >= 0x80:
                chars.add(cp)
    return chars


def cmap_of(font, *tables):
    out = {}
    for table in tables:
        try:
            out.update(table.cmap)
        except Exception:
            pass
    return out


def base_metrics(font):
    cm = {}
    for table in font['cmap'].tables:
        try:
            cm.update(table.cmap)
        except Exception:
            pass
    return cm


def merge_cff(base_bytes, source_bytes, wanted):
    base = TTFont(io.BytesIO(base_bytes))
    source = TTFont(io.BytesIO(source_bytes))
    scale = base['head'].unitsPerEm / source['head'].unitsPerEm

    order = list(base.getGlyphOrder())
    base_cmap = base_metrics(base)
    source_cmap = source.getBestCmap()
    gs = source.getGlyphSet()
    glyf, hmtx = base['glyf'], base['hmtx']
    added = []
    done = 0

    for cp, gname in sorted(source_cmap.items()):
        if cp not in wanted or cp in base_cmap:
            continue
        try:
            pen = TTGlyphPen(None)
            gs[gname].draw(TransformPen(pen, (scale, 0, 0, scale, 0, 0)))
            glyph = pen.glyph()
            glyph.recalcBounds(glyf)
            name = 'shin%04X' % cp
            if name in glyf.glyphs:
                continue
            glyf.glyphs[name] = glyph
            m = source['hmtx'][gname]
            hmtx.metrics[name] = (int(round(m[0] * scale)),
                                  glyph.xMin if glyph.numberOfContours else 0)
            added.append(name)
            base_cmap[cp] = name
            done += 1
        except Exception:
            continue

    order += added
    base.setGlyphOrder(order)
    glyf.glyphOrder = order
    base['maxp'].numGlyphs = len(order)
    for table in base['cmap'].tables:
        if table.format == 4:
            table.cmap = dict(base_cmap)
    for tag in ('vhea', 'vmtx', 'CFF '):
        if tag in base:
            del base[tag]
    output = io.BytesIO()
    base.save(output)
    return output.getvalue(), done


def merge_ttf(base_bytes, source_bytes, wanted):
    base = TTFont(io.BytesIO(base_bytes))
    source = TTFont(io.BytesIO(source_bytes))
    scale = base['head'].unitsPerEm / source['head'].unitsPerEm

    order = list(base.getGlyphOrder())
    base_cmap = base_metrics(base)
    source_cmap = source.getBestCmap()
    glyf, hmtx = base['glyf'], base['hmtx']
    source_glyf, source_hmtx = source['glyf'], source['hmtx']
    added = []
    done = 0

    for cp, gname in sorted(source_cmap.items()):
        if cp not in wanted or cp in base_cmap or cp > 0xFFFF or gname not in source_glyf:
            continue
        try:
            pen = TTGlyphPen(None)
            source_glyf[gname].draw(
                TransformPen(pen, (scale, 0, 0, scale, 0, 0)), source_glyf)
            glyph = pen.glyph()
            glyph.recalcBounds(glyf)
            name = 'vivo%04X' % cp
            if name in glyf.glyphs:
                continue
            glyf.glyphs[name] = glyph
            hmtx.metrics[name] = (int(round(source_hmtx[gname][0] * scale)),
                                  glyph.xMin if glyph.numberOfContours else 0)
            added.append(name)
            base_cmap[cp] = name
            done += 1
        except Exception:
            continue

    order += added
    base.setGlyphOrder(order)
    glyf.glyphOrder = order
    base['maxp'].numGlyphs = len(order)
    for table in base['cmap'].tables:
        if table.format == 4:
            table.cmap = dict(base_cmap)
    for tag in ('vhea', 'vmtx', 'HVAR', 'fvar', 'gvar', 'STAT', 'avar', 'XXXX'):
        if tag in base:
            del base[tag]
    output = io.BytesIO()
    base.save(output)
    return output.getvalue(), done


def strip_var(data):
    if len(data) < 12 or data[:4] != b'\x00\x01\x00\x00':
        return data
    buf = bytearray(data)
    count = (buf[4] << 8) | buf[5]
    for i in range(count):
        rec = 12 + i * 16
        tag = bytes(buf[rec:rec + 4])
        if tag in (b'HVAR', b'fvar', b'gvar', b'STAT', b'avar'):
            for k in range(4):
                buf[rec + k] = 0x58
    return bytes(buf)


def main():
    wanted = wanted_characters()
    gap = open(GAP, 'rb').read()
    vivos = {
        'reg': strip_var(open(os.path.join(DUMP, 'vivoSansSCVF_partial400.ttf'), 'rb').read()),
        'bold': strip_var(open(os.path.join(DUMP, 'vivoSansSCVF_partial600.ttf'), 'rb').read()),
    }
    plan = (
        ('OT_PUDShinGoPr6N_Regular.ttf', 'ShingoMerged-Regular.ttf', 'reg'),
        ('AP_OTF_UDShinGoPr6N_DeBold.ttf', 'ShingoMerged-Bold.ttf', 'bold'),
        ('AP_OTF_UDShinGoPr6N_Light.ttf', 'ShingoMerged-Light.ttf', 'reg'),
    )
    for face, out_name, vkey in plan:
        raw = open(os.path.join(DUMP, face), 'rb').read()
        merged, n1 = merge_cff(gap, raw, wanted)
        merged, n2 = merge_ttf(merged, vivos[vkey], wanted)
        path = os.path.join(OUT, out_name)
        with open(path, 'wb') as f:
            f.write(merged)
        cm = len(base_metrics(TTFont(io.BytesIO(merged))))
        print('%s: shingo=%d vivo=%d total cmap=%d bytes=%d' %
              (out_name, n1, n2, cm, len(merged)), flush=True)


main()

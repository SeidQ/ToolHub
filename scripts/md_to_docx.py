"""Convert a requirements Markdown file (headings, paragraphs, tables, bullet lists,
**bold**, *italic*, `code`) to a formatted Word document.

Usage: python scripts/md_to_docx.py <input.md> <output.docx> [--image path --image-after "heading text"]
"""
import argparse
import re

from docx import Document
from docx.enum.section import WD_ORIENT
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

BRAND = RGBColor(0x1F, 0x3A, 0x5F)
HEADER_FILL = "1F3A5F"
ZEBRA_FILL = "EEF2F7"
FONT = "Calibri"

INLINE_RE = re.compile(r"(\*\*.+?\*\*|`.+?`|(?<![\w*])\*(?!\s).+?(?<!\s)\*(?![\w*]))")


def shade(cell, fill):
    tc_pr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill)
    tc_pr.append(shd)


def repeat_header(row):
    tr_pr = row._tr.get_or_add_trPr()
    el = OxmlElement("w:tblHeader")
    el.set(qn("w:val"), "true")
    tr_pr.append(el)


def add_runs(par, text, bold=False, color=None, size=None):
    text = text.replace("\\*", "*").replace("\\|", "|")
    for part in INLINE_RE.split(text):
        if not part:
            continue
        run_bold, italic, code = bold, False, False
        if part.startswith("**") and part.endswith("**") and len(part) > 4:
            part, run_bold = part[2:-2], True
        elif part.startswith("`") and part.endswith("`") and len(part) > 2:
            part, code = part[1:-1], True
        elif part.startswith("*") and part.endswith("*") and len(part) > 2:
            part, italic = part[1:-1], True
        r = par.add_run(part)
        r.bold = run_bold
        r.italic = italic
        if code:
            r.font.name = "Consolas"
            r._element.rPr.rFonts.set(qn("w:eastAsia"), "Consolas")
            r.font.size = Pt(8.5)
            r.font.color.rgb = RGBColor(0x8B, 0x1A, 0x1A)
        elif size:
            r.font.size = size
        if color is not None:
            r.font.color.rgb = color


def split_row(line):
    line = line.strip()
    if line.startswith("|"):
        line = line[1:]
    if line.endswith("|"):
        line = line[:-1]
    cells, cur, i = [], "", 0
    while i < len(line):
        if line[i] == "\\" and i + 1 < len(line) and line[i + 1] == "|":
            cur += "|"
            i += 2
            continue
        if line[i] == "|":
            cells.append(cur.strip())
            cur = ""
        else:
            cur += line[i]
        i += 1
    cells.append(cur.strip())
    return cells


def col_widths(rows, total_cm):
    ncol = len(rows[0])
    lens = [0] * ncol
    for r in rows:
        for i, c in enumerate(r[:ncol]):
            lens[i] = max(lens[i], min(len(c), 90))
    lens = [max(l, 4) for l in lens]
    s = sum(lens)
    w = [total_cm * l / s for l in lens]
    w = [max(x, 1.4) for x in w]
    k = total_cm / sum(w)
    return [x * k for x in w]


def add_table(doc, rows, total_cm):
    header, body = rows[0], rows[1:]
    ncol = len(header)
    t = doc.add_table(rows=1, cols=ncol)
    t.style = "Table Grid"
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    widths = col_widths(rows, total_cm)
    for i, h in enumerate(header):
        c = t.rows[0].cells[i]
        c.text = ""
        p = c.paragraphs[0]
        add_runs(p, h, bold=True, color=RGBColor(0xFF, 0xFF, 0xFF), size=Pt(9))
        shade(c, HEADER_FILL)
    repeat_header(t.rows[0])
    for ri, r in enumerate(body):
        cells = t.add_row().cells
        for i in range(ncol):
            val = r[i] if i < len(r) else ""
            p = cells[i].paragraphs[0]
            add_runs(p, val, size=Pt(9))
            if ri % 2 == 1:
                shade(cells[i], ZEBRA_FILL)
    for row in t.rows:
        for i, c in enumerate(row.cells):
            c.width = Cm(widths[i])
            for p in c.paragraphs:
                p.paragraph_format.space_after = Pt(0)
                p.paragraph_format.space_before = Pt(0)
    doc.add_paragraph().paragraph_format.space_after = Pt(2)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--image")
    ap.add_argument("--image-after")
    ap.add_argument("--image-caption", default="")
    a = ap.parse_args()

    doc = Document()
    sec = doc.sections[0]
    sec.orientation = WD_ORIENT.LANDSCAPE
    sec.page_width, sec.page_height = Cm(29.7), Cm(21.0)
    for side in ("left_margin", "right_margin"):
        setattr(sec, side, Cm(1.8))
    sec.top_margin = Cm(1.6)
    sec.bottom_margin = Cm(1.6)
    text_width = 29.7 - 3.6

    st = doc.styles["Normal"]
    st.font.name = FONT
    st.element.rPr.rFonts.set(qn("w:eastAsia"), FONT)
    st.font.size = Pt(10)
    for name, size in (("Title", 22), ("Heading 1", 15), ("Heading 2", 12.5), ("Heading 3", 11)):
        s = doc.styles[name]
        s.font.name = FONT
        s.element.rPr.rFonts.set(qn("w:eastAsia"), FONT)
        s.font.size = Pt(size)
        s.font.color.rgb = BRAND
        s.font.bold = True

    # footer with page numbers
    fp = sec.footer.paragraphs[0]
    fp.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = fp.add_run("OCM – Contact screen requirements   |   Page ")
    r.font.size = Pt(8)
    for code in ("PAGE",):
        r2 = fp.add_run()
        r2.font.size = Pt(8)
        b = OxmlElement("w:fldChar"); b.set(qn("w:fldCharType"), "begin")
        instr = OxmlElement("w:instrText"); instr.set(qn("xml:space"), "preserve"); instr.text = code
        e = OxmlElement("w:fldChar"); e.set(qn("w:fldCharType"), "end")
        r2._r.append(b); r2._r.append(instr); r2._r.append(e)

    with open(a.src, encoding="utf-8") as fh:
        lines = fh.read().splitlines()

    i, image_done = 0, False
    while i < len(lines):
        line = lines[i]
        s = line.strip()
        if not s or s == "---":
            i += 1
            continue
        if s.startswith("|"):
            block = []
            while i < len(lines) and lines[i].strip().startswith("|"):
                if not re.match(r"^\|\s*:?-{2,}", lines[i].strip()):
                    block.append(split_row(lines[i]))
                i += 1
            add_table(doc, block, text_width)
            continue
        if s.startswith("# "):
            p = doc.add_paragraph(style="Title")
            add_runs(p, s[2:], color=BRAND)
        elif s.startswith("## "):
            doc.add_heading(level=1).add_run(s[3:].replace("**", ""))
        elif s.startswith("### "):
            doc.add_heading(level=2).add_run(s[4:].replace("**", ""))
        elif s.startswith("- "):
            p = doc.add_paragraph(style="List Bullet")
            add_runs(p, s[2:])
        else:
            p = doc.add_paragraph()
            add_runs(p, s)
            p.paragraph_format.space_after = Pt(4)
        i += 1
        # insert the screenshot right after the paragraph/table that follows the chosen heading
        if a.image and not image_done and a.image_after and s.startswith("## ") and s[3:].startswith(a.image_after):
            # place after the next table: scan ahead and emit it first
            j = i
            while j < len(lines) and not lines[j].strip():
                j += 1
            if j < len(lines) and lines[j].strip().startswith("|"):
                block = []
                while j < len(lines) and lines[j].strip().startswith("|"):
                    if not re.match(r"^\|\s*:?-{2,}", lines[j].strip()):
                        block.append(split_row(lines[j]))
                    j += 1
                add_table(doc, block, text_width)
                i = j
            pic = doc.add_paragraph()
            pic.alignment = WD_ALIGN_PARAGRAPH.CENTER
            pic.add_run().add_picture(a.image, width=Cm(text_width - 1))
            if a.image_caption:
                cap = doc.add_paragraph()
                cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
                cr = cap.add_run(a.image_caption)
                cr.italic = True
                cr.font.size = Pt(9)
            image_done = True

    doc.core_properties.title = "OCM – Contact screen: Functional Requirements"
    doc.core_properties.author = "SGAZIYEV"
    doc.save(a.dst)
    print("saved", a.dst)


if __name__ == "__main__":
    main()

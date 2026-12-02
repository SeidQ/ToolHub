import sys
from docx import Document

d = Document(sys.argv[1])
heads = [p.text for p in d.paragraphs if p.style.name.startswith(("Heading", "Title"))]
print("headings:", len(heads))
for h in heads:
    print("  ", h)
print("tables:", len(d.tables), "rows:", [len(t.rows) for t in d.tables])
print("images:", len(d.inline_shapes))
left = []
for p in d.paragraphs:
    if "**" in p.text or "`" in p.text:
        left.append(p.text[:80])
for t in d.tables:
    for r in t.rows:
        for c in r.cells:
            if "**" in c.text or "`" in c.text:
                left.append(c.text[:80])
print("leftover markdown:", len(left))
for x in left[:10]:
    print("  ", x)
sec = d.sections[0]
print("page cm:", round(sec.page_width.cm, 1), "x", round(sec.page_height.cm, 1))

# -*- coding: utf-8 -*-
"""
Sinh file Word từ Markdown phân tích WebApp.API.
Yêu cầu: python-docx >= 1.0
Cách chạy:
    python build_api_analysis_docx.py
"""
import re
import os
from docx import Document
from docx.shared import Pt, Cm, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_LINE_SPACING, WD_BREAK
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.section import WD_SECTION
from docx.oxml.ns import qn
from docx.oxml import OxmlElement

BASE = os.path.dirname(os.path.abspath(__file__))
MD_PATH = os.path.join(BASE, "PHAN_TICH_API_5_MAN_HINH_TRAN_DUY_LONG.md")
DOCX_PATH = os.path.join(BASE, "PHAN_TICH_API_5_MAN_HINH_TRAN_DUY_LONG.docx")

RED = RGBColor(0xC6, 0x28, 0x28)
DARK_RED = RGBColor(0x8E, 0x1B, 0x1B)
GREY = RGBColor(0x59, 0x59, 0x59)
CODE_COLOR = RGBColor(0xB7, 0x1C, 0x1C)
BODY_FONT = "Calibri"
CODE_FONT = "Consolas"


# ----------------------------------------------------------------------------
# Helpers XML
# ----------------------------------------------------------------------------
def set_run_font(run, name=BODY_FONT, size=None, bold=None, italic=None, color=None):
    run.font.name = name
    rpr = run._element.get_or_add_rPr()
    rfonts = rpr.find(qn("w:rFonts"))
    if rfonts is None:
        rfonts = OxmlElement("w:rFonts")
        rpr.append(rfonts)
    for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
        rfonts.set(qn(attr), name)
    if size is not None:
        run.font.size = Pt(size)
    if bold is not None:
        run.bold = bold
    if italic is not None:
        run.italic = italic
    if color is not None:
        run.font.color.rgb = color


def shade_run(run, fill="F2F2F2"):
    rpr = run._element.get_or_add_rPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill)
    rpr.append(shd)


def shade_cell(cell, fill):
    tcPr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill)
    tcPr.append(shd)


def set_cell_margins(cell, top=40, start=70, bottom=40, end=70):
    tcPr = cell._tc.get_or_add_tcPr()
    mar = OxmlElement("w:tcMar")
    for tag, val in (("top", top), ("start", start), ("bottom", bottom), ("end", end)):
        el = OxmlElement(f"w:{tag}")
        el.set(qn("w:w"), str(val))
        el.set(qn("w:type"), "dxa")
        mar.append(el)
    tcPr.append(mar)


def set_repeat_table_header(row):
    trPr = row._tr.get_or_add_trPr()
    tblHeader = OxmlElement("w:tblHeader")
    tblHeader.set(qn("w:val"), "true")
    trPr.append(tblHeader)


def set_cant_split(row):
    trPr = row._tr.get_or_add_trPr()
    cantSplit = OxmlElement("w:cantSplit")
    cantSplit.set(qn("w:val"), "true")
    trPr.append(cantSplit)


def set_table_borders(table, color="BFBFBF", size=4):
    tbl = table._tbl
    tblPr = tbl.tblPr
    borders = OxmlElement("w:tblBorders")
    for edge in ("top", "left", "bottom", "right", "insideH", "insideV"):
        el = OxmlElement(f"w:{edge}")
        el.set(qn("w:val"), "single")
        el.set(qn("w:sz"), str(size))
        el.set(qn("w:space"), "0")
        el.set(qn("w:color"), color)
        borders.append(el)
    tblPr.append(borders)


def remove_table_borders(table):
    tbl = table._tbl
    tblPr = tbl.tblPr
    borders = OxmlElement("w:tblBorders")
    for edge in ("top", "left", "bottom", "right", "insideH", "insideV"):
        el = OxmlElement(f"w:{edge}")
        el.set(qn("w:val"), "nil")
        borders.append(el)
    tblPr.append(borders)


def add_page_number(paragraph):
    run = paragraph.add_run()
    fld1 = OxmlElement("w:fldChar")
    fld1.set(qn("w:fldCharType"), "begin")
    instr = OxmlElement("w:instrText")
    instr.set(qn("xml:space"), "preserve")
    instr.text = " PAGE "
    fld2 = OxmlElement("w:fldChar")
    fld2.set(qn("w:fldCharType"), "separate")
    txt = OxmlElement("w:t")
    txt.text = "1"
    fld3 = OxmlElement("w:fldChar")
    fld3.set(qn("w:fldCharType"), "end")
    run._r.append(fld1)
    run._r.append(instr)
    run._r.append(fld2)
    run._r.append(txt)
    run._r.append(fld3)
    set_run_font(run, BODY_FONT, 9, color=GREY)


def add_field(paragraph, instruction, placeholder=""):
    run = paragraph.add_run()
    fld1 = OxmlElement("w:fldChar")
    fld1.set(qn("w:fldCharType"), "begin")
    instr = OxmlElement("w:instrText")
    instr.set(qn("xml:space"), "preserve")
    instr.text = instruction
    fld2 = OxmlElement("w:fldChar")
    fld2.set(qn("w:fldCharType"), "separate")
    txt = OxmlElement("w:t")
    txt.text = placeholder
    fld3 = OxmlElement("w:fldChar")
    fld3.set(qn("w:fldCharType"), "end")
    run._r.append(fld1)
    run._r.append(instr)
    run._r.append(fld2)
    run._r.append(txt)
    run._r.append(fld3)


def add_bottom_border(paragraph, color="C62828", size=8):
    pPr = paragraph._p.get_or_add_pPr()
    pbdr = OxmlElement("w:pBdr")
    bottom = OxmlElement("w:bottom")
    bottom.set(qn("w:val"), "single")
    bottom.set(qn("w:sz"), str(size))
    bottom.set(qn("w:space"), "4")
    bottom.set(qn("w:color"), color)
    pbdr.append(bottom)
    pPr.append(pbdr)


def add_left_border(paragraph, color="C62828", size=12):
    pPr = paragraph._p.get_or_add_pPr()
    pbdr = OxmlElement("w:pBdr")
    left = OxmlElement("w:left")
    left.set(qn("w:val"), "single")
    left.set(qn("w:sz"), str(size))
    left.set(qn("w:space"), "6")
    left.set(qn("w:color"), color)
    pbdr.append(left)
    pPr.append(pbdr)


def add_paragraph_shading(paragraph, fill="F7F7F7"):
    pPr = paragraph._p.get_or_add_pPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill)
    pPr.append(shd)


def keep_with_next(paragraph):
    pPr = paragraph._p.get_or_add_pPr()
    el = OxmlElement("w:keepNext")
    pPr.append(el)


# ----------------------------------------------------------------------------
# Inline markdown
# ----------------------------------------------------------------------------
INLINE_RE = re.compile(r"(\*\*.+?\*\*|`[^`]+?`|\*[^*\n]+?\*)")


def add_inline(paragraph, text, base_size=11, base_color=None, bold_all=False):
    text = text.replace("\\|", "|")
    pos = 0
    for m in INLINE_RE.finditer(text):
        if m.start() > pos:
            run = paragraph.add_run(text[pos:m.start()])
            set_run_font(run, BODY_FONT, base_size, bold=bold_all, color=base_color)
        token = m.group(0)
        if token.startswith("**") and token.endswith("**") and len(token) > 4:
            run = paragraph.add_run(token[2:-2])
            set_run_font(run, BODY_FONT, base_size, bold=True, color=base_color)
        elif token.startswith("`") and token.endswith("`") and len(token) > 2:
            run = paragraph.add_run(token[1:-1])
            set_run_font(run, CODE_FONT, base_size - 1, color=CODE_COLOR)
            shade_run(run, "F2F2F2")
        elif token.startswith("*") and token.endswith("*") and len(token) > 2:
            run = paragraph.add_run(token[1:-1])
            set_run_font(run, BODY_FONT, base_size, italic=True, bold=bold_all, color=base_color)
        pos = m.end()
    if pos < len(text):
        run = paragraph.add_run(text[pos:])
        set_run_font(run, BODY_FONT, base_size, bold=bold_all, color=base_color)


# ----------------------------------------------------------------------------
# Document setup
# ----------------------------------------------------------------------------
def setup_styles(doc):
    normal = doc.styles["Normal"]
    normal.font.name = BODY_FONT
    normal.font.size = Pt(11)
    rpr = normal.element.get_or_add_rPr()
    rfonts = rpr.find(qn("w:rFonts"))
    if rfonts is None:
        rfonts = OxmlElement("w:rFonts")
        rpr.append(rfonts)
    for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
        rfonts.set(qn(attr), BODY_FONT)
    lang = OxmlElement("w:lang")
    lang.set(qn("w:val"), "vi-VN")
    rpr.append(lang)
    pf = normal.paragraph_format
    pf.space_before = Pt(0)
    pf.space_after = Pt(6)
    pf.line_spacing = 1.15
    pf.alignment = WD_ALIGN_PARAGRAPH.LEFT

    specs = {
        "Heading 1": (18, RED, 18, 8),
        "Heading 2": (14, DARK_RED, 14, 6),
        "Heading 3": (12, RGBColor(0x33, 0x33, 0x33), 10, 4),
        "Heading 4": (11, RGBColor(0x33, 0x33, 0x33), 8, 3),
    }
    for name, (size, color, before, after) in specs.items():
        st = doc.styles[name]
        st.font.name = BODY_FONT
        st.font.size = Pt(size)
        st.font.bold = True
        st.font.color.rgb = color
        st.paragraph_format.space_before = Pt(before)
        st.paragraph_format.space_after = Pt(after)
        st.paragraph_format.keep_with_next = True
        st.paragraph_format.line_spacing = 1.05
        r = st.element.get_or_add_rPr()
        rf = r.find(qn("w:rFonts"))
        if rf is None:
            rf = OxmlElement("w:rFonts")
            r.append(rf)
        for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
            rf.set(qn(attr), BODY_FONT)


def setup_section(doc):
    section = doc.sections[0]
    section.page_width = Cm(21.0)
    section.page_height = Cm(29.7)
    section.top_margin = Cm(2.0)
    section.bottom_margin = Cm(1.8)
    section.left_margin = Cm(2.2)
    section.right_margin = Cm(2.0)
    section.header_distance = Cm(1.0)
    section.footer_distance = Cm(1.0)
    section.different_first_page_header_footer = True
    return section


def setup_header_footer(section, doc_title):
    header = section.header
    p = header.paragraphs[0]
    p.text = ""
    p.alignment = WD_ALIGN_PARAGRAPH.LEFT
    run = p.add_run(doc_title)
    set_run_font(run, BODY_FONT, 8.5, color=GREY)
    add_bottom_border(p, "D9D9D9", 4)

    footer = section.footer
    fp = footer.paragraphs[0]
    fp.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r1 = fp.add_run("Trang ")
    set_run_font(r1, BODY_FONT, 9, color=GREY)
    add_page_number(fp)
    r2 = fp.add_run(" / ")
    set_run_font(r2, BODY_FONT, 9, color=GREY)
    run = fp.add_run()
    add_field(fp, " NUMPAGES ", "1")
    set_run_font(run, BODY_FONT, 9, color=GREY)


# ----------------------------------------------------------------------------
# Cover
# ----------------------------------------------------------------------------
def build_cover(doc):
    for _ in range(3):
        doc.add_paragraph()

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = p.add_run("BÁO CÁO PHÂN TÍCH MÃ NGUỒN")
    set_run_font(run, BODY_FONT, 13, bold=True, color=GREY)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(10)
    run = p.add_run("WEBAPP.API")
    set_run_font(run, BODY_FONT, 34, bold=True, color=RED)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = p.add_run("PHẠM VI 5 MÀN HÌNH")
    set_run_font(run, BODY_FONT, 20, bold=True, color=DARK_RED)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = p.add_run("Phân hệ Trần Duy Long — MH01 · MH02 · MH03 · MH10 · MH13")
    set_run_font(run, BODY_FONT, 12, italic=True, color=GREY)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(6)
    run = p.add_run("Ứng dụng Android com.webbansach.app  ·  ASP.NET Core 8  ·  EF Core  ·  SQL Server")
    set_run_font(run, BODY_FONT, 10, color=GREY)

    # Đường kẻ trang trí
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(18)
    p.paragraph_format.space_after = Pt(18)
    add_bottom_border(p, "C62828", 12)

    info = [
        ("Loại tài liệu", "Phân tích mã nguồn backend phục vụ 5 màn hình"),
        ("Đối tượng đọc", "Giảng viên hướng dẫn, hội đồng bảo vệ, thành viên dự án"),
        ("Máy chủ phân tích", "WebApp.Api — .NET 8, EF Core, SQL Server"),
        ("Ứng dụng client", "Android Java — Retrofit 2, OkHttp 4, Gson"),
        ("Cơ sở dữ liệu", "WebBanSachVanHoaTruyenThong"),
        ("Phiên bản", "1.0"),
        ("Ngày lập", "23/11/2026"),
        ("Người lập", "Trần Duy Long"),
    ]
    table = doc.add_table(rows=0, cols=2)
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False
    set_table_borders(table, "E0E0E0", 4)
    for k, v in info:
        row = table.add_row()
        c0, c1 = row.cells
        c0.width = Cm(4.8)
        c1.width = Cm(10.2)
        for cell in (c0, c1):
            set_cell_margins(cell, 70, 100, 70, 100)
        shade_cell(c0, "F7F7F7")
        p0 = c0.paragraphs[0]
        r0 = p0.add_run(k)
        set_run_font(r0, BODY_FONT, 9.5, bold=True, color=DARK_RED)
        p1 = c1.paragraphs[0]
        r1 = p1.add_run(v)
        set_run_font(r1, BODY_FONT, 9.5)

    for _ in range(3):
        doc.add_paragraph()
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = p.add_run("TP. Hồ Chí Minh — Tháng 11 năm 2026")
    set_run_font(run, BODY_FONT, 10, italic=True, color=GREY)

    doc.add_page_break()


def build_toc(doc):
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = p.add_run("MỤC LỤC")
    set_run_font(run, BODY_FONT, 18, bold=True, color=RED)
    add_bottom_border(p, "C62828", 8)
    p.paragraph_format.space_after = Pt(14)

    note = doc.add_paragraph()
    note.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = note.add_run("(Nhấn chuột phải vào mục lục và chọn Update Field, hoặc nhấn F9, để Word cập nhật số trang)")
    set_run_font(r, BODY_FONT, 9, italic=True, color=GREY)

    p = doc.add_paragraph()
    add_field(p, ' TOC \\o "1-3" \\h \\z \\u ', "Mục lục sẽ được cập nhật khi mở bằng Microsoft Word.")
    doc.add_page_break()


# ----------------------------------------------------------------------------
# Table builder
# ----------------------------------------------------------------------------
def split_row(line):
    """Tách dòng bảng theo dấu | nhưng bỏ qua \\|"""
    line = line.strip()
    if line.startswith("|"):
        line = line[1:]
    if line.endswith("|") and not line.endswith("\\|"):
        line = line[:-1]
    parts = re.split(r"(?<!\\)\|", line)
    return [p.strip() for p in parts]


def is_separator_row(line):
    return bool(re.match(r"^\|?[\s:\-|]+\|?$", line.strip())) and "-" in line


def add_table(doc, rows):
    if not rows:
        return
    header = split_row(rows[0])
    body = [split_row(r) for r in rows[1:] if not is_separator_row(r)]
    ncols = max(len(header), max((len(r) for r in body), default=0))
    if ncols == 0:
        return
    header += [""] * (ncols - len(header))
    body = [r + [""] * (ncols - len(r)) for r in body]

    font_size = 9 if ncols <= 5 else 8
    table = doc.add_table(rows=1, cols=ncols)
    table.style = "Table Grid"
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = True

    hdr = table.rows[0]
    set_repeat_table_header(hdr)
    set_cant_split(hdr)
    for i, text in enumerate(header):
        cell = hdr.cells[i]
        shade_cell(cell, "C62828")
        set_cell_margins(cell, 50, 70, 50, 70)
        p = cell.paragraphs[0]
        p.paragraph_format.space_after = Pt(0)
        p.paragraph_format.line_spacing = 1.0
        add_inline(p, text, base_size=font_size, base_color=RGBColor(0xFF, 0xFF, 0xFF), bold_all=True)
        for run in p.runs:
            run.bold = True
            run.font.color.rgb = RGBColor(0xFF, 0xFF, 0xFF)

    for ri, row_data in enumerate(body):
        row = table.add_row()
        for ci, text in enumerate(row_data):
            cell = row.cells[ci]
            set_cell_margins(cell, 40, 70, 40, 70)
            if ri % 2 == 1:
                shade_cell(cell, "F7F7F7")
            p = cell.paragraphs[0]
            p.paragraph_format.space_after = Pt(0)
            p.paragraph_format.line_spacing = 1.0
            add_inline(p, text, base_size=font_size)

    # khoảng trống sau bảng
    sp = doc.add_paragraph()
    sp.paragraph_format.space_after = Pt(4)
    sp.paragraph_format.space_before = Pt(0)


def add_code_block(doc, lines):
    if not lines:
        return
    table = doc.add_table(rows=1, cols=1)
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    remove_table_borders(table)
    cell = table.rows[0].cells[0]
    shade_cell(cell, "F5F5F5")
    set_cell_margins(cell, 80, 120, 80, 120)
    cell.width = Cm(16.5)
    first = True
    for line in lines:
        p = cell.paragraphs[0] if first else cell.add_paragraph()
        first = False
        p.paragraph_format.space_before = Pt(0)
        p.paragraph_format.space_after = Pt(0)
        p.paragraph_format.line_spacing = 1.0
        run = p.add_run(line if line else " ")
        set_run_font(run, CODE_FONT, 8.2, color=RGBColor(0x21, 0x21, 0x21))
    sp = doc.add_paragraph()
    sp.paragraph_format.space_after = Pt(4)
    sp.paragraph_format.space_before = Pt(0)


# ----------------------------------------------------------------------------
# Markdown renderer
# ----------------------------------------------------------------------------
def render_markdown(doc, lines):
    i = 0
    first_h1 = True
    n = len(lines)
    while i < n:
        line = lines[i].rstrip("\n")
        stripped = line.strip()

        # Code fence
        if stripped.startswith("```"):
            i += 1
            code = []
            while i < n and not lines[i].strip().startswith("```"):
                code.append(lines[i].rstrip("\n"))
                i += 1
            i += 1
            add_code_block(doc, code)
            continue

        # Blank
        if not stripped:
            i += 1
            continue

        # Horizontal rule
        if re.match(r"^-{3,}$", stripped):
            p = doc.add_paragraph()
            p.paragraph_format.space_before = Pt(4)
            p.paragraph_format.space_after = Pt(8)
            add_bottom_border(p, "E0E0E0", 6)
            i += 1
            continue

        # Headings
        m = re.match(r"^(#{1,4})\s+(.*)$", stripped)
        if m:
            level = len(m.group(1))
            text = m.group(2).strip()
            if level == 1:
                if not first_h1:
                    doc.add_page_break()
                first_h1 = False
                p = doc.add_paragraph(style="Heading 1")
                add_inline(p, text, base_size=18, base_color=RED, bold_all=True)
                for run in p.runs:
                    run.bold = True
                    run.font.color.rgb = RED
                add_bottom_border(p, "C62828", 10)
            else:
                style = f"Heading {level}"
                p = doc.add_paragraph(style=style)
                size = {2: 14, 3: 12, 4: 11}[level]
                color = DARK_RED if level == 2 else RGBColor(0x33, 0x33, 0x33)
                add_inline(p, text, base_size=size, base_color=color, bold_all=True)
                for run in p.runs:
                    run.bold = True
                    run.font.color.rgb = color
            i += 1
            continue

        # Table
        if stripped.startswith("|") and i + 1 < n and is_separator_row(lines[i + 1]):
            rows = [line]
            i += 1
            while i < n and lines[i].strip().startswith("|"):
                rows.append(lines[i].rstrip("\n"))
                i += 1
            add_table(doc, rows)
            continue

        # Blockquote
        if stripped.startswith(">"):
            content = stripped.lstrip(">").strip()
            p = doc.add_paragraph()
            p.paragraph_format.left_indent = Cm(0.5)
            p.paragraph_format.space_before = Pt(4)
            p.paragraph_format.space_after = Pt(8)
            add_left_border(p, "C62828", 12)
            add_paragraph_shading(p, "FDF3F3")
            add_inline(p, content, base_size=10.5, base_color=RGBColor(0x5D, 0x1A, 0x1A))
            i += 1
            continue

        # Ordered list
        m = re.match(r"^(\s*)(\d+)\.\s+(.*)$", line)
        if m:
            indent = len(m.group(1)) // 2
            p = doc.add_paragraph(style="List Number")
            p.paragraph_format.left_indent = Cm(0.6 + 0.6 * indent)
            p.paragraph_format.space_after = Pt(2)
            add_inline(p, m.group(3), base_size=11)
            i += 1
            continue

        # Bullet
        m = re.match(r"^(\s*)[-*]\s+(.*)$", line)
        if m:
            indent = len(m.group(1)) // 2
            p = doc.add_paragraph(style="List Bullet")
            p.paragraph_format.left_indent = Cm(0.6 + 0.6 * indent)
            p.paragraph_format.space_after = Pt(2)
            add_inline(p, m.group(2), base_size=11)
            i += 1
            continue

        # Paragraph: gom các dòng liên tiếp không phải đặc biệt
        para_lines = [stripped]
        i += 1
        while i < n:
            nxt = lines[i].strip()
            if (not nxt or nxt.startswith("#") or nxt.startswith("|")
                    or nxt.startswith("```") or nxt.startswith(">")
                    or re.match(r"^-{3,}$", nxt)
                    or re.match(r"^(\s*)[-*]\s+", lines[i])
                    or re.match(r"^(\s*)\d+\.\s+", lines[i])):
                break
            para_lines.append(nxt)
            i += 1
        text = " ".join(para_lines)
        p = doc.add_paragraph()
        add_inline(p, text, base_size=11)


def main():
    with open(MD_PATH, "r", encoding="utf-8") as f:
        raw = f.read().splitlines()

    # Bỏ phần bìa và mục lục thủ công trong markdown
    start = 0
    for idx, ln in enumerate(raw):
        if ln.strip().startswith("# Chương 1"):
            start = idx
            break
    lines = raw[start:]

    doc = Document()
    setup_styles(doc)
    section = setup_section(doc)
    setup_header_footer(section, "Phân tích WebApp.API — 5 màn hình Trần Duy Long")

    props = doc.core_properties
    props.title = "Phân tích WebApp.API — Phạm vi 5 màn hình Trần Duy Long"
    props.subject = "Phân tích schema, luồng request, JWT và bảo mật"
    props.author = "Trần Duy Long"
    props.keywords = "WebApp.API, JWT, EF Core, SQL Server, Android, bảo mật"
    props.comments = "Tài liệu phân tích mã nguồn backend cho MH01, MH02, MH03, MH10, MH13"

    build_cover(doc)
    build_toc(doc)
    render_markdown(doc, lines)

    doc.save(DOCX_PATH)
    print("Saved:", DOCX_PATH)


if __name__ == "__main__":
    main()

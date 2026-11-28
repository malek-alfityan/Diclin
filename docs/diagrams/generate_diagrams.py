"""
Generates the project's formal diagrams (no third-party packages needed):

  ERD.svg / ERD.png                    - database diagram, Crow's Foot notation,
                                         read from the live DiclinDb schema.
  ClassDiagram.svg / ClassDiagram.png  - UML class diagram, attributes read from Models/*.cs,
                                         associations from the database foreign keys.

Run after any model / migration change (from the docs/diagrams folder):
    powershell -File generate.ps1
generate.ps1 dumps the schema with sqlcmd (schema.sql -> schema.txt), then runs this script.
PNG export uses headless Microsoft Edge (already installed on Windows).
"""
import datetime
import html
import pathlib
import re
import subprocess

HERE = pathlib.Path(__file__).resolve().parent
PROJECT = HERE.parent.parent / "diclin" / "diclin"
DATABASE = "DiclinDb"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"

FONT = "Segoe UI, Arial, Helvetica, sans-serif"
NAVY = "#1F3864"
LINE = "#2B2B2B"
GRAY = "#5A5A5A"
ROW_H = 20
HEAD_H = 28


# --------------------------------------------------------------------------- schema
def read_schema():
    """Parses schema.txt produced by generate.ps1 (rows: kind|table|column|...)."""
    out = (HERE / "schema.txt").read_text(encoding="utf-8-sig", errors="replace")
    cols, pks, fks, uqs = {}, set(), [], set()
    for line in out.splitlines():
        p = line.split("|")
        if len(p) < 9:
            continue
        kind = p[0]
        if kind == "C":
            t, c, dt, ln, prec, scale, nullable, ordinal = p[1:9]
            if dt in ("nvarchar", "varchar"):
                dt = f"{dt}({'max' if ln == '-1' else ln})"
            elif dt == "decimal":
                dt = f"decimal({prec},{scale})"
            cols.setdefault(t, []).append((int(ordinal), c, dt, nullable == "YES"))
        elif kind == "P":
            pks.add((p[1], p[2]))
        elif kind == "F":
            fks.append((p[1], p[2], p[3], p[4]))
        elif kind == "U":
            uqs.add((p[1], p[2]))
    for t in cols:
        cols[t].sort()
    return cols, pks, fks, uqs


# --------------------------------------------------------------------------- text
def text_w(s, size=12, bold=False):
    narrow = set("iljtfrI.,:;|!'()[] ")
    wide = set("mwMWQGOD@%")
    w = 0.0
    for ch in s:
        w += 0.30 if ch in narrow else 0.86 if ch in wide else 0.70 if ch.isupper() else 0.56
    return w * size * (1.07 if bold else 1.0)


def esc(s):
    return html.escape(s, quote=True)


def t(x, y, s, size=12, weight="normal", fill="#000", anchor="start", style=""):
    st = f' font-style="{style}"' if style else ""
    return (f'<text x="{x:.1f}" y="{y:.1f}" font-family="{FONT}" font-size="{size}" '
            f'font-weight="{weight}" fill="{fill}" text-anchor="{anchor}"{st}>{esc(s)}</text>')


# --------------------------------------------------------------------------- boxes
class Box:
    """A table (ERD) or class (UML) rectangle with rows; rows[i] = (key, name, type, extra)."""

    def __init__(self, name, title_lines, rows, kind):
        self.name = name
        self.title_lines = title_lines  # list of (text, size, weight, style)
        self.rows = rows
        self.kind = kind  # "table" | "class" | "enum"
        self.head_h = HEAD_H if len(title_lines) == 1 else 16 + 15 * len(title_lines)
        self.ops_h = 10 if kind == "class" else 0
        self.h = self.head_h + max(1, len(rows)) * ROW_H + 8 + self.ops_h
        self.w = self.natural_width()
        self.x = self.y = 0

    def natural_width(self):
        w = max(text_w(s, sz, wt == "bold") for s, sz, wt, _ in self.title_lines) + 30
        for key, name, typ, extra in self.rows:
            if self.kind == "table":
                rw = 34 + text_w(name, 12) + 18 + text_w(typ + extra, 11) + 12
            else:
                rw = 12 + text_w(name + typ, 12) + 14
            w = max(w, rw)
        return max(w, 150)

    def row_y(self, i):
        return self.y + self.head_h + 4 + i * ROW_H + ROW_H / 2

    def row_index(self, name):
        for i, r in enumerate(self.rows):
            if r[1] == name:
                return i
        return 0

    def svg(self):
        x, y, w, h = self.x, self.y, self.w, self.h
        o = [f'<g><rect x="{x}" y="{y}" width="{w}" height="{h}" fill="#FFFFFF" stroke="{NAVY}" stroke-width="1.4"/>']
        if self.kind == "table":
            head = getattr(self, "head_fill", NAVY)
            o.append(f'<rect x="{x}" y="{y}" width="{w}" height="{self.head_h}" fill="{head}" stroke="{head}" stroke-width="1.4"/>')
            o.append(t(x + w / 2, y + 19, self.title_lines[0][0], 13, "bold", "#FFFFFF", "middle"))
        else:
            fill = "#DCE6F2" if self.kind == "class" else "#EDEDED"
            o.append(f'<rect x="{x}" y="{y}" width="{w}" height="{self.head_h}" fill="{fill}" stroke="{NAVY}" stroke-width="1.4"/>')
            ty = y + (19 if len(self.title_lines) == 1 else 17)
            for s, sz, wt, style in self.title_lines:
                o.append(t(x + w / 2, ty, s, sz, wt, "#000", "middle", style))
                ty += 15
        for i, (key, name, typ, extra) in enumerate(self.rows):
            cy = self.row_y(i) + 4
            if self.kind == "table":
                if i % 2 == 1:
                    o.append(f'<rect x="{x + 1}" y="{cy - 14}" width="{w - 2}" height="{ROW_H}" fill="#F2F5FA" stroke="none"/>')
                if key:
                    o.append(t(x + 8, cy, key, 9.5, "bold", "#9C2A00" if "PK" in key else NAVY))
                o.append(t(x + 38, cy, name, 12, "bold" if "PK" in key else "normal",
                           "#000", "start", ""))
                o.append(t(x + w - 8, cy, typ + extra, 11, "normal", GRAY, "end"))
            else:
                style = "italic" if key == "derived" else ""
                o.append(t(x + 10, cy, name + typ, 12, "normal", "#000", "start", style))
        if self.kind == "class":
            sep = y + h - self.ops_h
            o.append(f'<line x1="{x}" y1="{sep}" x2="{x + w}" y2="{sep}" stroke="{NAVY}" stroke-width="1.1"/>')
        o.append("</g>")
        return "\n".join(o)


# --------------------------------------------------------------------------- layout & routing
class Link:
    def __init__(self, child, child_row, parent, child_end, parent_end, role=None):
        self.child, self.child_row, self.parent = child, child_row, parent
        self.child_end, self.parent_end = child_end, parent_end  # cardinality codes
        self.role = role


def layout(grid, boxes, links, title_h, mode, loop_side=None):
    """
    Landscape grid layout. grid[r][c] = box name or None.
    Routing is orthogonal and never crosses a box:
      - neighbouring columns / same column: one vertical lane in the column gap;
      - columns further apart: lane next to the child -> horizontal channel between
        row bands -> lane next to the parent.
    """
    loop_side = loop_side or {}
    n_rows, n_cols = len(grid), max(len(r) for r in grid)
    pos = {}
    for r, row in enumerate(grid):
        for c, name in enumerate(row):
            if name:
                pos[name] = (r, c)
    col_w = [max([boxes[grid[r][c]].w for r in range(n_rows) if c < len(grid[r]) and grid[r][c]] or [150])
             for c in range(n_cols)]
    for name, (r, c) in pos.items():
        boxes[name].w = col_w[c]

    lane_uses, chan_uses = {}, {}

    def use_lane(g, L, key):
        lane_uses.setdefault(g, []).append((L, key))

    for L in links:
        (rc, cc), (rp, cp) = pos[L.child], pos[L.parent]
        L.channel = None
        if cc == cp:
            side = loop_side.get(cc, "R" if cc < n_cols - 1 else "L")
            L.cside = L.pside = side
            use_lane(cc if side == "R" else cc - 1, L, "a")
        elif abs(cc - cp) == 1:
            L.cside, L.pside = ("R", "L") if cp > cc else ("L", "R")
            use_lane(min(cc, cp), L, "a")
        else:
            L.cside, L.pside = ("R", "L") if cp > cc else ("L", "R")
            use_lane(cc if cp > cc else cc - 1, L, "a")
            use_lane(cp - 1 if cp > cc else cp, L, "b")
            if rc == rp:
                k = rc
            elif rp < rc:
                k = rc - 1
            else:
                k = rc
            L.channel = k
            chan_uses.setdefault(k, []).append(L)

    if mode == "uml":
        per_side = {}
        for L in links:
            per_side[(L.child, L.cside)] = per_side.get((L.child, L.cside), 0) + 1
            per_side[(L.parent, L.pside)] = per_side.get((L.parent, L.pside), 0) + 1
        for (bn, _), n in per_side.items():
            b = boxes[bn]
            b.h = max(b.h, b.head_h + (n + 1) * 22)

    margin, spacing = 26, 12
    gap_w = {g: max(60, 2 * margin + (len(v) - 1) * spacing) for g, v in lane_uses.items()}
    chan_h = {k: max(50, 2 * margin + (len(v) - 1) * spacing) for k, v in chan_uses.items()}

    x = 40 + gap_w.get(-1, 0)
    col_x = []
    for c in range(n_cols):
        col_x.append(x)
        x += col_w[c] + gap_w.get(c, 60)
    width = x - gap_w.get(n_cols - 1, 60) + gap_w.get(n_cols - 1, 0) + 40
    row_h = [max([boxes[grid[r][c]].h for c in range(len(grid[r])) if grid[r][c]] or [0]) for r in range(n_rows)]
    y = title_h + chan_h.get(-1, 0)
    row_y = []
    for r in range(n_rows):
        row_y.append(y)
        y += row_h[r] + chan_h.get(r, 50)
    height = y - chan_h.get(n_rows - 1, 50) + chan_h.get(n_rows - 1, 0) + 30
    for name, (r, c) in pos.items():
        boxes[name].x, boxes[name].y = col_x[c], row_y[r]

    def edge_x(b, side):
        return b.x + b.w if side == "R" else b.x

    if mode == "erd":
        kinds = {}
        for L in links:
            kinds.setdefault((L.parent, L.pside), set()).add(L.parent_end)
        for L in links:
            b, p = boxes[L.child], boxes[L.parent]
            L.sx, L.sy = edge_x(b, L.cside), b.row_y(L.child_row)
            mixed = len(kinds[(L.parent, L.pside)]) > 1
            L.ex = edge_x(p, L.pside)
            L.ey = p.y + p.head_h / 2 if (mixed and L.parent_end != "one") else p.row_y(0)
    else:
        ends = {}
        for L in links:
            ends.setdefault((L.child, L.cside), []).append((L, "c"))
            ends.setdefault((L.parent, L.pside), []).append((L, "p"))
        for (bn, side), items in ends.items():
            b = boxes[bn]
            other = lambda it: boxes[it[0].parent if it[1] == "c" else it[0].child]
            items.sort(key=lambda it: (other(it).y + other(it).h / 2, other(it).x))
            top, bot = b.y + b.head_h + 4, b.y + b.h - 4
            n = len(items)
            for k, (L, which) in enumerate(items):
                yy = top + (bot - top) * (k + 1) / (n + 1)
                if which == "c":
                    L.sx, L.sy = edge_x(b, side), yy
                else:
                    L.ex, L.ey = edge_x(b, side), yy

    # vertical lanes: order by the y where the lane meets its box, to limit crossings
    for g, uses in lane_uses.items():
        left = (col_x[g] + col_w[g]) if g >= 0 else 40
        uses.sort(key=lambda u: (u[0].sy if u[1] == "a" else u[0].ey))
        for i, (L, key) in enumerate(uses):
            setattr(L, "lane_" + key, left + margin + i * spacing)
    for k, ls in chan_uses.items():
        top = (row_y[k] + row_h[k]) if k >= 0 else title_h
        ls.sort(key=lambda l: min(l.lane_a, l.lane_b))
        for j, L in enumerate(ls):
            L.chan_y = top + margin + j * spacing
    return width, height


def path_svg(L):
    if L.channel is None:
        pts = [(L.sx, L.sy), (L.lane_a, L.sy), (L.lane_a, L.ey), (L.ex, L.ey)]
    else:
        pts = [(L.sx, L.sy), (L.lane_a, L.sy), (L.lane_a, L.chan_y),
               (L.lane_b, L.chan_y), (L.lane_b, L.ey), (L.ex, L.ey)]
    d = "M " + " L ".join(f"{px:.1f} {py:.1f}" for px, py in pts)
    return f'<path d="{d}" fill="none" stroke="{LINE}" stroke-width="1.2"/>'


def crow_marker(x, y, direction, code):
    """Crow's Foot end at table edge (x,y); direction +1 = line leaves to the right."""
    o = []
    s = f'stroke="{LINE}" stroke-width="1.3" fill="none"'

    def bar(d):
        o.append(f'<line x1="{x + direction * d:.1f}" y1="{y - 7:.1f}" x2="{x + direction * d:.1f}" y2="{y + 7:.1f}" {s}/>')

    def circle(d):
        o.append(f'<circle cx="{x + direction * d:.1f}" cy="{y:.1f}" r="4.5" fill="#FFFFFF" stroke="{LINE}" stroke-width="1.3"/>')

    def crow():
        tip = x + direction * 13
        for dy in (-7, 0, 7):
            o.append(f'<line x1="{tip:.1f}" y1="{y:.1f}" x2="{x:.1f}" y2="{y + dy:.1f}" {s}/>')

    if code == "one":          # one and only one
        bar(7); bar(13)
    elif code == "zero_one":   # zero or one
        bar(7); circle(19)
    elif code == "many":       # zero or many
        crow(); circle(19)
    return "\n".join(o)


def uml_end(x, y, direction, mult, diamond=False, role=None, below=False):
    o = []
    if diamond:
        p = [(x, y), (x + direction * 9, y - 6), (x + direction * 18, y), (x + direction * 9, y + 6)]
        o.append('<polygon points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in p) + f'" fill="{LINE}" stroke="{LINE}"/>')
    tx = x + direction * (24 if diamond else 6)
    anchor = "start" if direction > 0 else "end"
    o.append(t(tx, y - 5, mult, 11, "normal", "#000", anchor))
    if role:
        o.append(t(tx, y + 14, role, 10.5, "normal", GRAY, anchor, "italic"))
    return "\n".join(o)


def page(width, height, body, title, subtitle):
    head = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width:.0f}" height="{height:.0f}" viewBox="0 0 {width:.0f} {height:.0f}">',
        f'<rect x="0" y="0" width="{width:.0f}" height="{height:.0f}" fill="#FFFFFF"/>',
        t(40, 44, title, 22, "bold", "#000000"),
        t(40, 68, subtitle, 12.5, "normal", GRAY),
        f'<line x1="40" y1="82" x2="{width - 40:.0f}" y2="82" stroke="{NAVY}" stroke-width="1.5"/>',
    ]
    return "\n".join(head + body + ["</svg>"])


# --------------------------------------------------------------------------- diagram definitions
TABLE_TO_CLASS = {
    "Users": "User", "Dentists": "Dentist", "Secretaries": "Secretary", "Patients": "Patient",
    "Appointments": "Appointment", "Treatments": "Treatment", "TreatmentPlans": "TreatmentPlan",
    "Services": "Service", "PatientInvoices": "PatientInvoice", "PatientInvoiceItems": "PatientInvoiceItem",
    "Notifications": "Notification", "WaitingQueues": "WaitingQueue", "QueueTickets": "QueueTicket",
    "DentalRooms": "DentalRoom", "InventoryItems": "InventoryItem", "PurchaseOrders": "PurchaseOrder",
    "PurchaseOrderItems": "PurchaseOrderItem",
}
# Landscape grid: rows x columns (None = empty cell). Related tables sit next to each other.
GRID = [
    ["InventoryItems", "PurchaseOrders", "Users", "Secretaries", "WaitingQueues", "DentalRooms"],
    ["PurchaseOrderItems", "Patients", "Appointments", "QueueTickets", "Dentists", "Services"],
    [None, "Notifications", "Treatments", "TreatmentPlans", "PatientInvoices", "PatientInvoiceItems"],
]
COMPOSITIONS = {("PatientInvoiceItems", "PatientInvoiceId"), ("PurchaseOrderItems", "PurchaseOrderId"),
                ("QueueTickets", "WaitingQueueId")}


def build_links(boxes, fks, cols, uqs, uml):
    nullable = {(tb, c): n for tb, cl in cols.items() for _, c, _, n in cl}
    links = []
    for child, col, parent, _ in fks:
        cn, pn = (TABLE_TO_CLASS[child], TABLE_TO_CLASS[parent]) if uml else (child, parent)
        unique = (child, col) in uqs
        opt = nullable[(child, col)]
        if uml:
            child_end = "0..1" if unique else "*"
            parent_end = "0..1" if opt else "1"
            base = col[:-2]
            role = base[0].lower() + base[1:] if base != TABLE_TO_CLASS[parent] else None
            L = Link(cn, 0, pn, child_end, parent_end, role)
            L.composition = (child, col) in COMPOSITIONS
            L.fk = (child, col)
        else:
            L = Link(cn, boxes[cn].row_index(col), pn, "zero_one" if unique else "many",
                     "zero_one" if opt else "one")
        links.append(L)
    return links


def erd(cols, pks, fks, uqs):
    fk_cols = {(c, k) for c, k, _, _ in fks}
    boxes = {}
    for tb, cl in cols.items():
        rows = []
        for _, c, dt, nullable in cl:
            keys = []
            if (tb, c) in pks:
                keys.append("PK")
            if (tb, c) in fk_cols:
                keys.append("FK")
            if (tb, c) in uqs:
                keys.append("UK")
            rows.append((",".join(keys), c, dt, "  NULL" if nullable else ""))
        boxes[tb] = Box(tb, [(tb, 13, "bold", "")], rows, "table")
    links = build_links(boxes, fks, cols, uqs, uml=False)
    width, height = layout(GRID, boxes, links, 130, "erd")

    body = []
    for L in links:
        body.append(path_svg(L))
    for L in links:
        body.append(crow_marker(L.sx, L.sy, 1 if L.cside == "R" else -1, L.child_end))
        body.append(crow_marker(L.ex, L.ey, 1 if L.pside == "R" else -1, L.parent_end))
    for b in boxes.values():
        body.append(b.svg())
    # legend
    lx, ly = 40, 100
    body.append(t(lx, ly, "Notation (Crow's Foot):", 12, "bold"))
    items = [("one", "one and only one"), ("zero_one", "zero or one"), ("many", "zero or many")]
    cx = lx + 160
    for code, label in items:
        body.append(f'<line x1="{cx}" y1="{ly - 4}" x2="{cx + 46}" y2="{ly - 4}" stroke="{LINE}" stroke-width="1.2"/>')
        body.append(crow_marker(cx + 46, ly - 4, -1, code))
        body.append(t(cx + 54, ly, label, 12))
        cx += 70 + text_w(label, 12) + 30
    body.append(t(cx + 10, ly, "PK primary key · FK foreign key · UK unique · NULL = optional column", 12, "normal", GRAY))
    height = max(height, 200) + 20
    today = datetime.date.today().isoformat()
    svg = page(width, height, body, "Dental Clinic Management System — Entity Relationship Diagram",
               f"Database: {DATABASE} (Microsoft SQL Server) · {len(boxes)} tables · {len(links)} relationships · generated {today}")
    return svg, width, height


# --------------------------------------------------------------------------- physical schema diagram
MODULES = [
    ("Users & Roles", "#1F3864", ["Users", "Secretaries", "Dentists", "Patients"]),
    ("Appointments & Queue", "#245C4A", ["Appointments", "Notifications", "WaitingQueues", "QueueTickets", "DentalRooms"]),
    ("Treatment & Billing", "#5B2C6F", ["Treatments", "TreatmentPlans", "Services", "PatientInvoices", "PatientInvoiceItems"]),
    ("Inventory", "#7A4A10", ["InventoryItems", "PurchaseOrders", "PurchaseOrderItems"]),
]


def schema_diagram(cols, pks, fks, uqs):
    """SQL Server-style database diagram: FK column -> PK column, 1 / ∞ ends, headers colored by module."""
    fk_cols = {(c, k) for c, k, _, _ in fks}
    color = {tb: col for _, col, tables in MODULES for tb in tables}
    boxes = {}
    for tb, cl in cols.items():
        rows = []
        for _, c, dt, nullable in cl:
            keys = [k for k, s in (("PK", pks), ("FK", fk_cols), ("UK", uqs)) if (tb, c) in s]
            rows.append((",".join(keys), c, dt, "  NULL" if nullable else ""))
        boxes[tb] = Box(tb, [(tb, 13, "bold", "")], rows, "table")
        boxes[tb].head_fill = color.get(tb, NAVY)
    links = build_links(boxes, fks, cols, uqs, uml=False)
    for L in links:
        L.parent_end = "one"  # a FK value always references exactly one PK row
    width, height = layout(GRID, boxes, links, 130, "erd")

    def end_label(x, y, direction, s):
        return t(x + direction * 7, y - 4, s, 12, "bold", "#000", "start" if direction > 0 else "end")

    body = [path_svg(L) for L in links]
    for L in links:
        cdir, pdir = (1 if L.cside == "R" else -1), (1 if L.pside == "R" else -1)
        body.append(end_label(L.sx, L.sy, cdir, "1" if L.child_end == "zero_one" else "∞"))
        body.append(end_label(L.ex, L.ey, pdir, "1"))
    for b in boxes.values():
        body.append(b.svg())

    lx, ly = 40, 100
    body.append(t(lx, ly, "Modules:", 12, "bold"))
    cx = lx + 70
    for name, col, _ in MODULES:
        body.append(f'<rect x="{cx}" y="{ly - 11}" width="14" height="14" fill="{col}"/>')
        body.append(t(cx + 20, ly, name, 12))
        cx += 20 + text_w(name, 12) + 26
    body.append(t(cx + 10, ly, "Lines join FK column → PK column · 1 = one · ∞ = many · PK/FK/UK keys · NULL = optional",
                  12, "normal", GRAY))

    # index list under the diagram
    idx = sorted(f"{tb}.{c}" for tb, c in uqs)
    y = height + 10
    body.append(t(40, y, "Unique indexes:", 12, "bold"))
    body.append(t(150, y, " · ".join(idx), 11.5, "normal", GRAY))
    height = y + 30
    today = datetime.date.today().isoformat()
    svg = page(width, height, body, "Dental Clinic Management System — Database Schema Diagram",
               f"Database: {DATABASE} (Microsoft SQL Server) · {len(boxes)} tables · {len(links)} foreign keys · "
               f"{len(idx)} unique indexes · generated {today}")
    return svg, width, height


# --------------------------------------------------------------------------- UML from C# models
PROP_RE = re.compile(r"^\s*public\s+(?!class\b|enum\b|static\b|override\b)([\w<>\?\[\], ]+?)\s+(\w+)\s*(\{|=>)")


def parse_models():
    classes, enums = {}, {}
    model_names = set(TABLE_TO_CLASS.values())
    for f in sorted((PROJECT / "Models").glob("*.cs")):
        src = f.read_text(encoding="utf-8-sig")
        m = re.search(r"public class (\w+)", src)
        if not m or m.group(1) not in model_names:
            continue
        lines = src.splitlines()
        props, navs = [], set()
        for i, line in enumerate(lines):
            pm = PROP_RE.match(line)
            if not pm:
                continue
            typ, name = pm.group(1).strip(), pm.group(2)
            base = typ.rstrip("?")
            if base in model_names or typ.startswith("ICollection"):
                navs.add(name)
                continue
            derived = any("NotMapped" in lines[j] for j in range(max(0, i - 2), i))
            props.append((name, typ, derived))
        rows = []
        for name, typ, derived in props:
            if name.endswith("Id") and name != "Id" and name[:-2] in navs:
                continue  # foreign key column: shown as an association instead
            optional = typ.endswith("?")
            shown = typ.rstrip("?")
            mult = " [0..1]" if optional else ""
            rows.append(("derived" if derived else "", f"{'+ /' if derived else '+ '}{name}", f" : {shown}{mult}", ""))
        classes[m.group(1)] = rows
    src = (PROJECT / "Models" / "Enums" / "Enums.cs").read_text(encoding="utf-8-sig")
    for m in re.finditer(r"public enum (\w+)\s*\{(.*?)\}", src, re.S):
        body = re.sub(r"///.*", "", m.group(2))
        lits = [x.strip() for x in body.replace(",", "\n").splitlines() if re.fullmatch(r"\s*\w+\s*", x or "")]
        enums[m.group(1)] = [x for x in lits if x]
    return classes, enums


def class_diagram(cols, fks, uqs):
    classes, enums = parse_models()
    boxes = {n: Box(n, [(n, 13, "bold", "")], rows, "class") for n, rows in classes.items()}
    for n, lits in enums.items():
        boxes[n] = Box(n, [("«enumeration»", 11, "normal", ""), (n, 13, "bold", "")],
                       [("", lit, "", "") for lit in lits], "enum")
    links = build_links(boxes, fks, cols, uqs, uml=True)
    enum_names = list(enums)
    n_cols = len(GRID[0])
    grid = [[TABLE_TO_CLASS[x] if x else None for x in row] for row in GRID]
    grid += [enum_names[i:i + n_cols] for i in range(0, len(enum_names), n_cols)]
    width, height = layout(grid, boxes, links, 130, "uml")

    body = [path_svg(L) for L in links]
    for L in links:
        cdir = 1 if L.cside == "R" else -1
        pdir = 1 if L.pside == "R" else -1
        body.append(uml_end(L.sx, L.sy, cdir, L.child_end))
        body.append(uml_end(L.ex, L.ey, pdir, L.parent_end, diamond=L.composition, role=L.role))
    for b in boxes.values():
        body.append(b.svg())
    lx, ly = 40, 100
    body.append(t(lx, ly, "Notation (UML 2.5):", 12, "bold"))
    body.append(f'<line x1="{lx + 150}" y1="{ly - 4}" x2="{lx + 210}" y2="{ly - 4}" stroke="{LINE}" stroke-width="1.2"/>')
    body.append(t(lx + 218, ly, "association (1, 0..1, * = multiplicity)", 12))
    dx = lx + 218 + text_w("association (1, 0..1, * = multiplicity)", 12) + 30
    body.append(f'<line x1="{dx}" y1="{ly - 4}" x2="{dx + 60}" y2="{ly - 4}" stroke="{LINE}" stroke-width="1.2"/>')
    body.append(uml_end(dx, ly - 4, 1, "", diamond=True))
    body.append(t(dx + 68, ly, "composition (part is deleted with the whole)", 12))
    ex = dx + 68 + text_w("composition (part is deleted with the whole)", 12) + 30
    body.append(t(ex, ly, "+ public · /name derived (computed, not stored) · [0..1] optional · italic role = association end name",
                  12, "normal", GRAY))
    today = datetime.date.today().isoformat()
    svg = page(width, height + 20, body, "Dental Clinic Management System — UML Class Diagram",
               f"Domain model (diclin.Models) · {len(classes)} classes · {len(enums)} enumerations · generated {today}")
    return svg, width, height + 20


# --------------------------------------------------------------------------- output
def export(name, svg, w, h):
    svg_path = HERE / f"{name}.svg"
    png_path = HERE / f"{name}.png"
    svg_path.write_text(svg, encoding="utf-8")
    subprocess.run([EDGE, "--headless", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=2",
                    f"--window-size={int(w)},{int(h)}", f"--screenshot={png_path}", svg_path.as_uri()],
                   capture_output=True, timeout=120)
    print(f"{name}: {svg_path.name} + {png_path.name} ({int(w)}x{int(h)})")


if __name__ == "__main__":
    cols, pks, fks, uqs = read_schema()
    export("ERD", *erd(cols, pks, fks, uqs))
    export("SchemaDiagram", *schema_diagram(cols, pks, fks, uqs))
    export("ClassDiagram", *class_diagram(cols, fks, uqs))

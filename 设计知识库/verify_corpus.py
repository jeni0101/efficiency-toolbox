# -*- coding: utf-8 -*-
"""
Full-corpus verification and aggregation script for the Design Knowledge Base.
Read-only with respect to all source files; writes aggregate outputs only when
hard_errors == 0.
"""

from __future__ import annotations

import datetime
import json
import pathlib
import re
import statistics
import sys
from collections import Counter, defaultdict
from typing import Any

BASE_DIR = pathlib.Path(r"E:\提效小插件\efficiency-toolbox\设计知识库")
INDUSTRY_DIR = BASE_DIR / "行业样本"
BOOKS_DIR = BASE_DIR / "经典书籍"
AESTHETIC_DIR = BASE_DIR / "美术与数据设计"

BOOK_FILES = [
    BOOKS_DIR / "01_网格版式与包装结构七书规则.json",
    BOOKS_DIR / "02_色彩构图与东方美学七书规则.json",
]
AESTHETIC_FILE = AESTHETIC_DIR / "aesthetic_metrics_and_datasets.json"

OUT_MASTER = INDUSTRY_DIR / "行业包装样本总库_1000.json"
OUT_STATS = INDUSTRY_DIR / "20行业量化统计总表.json"

HEX_RE = re.compile(r"^#[0-9A-Fa-f]{6}$")
HEX_ANY_RE = re.compile(r"#[0-9A-Fa-f]+")
TRIPLET_RATIO_RE = re.compile(r"^\s*([0-9]+(?:\.[0-9]+)?)\s*:\s*([0-9]+(?:\.[0-9]+)?)\s*:\s*([0-9]+(?:\.[0-9]+)?)\s*$")
INDUSTRY_FILE_RE = re.compile(r"^(I\d{2})_.*\.json$")


def parse_scale_ratio_value(sr: Any) -> tuple[str, float | None, float | None]:
    """
    Returns (kind, numeric_raw_or_none, derived_step_ratio_or_none).
    kind in {'numeric_step', 'triplet_h1_norm', 'triplet_body_norm', 'invalid'}.
    """
    if is_num(sr):
        v = float(sr)
        if 1.0 <= v <= 4.0:
            return ("numeric_step", v, v)
        return ("invalid", None, None)
    if isinstance(sr, str):
        m = TRIPLET_RATIO_RE.match(sr)
        if m:
            a, b, c = map(float, m.groups())
            if a >= b >= c > 0:
                derived_step = (a / c) ** 0.5  # geometric step from Body -> H2 -> H1
                kind = "triplet_h1_norm" if abs(a - 1.0) < 1e-6 else "triplet_body_norm"
                return (kind, None, derived_step)
    return ("invalid", None, None)


def scan_all_hex_literals(obj: Any, path: str = ""):
    if isinstance(obj, str):
        for m in HEX_ANY_RE.finditer(obj):
            tok = m.group(0)
            if len(tok) >= 4:
                yield path, tok
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            yield from scan_all_hex_literals(v, f"{path}[{i}]")
    elif isinstance(obj, dict):
        for k, v in obj.items():
            sub = f"{path}.{k}" if path else k
            yield from scan_all_hex_literals(v, sub)

REQUIRED_TOP_KEYS = {
    "industry_id",
    "industry_name",
    "industry_name_en",
    "sector",
    "plugin_category_mapping",
    "sample_count",
    "industry_aesthetic_dna",
    "samples",
}

REQUIRED_DNA_KEYS = {
    "dominant_styles",
    "signature_palettes",
    "typography_system",
    "grid_and_whitespace",
    "box_structures",
    "craft_finishes",
    "compliance_icons",
    "anti_patterns",
    "prompt_keywords_zh",
    "prompt_keywords_en",
}

REQUIRED_DNA_PALETTE_KEYS = {"name", "ground", "secondary", "accent", "ink", "usage_ratio"}
REQUIRED_DNA_TYPO_KEYS = {"cjk_display", "latin_display", "body", "scale_ratio", "tracking_rule"}
REQUIRED_DNA_GRID_KEYS = {"recommended_grid", "margin_pct", "whitespace_pct_range", "focal_area_pct"}

REQUIRED_SAMPLE_KEYS = {
    "id",
    "rank",
    "project_name",
    "brand",
    "studio_or_designer",
    "source_platform",
    "year_or_award",
    "region",
    "box_structure",
    "style_archetype",
    "palette",
    "typography",
    "layout",
    "hero_visual",
    "craft_materials",
    "aesthetic_takeaway",
    "anti_pattern_avoided",
}

REQUIRED_SAMPLE_PALETTE_KEYS = {"ground_hex", "secondary_hex", "accent_hex", "ink_hex", "ratio"}
REQUIRED_SAMPLE_TYPO_KEYS = {"hierarchy", "font_style", "scale_ratio"}
REQUIRED_SAMPLE_LAYOUT_KEYS = {"grid_type", "whitespace_pct", "focal_pct", "margin_pct"}

# Strict placeholder patterns (hard errors)
PLACEHOLDER_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("示例", re.compile(r"示例")),
    ("样例", re.compile(r"样例")),
    ("测试样本", re.compile(r"测试样本")),
    ("测试案例", re.compile(r"测试案例")),
    ("待补充", re.compile(r"待补充")),
    ("待完善", re.compile(r"待完善")),
    ("待定", re.compile(r"待定")),
    ("占位", re.compile(r"占位")),
    ("虚构", re.compile(r"虚构")),
    ("假数据", re.compile(r"假数据")),
    ("品牌A/B", re.compile(r"品牌\s*[A-Z](?![A-Za-z])")),
    ("案例N", re.compile(r"案例\s*\d+\b")),
    ("Brand A/B", re.compile(r"\bBrand\s+[A-Z]\b")),
    ("Sample N", re.compile(r"\bSample\s+\d+\b", re.IGNORECASE)),
    ("Test Sample", re.compile(r"\bTest\s+Sample\b", re.IGNORECASE)),
    ("TBD", re.compile(r"\bTBD\b")),
    ("TODO", re.compile(r"\bTODO\b")),
    ("FIXME", re.compile(r"\bFIXME\b")),
    ("Lorem ipsum", re.compile(r"Lorem\s+ipsum", re.IGNORECASE)),
    ("placeholder", re.compile(r"\bplaceholder\b", re.IGNORECASE)),
    ("XXX", re.compile(r"\bXXX\b")),
]

# Soft warning patterns (might be legitimate context, inspect manually)
SOFT_PLACEHOLDER_PATTERNS: list[tuple[str, re.Pattern[str]]] = [
    ("案例", re.compile(r"案例")),
    ("N/A", re.compile(r"\bN/A\b")),
    ("unknown", re.compile(r"\bunknown\b", re.IGNORECASE)),
    ("未知", re.compile(r"未知")),
]

# Some words like "占位符" or "占位" inside anti_pattern or takeaway might describe UI/design pitfalls.
# We still flag them so a human/verifier inspects every single hit.


def owner_of(industry_id: str) -> str:
    try:
        n = int(industry_id[1:])
    except Exception:
        return "unknown"
    if 1 <= n <= 4:
        return "pkg-tech"
    if 5 <= n <= 8:
        return "pkg-beauty"
    if 9 <= n <= 12:
        return "pkg-drink"
    if 13 <= n <= 16:
        return "pkg-food"
    if 17 <= n <= 20:
        return "pkg-life"
    return "unknown"


def find_line_number(raw_text: str, needle: str) -> int | None:
    if not needle:
        return None
    for idx, line in enumerate(raw_text.splitlines(), start=1):
        if needle in line:
            return idx
    return None


def check_hex(val: Any) -> bool:
    return isinstance(val, str) and bool(HEX_RE.match(val))


def is_num(val: Any) -> bool:
    return isinstance(val, (int, float)) and not isinstance(val, bool)


def iter_strings(obj: Any, path: str = ""):
    if isinstance(obj, str):
        yield path, obj
    elif isinstance(obj, list):
        for i, item in enumerate(obj):
            yield from iter_strings(item, f"{path}[{i}]")
    elif isinstance(obj, dict):
        for k, v in obj.items():
            sub = f"{path}.{k}" if path else k
            yield from iter_strings(v, sub)


def scan_hex_in_obj(obj: Any, path: str = ""):
    """Find dict fields strongly suggesting a hex color string."""
    if isinstance(obj, dict):
        for k, v in obj.items():
            sub = f"{path}.{k}" if path else k
            if isinstance(v, str) and (
                k.endswith("_hex")
                or k in ("hex", "color_hex", "bg_hex", "fg_hex", "border_hex")
                or (k in ("ground", "secondary", "accent", "ink") and v.startswith("#"))
            ):
                yield sub, v
            else:
                yield from scan_hex_in_obj(v, sub)
    elif isinstance(obj, list):
        for i, item in enumerate(obj):
            yield from scan_hex_in_obj(item, f"{path}[{i}]")


def load_json_no_bom(path: pathlib.Path, errors: list[dict[str, Any]], owner: str) -> tuple[Any | None, str]:
    raw_bytes = path.read_bytes()
    if raw_bytes.startswith(b"\xef\xbb\xbf"):
        errors.append({
            "severity": "HARD",
            "owner": owner,
            "file": str(path),
            "line": 1,
            "id": None,
            "code": "UTF8_BOM",
            "message": "File contains UTF-8 BOM",
        })
    try:
        raw_text = raw_bytes.decode("utf-8-sig" if raw_bytes.startswith(b"\xef\xbb\xbf") else "utf-8")
    except UnicodeDecodeError as exc:
        errors.append({
            "severity": "HARD",
            "owner": owner,
            "file": str(path),
            "line": None,
            "id": None,
            "code": "INVALID_UTF8",
            "message": f"UTF-8 decode error: {exc}",
        })
        return None, ""
    try:
        data = json.loads(raw_text)
    except json.JSONDecodeError as exc:
        errors.append({
            "severity": "HARD",
            "owner": owner,
            "file": str(path),
            "line": exc.lineno,
            "id": None,
            "code": "INVALID_JSON",
            "message": f"JSON parse error at col {exc.colno}: {exc.msg}",
        })
        return None, raw_text
    return data, raw_text


def normalize_name(name: str) -> str:
    return re.sub(r"\s+", " ", name.strip()).lower()


def verify_industries(hard_errors: list[dict[str, Any]], warnings: list[dict[str, Any]]):
    # Locate all I??_*.json files
    all_json = sorted(INDUSTRY_DIR.glob("I*.json"))
    expected_ids = [f"I{i:02d}" for i in range(1, 21)]
    found_map: dict[str, list[pathlib.Path]] = defaultdict(list)
    unexpected_files: list[pathlib.Path] = []

    for p in all_json:
        m = INDUSTRY_FILE_RE.match(p.name)
        if m and m.group(1) in expected_ids:
            found_map[m.group(1)].append(p)
        else:
            unexpected_files.append(p)

    if unexpected_files:
        for p in unexpected_files:
            hard_errors.append({
                "severity": "HARD",
                "owner": "unknown",
                "file": str(p),
                "line": None,
                "id": None,
                "code": "UNEXPECTED_INDUSTRY_FILE",
                "message": f"Unexpected industry JSON file: {p.name}",
            })

    for iid in expected_ids:
        files = found_map.get(iid, [])
        if len(files) == 0:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner_of(iid),
                "file": str(INDUSTRY_DIR),
                "line": None,
                "id": iid,
                "code": "MISSING_INDUSTRY_FILE",
                "message": f"Missing industry JSON file for {iid}",
            })
        elif len(files) > 1:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner_of(iid),
                "file": ", ".join(str(f) for f in files),
                "line": None,
                "id": iid,
                "code": "DUPLICATE_INDUSTRY_FILE",
                "message": f"Multiple industry JSON files for {iid}: {[f.name for f in files]}",
            })

    total_samples = 0
    seen_ids: dict[str, tuple[str, str]] = {}
    seen_project_names: dict[str, list[dict[str, Any]]] = defaultdict(list)
    seen_brand_projects: dict[str, list[dict[str, Any]]] = defaultdict(list)
    industries_full: list[dict[str, Any]] = []
    industry_stats: list[dict[str, Any]] = []
    placeholder_hits: list[dict[str, Any]] = []
    soft_hits: list[dict[str, Any]] = []
    total_hex_checked = 0

    all_ws, all_focal, all_margin, all_scale, all_scale_derived = [], [], [], [], []
    all_platforms = Counter()
    all_styles = Counter()
    all_boxes = Counter()
    all_regions = Counter()
    all_mappings = []
    scale_format_by_industry: dict[str, str] = {}

    for iid in expected_ids:
        files = found_map.get(iid, [])
        if len(files) != 1:
            continue
        path = files[0]
        owner = owner_of(iid)
        data, raw_text = load_json_no_bom(path, hard_errors, owner)
        if data is None:
            continue

        if not isinstance(data, dict):
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": 1,
                "id": iid,
                "code": "ROOT_NOT_OBJECT",
                "message": "Root JSON must be an object",
            })
            continue

        # Top-level schema check
        actual_top = set(data.keys())
        missing_top = sorted(REQUIRED_TOP_KEYS - actual_top)
        extra_top = sorted(actual_top - REQUIRED_TOP_KEYS)
        if missing_top:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": 1,
                "id": iid,
                "code": "MISSING_TOP_KEYS",
                "message": f"Missing top-level keys: {missing_top}",
            })
        if extra_top:
            warnings.append({
                "severity": "WARN",
                "owner": owner,
                "file": path.name,
                "line": 1,
                "id": iid,
                "code": "EXTRA_TOP_KEYS",
                "message": f"Extra top-level keys: {extra_top}",
            })

        if data.get("industry_id") != iid:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": find_line_number(raw_text, '"industry_id"'),
                "id": iid,
                "code": "INDUSTRY_ID_MISMATCH",
                "message": f"Expected industry_id={iid}, got {data.get('industry_id')!r}",
            })

        if data.get("sample_count") != 50:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": find_line_number(raw_text, '"sample_count"'),
                "id": iid,
                "code": "SAMPLE_COUNT_FIELD_MISMATCH",
                "message": f"Expected sample_count=50, got {data.get('sample_count')!r}",
            })

        all_mappings.append(data.get("plugin_category_mapping"))

        # Check DNA schema
        dna = data.get("industry_aesthetic_dna")
        if not isinstance(dna, dict):
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": find_line_number(raw_text, '"industry_aesthetic_dna"'),
                "id": iid,
                "code": "INVALID_DNA",
                "message": "industry_aesthetic_dna must be an object",
            })
            dna = {}
        else:
            missing_dna = sorted(REQUIRED_DNA_KEYS - set(dna.keys()))
            extra_dna = sorted(set(dna.keys()) - REQUIRED_DNA_KEYS)
            if missing_dna:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": find_line_number(raw_text, '"industry_aesthetic_dna"'),
                    "id": iid,
                    "code": "MISSING_DNA_KEYS",
                    "message": f"Missing DNA keys: {missing_dna}",
                })
            if extra_dna:
                warnings.append({
                    "severity": "WARN",
                    "owner": owner,
                    "file": path.name,
                    "line": None,
                    "id": iid,
                    "code": "EXTRA_DNA_KEYS",
                    "message": f"Extra DNA keys: {extra_dna}",
                })

            # signature_palettes
            sig_pals = dna.get("signature_palettes")
            if not isinstance(sig_pals, list) or len(sig_pals) == 0:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": find_line_number(raw_text, '"signature_palettes"'),
                    "id": iid,
                    "code": "EMPTY_SIGNATURE_PALETTES",
                    "message": "signature_palettes must be a non-empty list",
                })
            else:
                for pi, pal in enumerate(sig_pals):
                    if not isinstance(pal, dict):
                        hard_errors.append({
                            "severity": "HARD",
                            "owner": owner,
                            "file": path.name,
                            "line": None,
                            "id": iid,
                            "code": "INVALID_SIGNATURE_PALETTE",
                            "message": f"signature_palettes[{pi}] is not an object",
                        })
                        continue
                    mp = sorted(REQUIRED_DNA_PALETTE_KEYS - set(pal.keys()))
                    if mp:
                        hard_errors.append({
                            "severity": "HARD",
                            "owner": owner,
                            "file": path.name,
                            "line": find_line_number(raw_text, str(pal.get("name", ""))),
                            "id": iid,
                            "code": "MISSING_DNA_PALETTE_KEYS",
                            "message": f"signature_palettes[{pi}] missing {mp}",
                        })
                    for hk in ("ground", "secondary", "accent", "ink"):
                        hv = pal.get(hk)
                        total_hex_checked += 1
                        if not check_hex(hv):
                            hard_errors.append({
                                "severity": "HARD",
                                "owner": owner,
                                "file": path.name,
                                "line": find_line_number(raw_text, str(hv)),
                                "id": iid,
                                "code": "INVALID_DNA_HEX",
                                "message": f"signature_palettes[{pi}].{hk}={hv!r} invalid #RRGGBB",
                            })

            # typography_system
            ts = dna.get("typography_system")
            if not isinstance(ts, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": None,
                    "id": iid,
                    "code": "INVALID_DNA_TYPO",
                    "message": "typography_system must be an object",
                })
            else:
                mt = sorted(REQUIRED_DNA_TYPO_KEYS - set(ts.keys()))
                if mt:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": find_line_number(raw_text, '"typography_system"'),
                        "id": iid,
                        "code": "MISSING_DNA_TYPO_KEYS",
                        "message": f"typography_system missing {mt}",
                    })

            # grid_and_whitespace
            gw = dna.get("grid_and_whitespace")
            if not isinstance(gw, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": None,
                    "id": iid,
                    "code": "INVALID_DNA_GRID",
                    "message": "grid_and_whitespace must be an object",
                })
            else:
                mg = sorted(REQUIRED_DNA_GRID_KEYS - set(gw.keys()))
                if mg:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": find_line_number(raw_text, '"grid_and_whitespace"'),
                        "id": iid,
                        "code": "MISSING_DNA_GRID_KEYS",
                        "message": f"grid_and_whitespace missing {mg}",
                    })

            # Check non-empty lists
            for lk in (
                "dominant_styles",
                "box_structures",
                "craft_finishes",
                "compliance_icons",
                "anti_patterns",
                "prompt_keywords_zh",
                "prompt_keywords_en",
            ):
                lv = dna.get(lk)
                if not isinstance(lv, list) or len(lv) == 0:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": find_line_number(raw_text, f'"{lk}"'),
                        "id": iid,
                        "code": "EMPTY_DNA_LIST",
                        "message": f"DNA field {lk} must be a non-empty list",
                    })

        # Samples check
        samples = data.get("samples")
        if not isinstance(samples, list):
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": find_line_number(raw_text, '"samples"'),
                "id": iid,
                "code": "INVALID_SAMPLES",
                "message": "samples must be a list",
            })
            continue

        if len(samples) != 50:
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": find_line_number(raw_text, '"samples"'),
                "id": iid,
                "code": "WRONG_SAMPLE_COUNT",
                "message": f"Expected 50 samples, got {len(samples)}",
            })

        total_samples += len(samples)
        ranks_seen = []
        ws_vals, focal_vals, margin_vals, scale_vals, scale_derived_vals = [], [], [], [], []
        sr_kinds = Counter()
        plat_counter = Counter()
        style_counter = Counter()
        box_counter = Counter()
        region_counter = Counter()

        # Check placeholders inside DNA strings
        for spath, sval in iter_strings(dna, "industry_aesthetic_dna"):
            for label, pat in PLACEHOLDER_PATTERNS:
                if pat.search(sval):
                    placeholder_hits.append({
                        "owner": owner,
                        "file": path.name,
                        "id": iid,
                        "field": spath,
                        "pattern": label,
                        "snippet": sval[:120],
                    })

        for idx, s in enumerate(samples, start=1):
            if not isinstance(s, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": None,
                    "id": f"{iid}-#{idx}",
                    "code": "SAMPLE_NOT_OBJECT",
                    "message": f"samples[{idx-1}] is not an object",
                })
                continue

            sid = s.get("id")
            expected_sid = f"{iid}-{idx:03d}"
            line_no = find_line_number(raw_text, f'"{sid}"') if isinstance(sid, str) else None

            missing_sk = sorted(REQUIRED_SAMPLE_KEYS - set(s.keys()))
            extra_sk = sorted(set(s.keys()) - REQUIRED_SAMPLE_KEYS)
            if missing_sk:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "MISSING_SAMPLE_KEYS",
                    "message": f"Missing sample keys: {missing_sk}",
                })
            if extra_sk:
                warnings.append({
                    "severity": "WARN",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "EXTRA_SAMPLE_KEYS",
                    "message": f"Extra sample keys: {extra_sk}",
                })

            # ID uniqueness and exact sequence
            if sid != expected_sid:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "ID_SEQUENCE_MISMATCH",
                    "message": f"Expected id={expected_sid}, got {sid!r}",
                })
            if isinstance(sid, str):
                if sid in seen_ids:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "DUPLICATE_ID",
                        "message": f"Duplicate id {sid} (already in {seen_ids[sid][0]})",
                    })
                else:
                    seen_ids[sid] = (path.name, owner)

            # Rank check
            rank = s.get("rank")
            ranks_seen.append(rank)
            if rank != idx:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "RANK_SEQUENCE_MISMATCH",
                    "message": f"Expected rank={idx}, got {rank!r}",
                })

            # Non-empty string fields
            for fk in (
                "project_name",
                "brand",
                "studio_or_designer",
                "source_platform",
                "year_or_award",
                "region",
                "box_structure",
                "style_archetype",
                "hero_visual",
                "aesthetic_takeaway",
                "anti_pattern_avoided",
            ):
                fv = s.get(fk)
                if not isinstance(fv, str) or not fv.strip():
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "EMPTY_SAMPLE_FIELD",
                        "message": f"Field {fk} is empty or not a string: {fv!r}",
                    })

            # craft_materials
            cm = s.get("craft_materials")
            if not isinstance(cm, list) or len(cm) == 0 or not all(isinstance(x, str) and x.strip() for x in cm):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "INVALID_CRAFT_MATERIALS",
                    "message": f"craft_materials must be a non-empty list of strings: {cm!r}",
                })

            # project_name dedup tracking
            pname = s.get("project_name", "")
            brand = s.get("brand", "")
            if isinstance(pname, str) and pname.strip():
                np = normalize_name(pname)
                seen_project_names[np].append({
                    "id": sid,
                    "industry_id": iid,
                    "file": path.name,
                    "owner": owner,
                    "line": line_no,
                    "project_name": pname,
                    "brand": brand,
                })
                nbp = f"{normalize_name(str(brand))}::{np}"
                seen_brand_projects[nbp].append({
                    "id": sid,
                    "industry_id": iid,
                    "file": path.name,
                    "owner": owner,
                    "line": line_no,
                    "project_name": pname,
                    "brand": brand,
                })

            # Palette check
            pal = s.get("palette")
            if not isinstance(pal, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "INVALID_PALETTE",
                    "message": "palette must be an object",
                })
            else:
                mp = sorted(REQUIRED_SAMPLE_PALETTE_KEYS - set(pal.keys()))
                if mp:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "MISSING_PALETTE_KEYS",
                        "message": f"palette missing {mp}",
                    })
                for hk in ("ground_hex", "secondary_hex", "accent_hex", "ink_hex"):
                    hv = pal.get(hk)
                    total_hex_checked += 1
                    if not check_hex(hv):
                        hard_errors.append({
                            "severity": "HARD",
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "code": "INVALID_HEX",
                            "message": f"palette.{hk}={hv!r} invalid #RRGGBB",
                        })
                if not isinstance(pal.get("ratio"), str) or not str(pal.get("ratio")).strip():
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "EMPTY_PALETTE_RATIO",
                        "message": f"palette.ratio invalid: {pal.get('ratio')!r}",
                    })

            # Typography check
            typo = s.get("typography")
            if not isinstance(typo, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "INVALID_TYPOGRAPHY",
                    "message": "typography must be an object",
                })
            else:
                mt = sorted(REQUIRED_SAMPLE_TYPO_KEYS - set(typo.keys()))
                if mt:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "MISSING_TYPO_KEYS",
                        "message": f"typography missing {mt}",
                    })
                sr = typo.get("scale_ratio")
                sr_kind, sr_num, sr_derived = parse_scale_ratio_value(sr)
                sr_kinds[sr_kind] += 1
                if sr_kind == "invalid":
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "INVALID_SCALE_RATIO",
                        "message": f"typography.scale_ratio invalid: {sr!r}",
                    })
                elif sr_kind == "numeric_step" and sr_num is not None:
                    scale_vals.append(sr_num)
                    all_scale.append(sr_num)
                    if sr_derived is not None:
                        scale_derived_vals.append(sr_derived)
                        all_scale_derived.append(sr_derived)
                    if sr_num < 1.05 or sr_num > 3.0:
                        warnings.append({
                            "severity": "WARN",
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "code": "UNUSUAL_SCALE_RATIO",
                            "message": f"Unusual scale_ratio={sr}",
                        })
                else:
                    if sr_derived is not None:
                        scale_derived_vals.append(sr_derived)
                        all_scale_derived.append(sr_derived)

            # Layout check
            layout = s.get("layout")
            if not isinstance(layout, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": owner,
                    "file": path.name,
                    "line": line_no,
                    "id": sid,
                    "code": "INVALID_LAYOUT",
                    "message": "layout must be an object",
                })
            else:
                ml = sorted(REQUIRED_SAMPLE_LAYOUT_KEYS - set(layout.keys()))
                if ml:
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "MISSING_LAYOUT_KEYS",
                        "message": f"layout missing {ml}",
                    })
                ws = layout.get("whitespace_pct")
                fp = layout.get("focal_pct")
                mpct = layout.get("margin_pct")
                if not is_num(ws) or not (0 <= ws <= 100):
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "INVALID_WHITESPACE_PCT",
                        "message": f"whitespace_pct out of bounds [0,100]: {ws!r}",
                    })
                else:
                    ws_vals.append(float(ws))
                    all_ws.append(float(ws))
                    if ws < 10 or ws > 90:
                        warnings.append({
                            "severity": "WARN",
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "code": "EXTREME_WHITESPACE_PCT",
                            "message": f"Extreme whitespace_pct={ws}",
                        })
                if not is_num(fp) or not (0 < fp <= 100):
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "INVALID_FOCAL_PCT",
                        "message": f"focal_pct out of bounds (0,100]: {fp!r}",
                    })
                else:
                    focal_vals.append(float(fp))
                    all_focal.append(float(fp))
                    if fp < 5 or fp > 85:
                        warnings.append({
                            "severity": "WARN",
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "code": "EXTREME_FOCAL_PCT",
                            "message": f"Extreme focal_pct={fp}",
                        })
                if not is_num(mpct) or not (0 < mpct <= 50):
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": owner,
                        "file": path.name,
                        "line": line_no,
                        "id": sid,
                        "code": "INVALID_MARGIN_PCT",
                        "message": f"margin_pct out of bounds (0,50]: {mpct!r}",
                    })
                else:
                    margin_vals.append(float(mpct))
                    all_margin.append(float(mpct))
                    if mpct < 2 or mpct > 35:
                        warnings.append({
                            "severity": "WARN",
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "code": "EXTREME_MARGIN_PCT",
                            "message": f"Extreme margin_pct={mpct}",
                        })

            # Placeholder scan on sample strings
            for spath, sval in iter_strings(s):
                for label, pat in PLACEHOLDER_PATTERNS:
                    if pat.search(sval):
                        placeholder_hits.append({
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "field": spath,
                            "pattern": label,
                            "snippet": sval[:120],
                        })
                for label, pat in SOFT_PLACEHOLDER_PATTERNS:
                    if pat.search(sval):
                        soft_hits.append({
                            "owner": owner,
                            "file": path.name,
                            "line": line_no,
                            "id": sid,
                            "field": spath,
                            "pattern": label,
                            "snippet": sval[:100],
                        })

            # Aggregate categorical counters
            if isinstance(s.get("source_platform"), str):
                for tok in re.split(r"\s*[/／、&×|]\s*", s["source_platform"].strip()):
                    if tok:
                        plat_counter[tok] += 1
                        all_platforms[tok] += 1
            if isinstance(s.get("style_archetype"), str):
                st = s["style_archetype"].strip()
                style_counter[st] += 1
                all_styles[st] += 1
            if isinstance(s.get("box_structure"), str):
                bx = s["box_structure"].strip()
                box_counter[bx] += 1
                all_boxes[bx] += 1
            if isinstance(s.get("region"), str):
                rg = s["region"].strip()
                region_counter[rg] += 1
                all_regions[rg] += 1

        if sorted(ranks_seen) != list(range(1, 51)):
            hard_errors.append({
                "severity": "HARD",
                "owner": owner,
                "file": path.name,
                "line": None,
                "id": iid,
                "code": "RANK_SET_INVALID",
                "message": f"Ranks in {iid} are not strictly 1..50",
            })

        # Record scale_ratio dialect heterogeneity as a warning (not hard error)
        dominant_sr_kind = sr_kinds.most_common(1)[0][0] if sr_kinds else "unknown"
        scale_format_by_industry[iid] = dominant_sr_kind
        if dominant_sr_kind in ("triplet_h1_norm", "triplet_body_norm"):
            warnings.append({
                "severity": "WARN",
                "owner": owner,
                "file": path.name,
                "line": None,
                "id": iid,
                "code": "SCALE_RATIO_SCHEMA_VARIANT",
                "message": f"50 samples use triplet string format ({dominant_sr_kind}) instead of numeric step ratio float",
            })

        # Check DNA whitespace_pct_range vs actual sample min/max
        gw = dna.get("grid_and_whitespace", {})
        dna_ws_range = gw.get("whitespace_pct_range") if isinstance(gw, dict) else None
        if ws_vals and isinstance(dna_ws_range, list) and len(dna_ws_range) == 2 and all(is_num(x) for x in dna_ws_range):
            lo, hi = float(dna_ws_range[0]), float(dna_ws_range[1])
            act_lo, act_hi = min(ws_vals), max(ws_vals)
            if lo > act_hi or hi < act_lo or (act_lo < lo or act_hi > hi):
                warnings.append({
                    "severity": "WARN",
                    "owner": owner,
                    "file": path.name,
                    "line": None,
                    "id": iid,
                    "code": "DNA_WS_RANGE_VS_SAMPLES",
                    "message": f"DNA whitespace_pct_range={dna_ws_range} vs actual sample min/max=[{act_lo:g}, {act_hi:g}]",
                })

        stat_entry = {
            "industry_id": iid,
            "industry_name": data.get("industry_name"),
            "industry_name_en": data.get("industry_name_en"),
            "sector": data.get("sector"),
            "plugin_category_mapping": data.get("plugin_category_mapping"),
            "owner_agent": owner,
            "source_file": path.name,
            "sample_count": len(samples),
            "metrics": {
                "whitespace_pct": {
                    "mean": round(statistics.mean(ws_vals), 2) if ws_vals else None,
                    "median": round(statistics.median(ws_vals), 2) if ws_vals else None,
                    "min": round(min(ws_vals), 2) if ws_vals else None,
                    "max": round(max(ws_vals), 2) if ws_vals else None,
                    "stdev": round(statistics.stdev(ws_vals), 2) if len(ws_vals) > 1 else 0.0,
                },
                "focal_pct": {
                    "mean": round(statistics.mean(focal_vals), 2) if focal_vals else None,
                    "median": round(statistics.median(focal_vals), 2) if focal_vals else None,
                    "min": round(min(focal_vals), 2) if focal_vals else None,
                    "max": round(max(focal_vals), 2) if focal_vals else None,
                },
                "margin_pct": {
                    "mean": round(statistics.mean(margin_vals), 2) if margin_vals else None,
                    "median": round(statistics.median(margin_vals), 2) if margin_vals else None,
                    "min": round(min(margin_vals), 2) if margin_vals else None,
                    "max": round(max(margin_vals), 2) if margin_vals else None,
                },
                "scale_ratio": {
                    "format": dominant_sr_kind,
                    "mean": round(statistics.mean(scale_vals), 3) if scale_vals else None,
                    "median": round(statistics.median(scale_vals), 3) if scale_vals else None,
                    "min": round(min(scale_vals), 3) if scale_vals else None,
                    "max": round(max(scale_vals), 3) if scale_vals else None,
                    "derived_step_mean": round(statistics.mean(scale_derived_vals), 3) if scale_derived_vals else None,
                    "derived_step_median": round(statistics.median(scale_derived_vals), 3) if scale_derived_vals else None,
                    "derived_from_triplet": dominant_sr_kind != "numeric_step",
                },
            },
            "distributions": {
                "top_source_platforms": [{"name": k, "count": v} for k, v in plat_counter.most_common(6)],
                "top_style_archetypes": [{"name": k, "count": v} for k, v in style_counter.most_common(5)],
                "top_box_structures": [{"name": k, "count": v} for k, v in box_counter.most_common(5)],
                "top_regions": [{"name": k, "count": v} for k, v in region_counter.most_common(5)],
            },
            "industry_aesthetic_dna": dna,
        }
        industry_stats.append(stat_entry)
        industries_full.append(data)

    # Check plugin_category_mapping uniqueness
    dup_mappings = [k for k, v in Counter(all_mappings).items() if v > 1]
    if dup_mappings:
        hard_errors.append({
            "severity": "HARD",
            "owner": "coordinator",
            "file": "行业样本/",
            "line": None,
            "id": None,
            "code": "DUPLICATE_PLUGIN_MAPPING",
            "message": f"Duplicate plugin_category_mapping values: {dup_mappings}",
        })

    # Duplicate project_name report
    dup_project_names = []
    for np, entries in seen_project_names.items():
        if len(entries) > 1:
            same_industry = len({e["industry_id"] for e in entries}) == 1
            dup_project_names.append({
                "normalized_name": np,
                "scope": "intra-industry" if same_industry else "cross-industry",
                "entries": entries,
            })

    # Total samples check
    if total_samples != 1000:
        hard_errors.append({
            "severity": "HARD",
            "owner": "coordinator",
            "file": "行业样本/",
            "line": None,
            "id": None,
            "code": "TOTAL_SAMPLES_NOT_1000",
            "message": f"Total samples across industry JSONs = {total_samples}, expected 1000",
        })

    # Sector-level summary
    sector_groups: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for st in industry_stats:
        sector_groups[str(st["sector"])].append(st)
    sector_summary = {}
    for sec, items in sector_groups.items():
        def _avg_metric(key: str, ndigits: int = 2):
            vals = [x["metrics"][key]["mean"] for x in items if x["metrics"][key]["mean"] is not None]
            return round(statistics.mean(vals), ndigits) if vals else None
        def _avg_scale_derived():
            vals = [x["metrics"]["scale_ratio"]["derived_step_mean"] for x in items if x["metrics"]["scale_ratio"]["derived_step_mean"] is not None]
            return round(statistics.mean(vals), 3) if vals else None
        sector_summary[sec] = {
            "industries": [x["industry_id"] for x in items],
            "sample_count": sum(x["sample_count"] for x in items),
            "avg_whitespace_pct": _avg_metric("whitespace_pct", 2),
            "avg_focal_pct": _avg_metric("focal_pct", 2),
            "avg_margin_pct": _avg_metric("margin_pct", 2),
            "avg_scale_ratio_numeric": _avg_metric("scale_ratio", 3),
            "avg_scale_ratio_derived_step": _avg_scale_derived(),
        }

    global_summary = {
        "industry_count": len(industry_stats),
        "total_samples": total_samples,
        "unique_ids": len(seen_ids),
        "unique_project_names_normalized": len(seen_project_names),
        "duplicate_project_name_groups": len(dup_project_names),
        "total_hex_values_checked": total_hex_checked,
        "whitespace_pct": {
            "mean": round(statistics.mean(all_ws), 2) if all_ws else None,
            "median": round(statistics.median(all_ws), 2) if all_ws else None,
            "min": round(min(all_ws), 2) if all_ws else None,
            "max": round(max(all_ws), 2) if all_ws else None,
            "stdev": round(statistics.stdev(all_ws), 2) if len(all_ws) > 1 else 0.0,
        },
        "focal_pct": {
            "mean": round(statistics.mean(all_focal), 2) if all_focal else None,
            "median": round(statistics.median(all_focal), 2) if all_focal else None,
            "min": round(min(all_focal), 2) if all_focal else None,
            "max": round(max(all_focal), 2) if all_focal else None,
        },
        "margin_pct": {
            "mean": round(statistics.mean(all_margin), 2) if all_margin else None,
            "median": round(statistics.median(all_margin), 2) if all_margin else None,
            "min": round(min(all_margin), 2) if all_margin else None,
            "max": round(max(all_margin), 2) if all_margin else None,
        },
        "scale_ratio": {
            "numeric_industries_count": sum(1 for v in scale_format_by_industry.values() if v == "numeric_step"),
            "triplet_industries_count": sum(1 for v in scale_format_by_industry.values() if v.startswith("triplet_")),
            "numeric_only_mean": round(statistics.mean(all_scale), 3) if all_scale else None,
            "numeric_only_median": round(statistics.median(all_scale), 3) if all_scale else None,
            "numeric_only_min": round(min(all_scale), 3) if all_scale else None,
            "numeric_only_max": round(max(all_scale), 3) if all_scale else None,
            "all_1000_derived_step_mean": round(statistics.mean(all_scale_derived), 3) if all_scale_derived else None,
            "all_1000_derived_step_median": round(statistics.median(all_scale_derived), 3) if all_scale_derived else None,
            "all_1000_derived_step_min": round(min(all_scale_derived), 3) if all_scale_derived else None,
            "all_1000_derived_step_max": round(max(all_scale_derived), 3) if all_scale_derived else None,
            "note": "I05-I12 & I17-I20 store numeric step ratio (600 samples); I01-I04 store H1=1 triplet string (200 samples); I13-I16 store Body=1 triplet string (200 samples). derived_step = sqrt(H1/Body).",
        },
        "top_source_platforms": [{"name": k, "count": v} for k, v in all_platforms.most_common(12)],
        "top_style_archetypes": [{"name": k, "count": v} for k, v in all_styles.most_common(10)],
        "top_box_structures": [{"name": k, "count": v} for k, v in all_boxes.most_common(10)],
        "top_regions": [{"name": k, "count": v} for k, v in all_regions.most_common(10)],
        "sector_summary": sector_summary,
    }

    return {
        "industries_full": industries_full,
        "industry_stats": industry_stats,
        "global_summary": global_summary,
        "dup_project_names": dup_project_names,
        "placeholder_hits": placeholder_hits,
        "soft_hits": soft_hits,
    }


def verify_books(hard_errors: list[dict[str, Any]], warnings: list[dict[str, Any]]):
    seen_book_ids: dict[str, str] = {}
    seen_rule_ids: dict[str, str] = {}
    total_books = 0
    total_rules = 0
    hex_checked = 0
    file_reports = []

    for p in BOOK_FILES:
        if not p.exists():
            hard_errors.append({
                "severity": "HARD",
                "owner": "books-agent",
                "file": str(p),
                "line": None,
                "id": None,
                "code": "MISSING_BOOK_FILE",
                "message": f"Missing book rules file: {p.name}",
            })
            continue
        data, raw_text = load_json_no_bom(p, hard_errors, "books-agent")
        if not isinstance(data, dict):
            continue

        books = data.get("books")
        rules = data.get("codable_rules")
        if not isinstance(books, list):
            hard_errors.append({
                "severity": "HARD",
                "owner": "books-agent",
                "file": p.name,
                "line": None,
                "id": None,
                "code": "INVALID_BOOKS_LIST",
                "message": "books must be a list",
            })
            books = []
        if not isinstance(rules, list):
            hard_errors.append({
                "severity": "HARD",
                "owner": "books-agent",
                "file": p.name,
                "line": None,
                "id": None,
                "code": "INVALID_RULES_LIST",
                "message": "codable_rules must be a list",
            })
            rules = []

        if len(books) != 7:
            hard_errors.append({
                "severity": "HARD",
                "owner": "books-agent",
                "file": p.name,
                "line": None,
                "id": None,
                "code": "BOOK_COUNT_NOT_7",
                "message": f"Expected 7 books in {p.name}, got {len(books)}",
            })

        total_books += len(books)
        total_rules += len(rules)

        for bi, b in enumerate(books):
            if not isinstance(b, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": None,
                    "id": f"book[{bi}]",
                    "code": "BOOK_NOT_OBJECT",
                    "message": "book entry is not an object",
                })
                continue
            bid = b.get("id")
            if not isinstance(bid, str) or not bid.strip():
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": None,
                    "id": f"book[{bi}]",
                    "code": "MISSING_BOOK_ID",
                    "message": f"book[{bi}] missing id",
                })
            elif bid in seen_book_ids:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": find_line_number(raw_text, f'"{bid}"'),
                    "id": bid,
                    "code": "DUPLICATE_BOOK_ID",
                    "message": f"Duplicate book id {bid} (already in {seen_book_ids[bid]})",
                })
            else:
                seen_book_ids[bid] = p.name
            for req in ("title_en", "title_zh", "author"):
                if not isinstance(b.get(req), str) or not b[req].strip():
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": "books-agent",
                        "file": p.name,
                        "line": find_line_number(raw_text, str(bid)),
                        "id": bid,
                        "code": "MISSING_BOOK_FIELD",
                        "message": f"Book {bid} missing {req}",
                    })

        for ri, r in enumerate(rules):
            if not isinstance(r, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": None,
                    "id": f"rule[{ri}]",
                    "code": "RULE_NOT_OBJECT",
                    "message": "rule entry is not an object",
                })
                continue
            rid = r.get("rule_id")
            if not isinstance(rid, str) or not rid.strip():
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": None,
                    "id": f"rule[{ri}]",
                    "code": "MISSING_RULE_ID",
                    "message": f"rule[{ri}] missing rule_id",
                })
            elif rid in seen_rule_ids:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": find_line_number(raw_text, f'"{rid}"'),
                    "id": rid,
                    "code": "DUPLICATE_RULE_ID",
                    "message": f"Duplicate rule_id {rid} (already in {seen_rule_ids[rid]})",
                })
            else:
                seen_rule_ids[rid] = p.name
            for req in ("source_book", "domain", "severity"):
                if not isinstance(r.get(req), str) or not r[req].strip():
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": "books-agent",
                        "file": p.name,
                        "line": find_line_number(raw_text, str(rid)),
                        "id": rid,
                        "code": "MISSING_RULE_FIELD",
                        "message": f"Rule {rid} missing {req}",
                    })

        # Check all hex literals inside book JSONs (6-digit or 8-digit RGBA)
        file_hex_checked = 0
        for hpath, hval in scan_all_hex_literals(data):
            hex_checked += 1
            file_hex_checked += 1
            if not (re.match(r"^#[0-9A-Fa-f]{6}$", hval) or re.match(r"^#[0-9A-Fa-f]{8}$", hval)):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "books-agent",
                    "file": p.name,
                    "line": find_line_number(raw_text, hval),
                    "id": hpath,
                    "code": "INVALID_BOOK_HEX",
                    "message": f"{hpath}={hval!r} invalid #RRGGBB/#AARRGGBB",
                })

        # Check placeholders inside book metadata/presets
        ph_count = 0
        for spath, sval in iter_strings(data):
            for label, pat in PLACEHOLDER_PATTERNS:
                if pat.search(sval):
                    ph_count += 1
                    warnings.append({
                        "severity": "WARN",
                        "owner": "books-agent",
                        "file": p.name,
                        "line": find_line_number(raw_text, sval[:30]),
                        "id": spath,
                        "code": f"BOOK_PLACEHOLDER_HINT:{label}",
                        "message": sval[:120],
                    })

        file_reports.append({
            "file": p.name,
            "books": len(books),
            "codable_rules": len(rules),
            "hex_checked": file_hex_checked,
            "placeholder_hints": ph_count,
        })

    if total_books != 14:
        hard_errors.append({
            "severity": "HARD",
            "owner": "books-agent",
            "file": "经典书籍/",
            "line": None,
            "id": None,
            "code": "TOTAL_BOOKS_NOT_14",
            "message": f"Expected 14 books total, got {total_books}",
        })

    return {
        "total_books": total_books,
        "unique_book_ids": len(seen_book_ids),
        "total_rules": total_rules,
        "unique_rule_ids": len(seen_rule_ids),
        "hex_checked": hex_checked,
        "files": file_reports,
    }


def verify_aesthetic_metrics(hard_errors: list[dict[str, Any]], warnings: list[dict[str, Any]]):
    if not AESTHETIC_FILE.exists():
        hard_errors.append({
            "severity": "HARD",
            "owner": "aesthetic-agent",
            "file": str(AESTHETIC_FILE),
            "line": None,
            "id": None,
            "code": "MISSING_AESTHETIC_FILE",
            "message": "Missing aesthetic_metrics_and_datasets.json",
        })
        return None

    data, raw_text = load_json_no_bom(AESTHETIC_FILE, hard_errors, "aesthetic-agent")
    if not isinstance(data, dict):
        return None

    rubric = data.get("computable_aesthetic_rubric", {})
    dims = rubric.get("dimensions", []) if isinstance(rubric, dict) else []
    total_max = rubric.get("total_max_score") if isinstance(rubric, dict) else None
    dim_sum = 0
    dim_ids = []
    if not isinstance(dims, list) or len(dims) != 8:
        hard_errors.append({
            "severity": "HARD",
            "owner": "aesthetic-agent",
            "file": AESTHETIC_FILE.name,
            "line": find_line_number(raw_text, '"dimensions"'),
            "id": "dimensions",
            "code": "RUBRIC_DIM_COUNT_NOT_8",
            "message": f"Expected 8 dimensions, got {len(dims) if isinstance(dims, list) else type(dims).__name__}",
        })
    else:
        for i, d in enumerate(dims):
            if not isinstance(d, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "aesthetic-agent",
                    "file": AESTHETIC_FILE.name,
                    "line": None,
                    "id": f"dim[{i}]",
                    "code": "DIM_NOT_OBJECT",
                    "message": "dimension is not an object",
                })
                continue
            did = d.get("id")
            dim_ids.append(did)
            ms = d.get("max_points") if "max_points" in d else d.get("max_score")
            if not is_num(ms):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "aesthetic-agent",
                    "file": AESTHETIC_FILE.name,
                    "line": find_line_number(raw_text, str(did)),
                    "id": did,
                    "code": "INVALID_DIM_MAX_SCORE",
                    "message": f"Dimension {did} max_points/max_score invalid: {ms!r}",
                })
            else:
                dim_sum += ms

    if total_max != 100 or dim_sum != 100:
        hard_errors.append({
            "severity": "HARD",
            "owner": "aesthetic-agent",
            "file": AESTHETIC_FILE.name,
            "line": find_line_number(raw_text, '"total_max_score"'),
            "id": "computable_aesthetic_rubric",
            "code": "RUBRIC_SUM_NOT_100",
            "message": f"total_max_score={total_max}, sum(dimensions.max_score)={dim_sum}",
        })

    if len(set(dim_ids)) != len(dim_ids):
        hard_errors.append({
            "severity": "HARD",
            "owner": "aesthetic-agent",
            "file": AESTHETIC_FILE.name,
            "line": None,
            "id": "dimensions",
            "code": "DUPLICATE_DIM_IDS",
            "message": f"Duplicate dimension IDs: {dim_ids}",
        })

    penalties = data.get("anti_trash_penalties", [])
    pen_ids = []
    required_pen_keys = {"id", "name", "trigger_rule", "deduction", "severity", "fix_hint"}
    if not isinstance(penalties, list) or len(penalties) != 12:
        hard_errors.append({
            "severity": "HARD",
            "owner": "aesthetic-agent",
            "file": AESTHETIC_FILE.name,
            "line": find_line_number(raw_text, '"anti_trash_penalties"'),
            "id": "anti_trash_penalties",
            "code": "PENALTY_COUNT_NOT_12",
            "message": f"Expected 12 penalties, got {len(penalties) if isinstance(penalties, list) else type(penalties).__name__}",
        })
    else:
        for i, p in enumerate(penalties):
            if not isinstance(p, dict):
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "aesthetic-agent",
                    "file": AESTHETIC_FILE.name,
                    "line": None,
                    "id": f"penalty[{i}]",
                    "code": "PENALTY_NOT_OBJECT",
                    "message": "penalty is not an object",
                })
                continue
            pid = p.get("id")
            pen_ids.append(pid)
            mp = sorted(required_pen_keys - set(p.keys()))
            if mp:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "aesthetic-agent",
                    "file": AESTHETIC_FILE.name,
                    "line": find_line_number(raw_text, str(pid)),
                    "id": pid,
                    "code": "MISSING_PENALTY_KEYS",
                    "message": f"Penalty {pid} missing {mp}",
                })
            for fk in ("name", "trigger_rule", "severity", "fix_hint"):
                if not isinstance(p.get(fk), str) or not p[fk].strip():
                    hard_errors.append({
                        "severity": "HARD",
                        "owner": "aesthetic-agent",
                        "file": AESTHETIC_FILE.name,
                        "line": find_line_number(raw_text, str(pid)),
                        "id": pid,
                        "code": "EMPTY_PENALTY_FIELD",
                        "message": f"Penalty {pid}.{fk} is empty",
                    })
            if not is_num(p.get("deduction")) or p.get("deduction") == 0:
                hard_errors.append({
                    "severity": "HARD",
                    "owner": "aesthetic-agent",
                    "file": AESTHETIC_FILE.name,
                    "line": find_line_number(raw_text, str(pid)),
                    "id": pid,
                    "code": "INVALID_PENALTY_DEDUCTION",
                    "message": f"Penalty {pid}.deduction invalid: {p.get('deduction')!r}",
                })

    expected_pen_ids = [f"P{i:02d}" for i in range(1, 13)]
    if sorted(str(x) for x in pen_ids) != expected_pen_ids:
        warnings.append({
            "severity": "WARN",
            "owner": "aesthetic-agent",
            "file": AESTHETIC_FILE.name,
            "line": None,
            "id": "anti_trash_penalties",
            "code": "PENALTY_IDS_NOT_P01_P12",
            "message": f"Penalty IDs: {pen_ids}",
        })

    hex_checked = 0
    for hpath, hval in scan_all_hex_literals(data.get("ui_aesthetic_tokens", {}), "ui_aesthetic_tokens"):
        hex_checked += 1
        if not (re.match(r"^#[0-9A-Fa-f]{6}$", hval) or re.match(r"^#[0-9A-Fa-f]{8}$", hval)):
            hard_errors.append({
                "severity": "HARD",
                "owner": "aesthetic-agent",
                "file": AESTHETIC_FILE.name,
                "line": find_line_number(raw_text, hval),
                "id": hpath,
                "code": "INVALID_AESTHETIC_HEX",
                "message": f"{hpath}={hval!r} invalid #RRGGBB/#AARRGGBB",
            })

    return {
        "datasets_count": len(data.get("datasets_catalog", [])) if isinstance(data.get("datasets_catalog"), list) else 0,
        "matsuda_templates": len(data.get("matsuda_harmony_templates", [])) if isinstance(data.get("matsuda_harmony_templates"), list) else 0,
        "rubric_total_max_score": total_max,
        "rubric_dimension_count": len(dims) if isinstance(dims, list) else 0,
        "rubric_dimension_sum": dim_sum,
        "rubric_dimension_ids": dim_ids,
        "penalty_count": len(penalties) if isinstance(penalties, list) else 0,
        "penalty_ids": pen_ids,
        "hex_checked": hex_checked,
    }


def write_json_no_bom(path: pathlib.Path, obj: Any):
    text = json.dumps(obj, ensure_ascii=False, indent=2) + "\n"
    path.write_bytes(text.encode("utf-8"))


def main():
    hard_errors: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []

    ind_res = verify_industries(hard_errors, warnings)
    book_res = verify_books(hard_errors, warnings)
    aes_res = verify_aesthetic_metrics(hard_errors, warnings)

    print("=" * 72)
    print("FULL DESIGN KNOWLEDGE BASE VERIFICATION REPORT")
    print("=" * 72)
    gs = ind_res["global_summary"]
    print(f"\n[1] INDUSTRIES & 1000 SAMPLES")
    print(f"  Industries found   : {gs['industry_count']} / 20")
    print(f"  Total samples      : {gs['total_samples']} / 1000")
    print(f"  Unique IDs         : {gs['unique_ids']} / 1000")
    print(f"  Unique project_name: {gs['unique_project_names_normalized']} (dup groups: {gs['duplicate_project_name_groups']})")
    print(f"  Hex values checked : {gs['total_hex_values_checked']}")
    print(f"  Global whitespace% : mean={gs['whitespace_pct']['mean']}, median={gs['whitespace_pct']['median']}, range=[{gs['whitespace_pct']['min']}, {gs['whitespace_pct']['max']}], stdev={gs['whitespace_pct']['stdev']}")
    print(f"  Global focal%      : mean={gs['focal_pct']['mean']}, median={gs['focal_pct']['median']}, range=[{gs['focal_pct']['min']}, {gs['focal_pct']['max']}]")
    print(f"  Global margin%     : mean={gs['margin_pct']['mean']}, median={gs['margin_pct']['median']}, range=[{gs['margin_pct']['min']}, {gs['margin_pct']['max']}]")
    sr_g = gs["scale_ratio"]
    print(f"  Global scale_ratio : numeric_600 mean={sr_g['numeric_only_mean']}, median={sr_g['numeric_only_median']} [{sr_g['numeric_only_min']}, {sr_g['numeric_only_max']}] | all_1000 derived_step mean={sr_g['all_1000_derived_step_mean']} (600 numeric + 400 triplet)")

    print("\n  Per-Industry Quantitative Table:")
    print(f"  {'ID':<4} {'Mapping':<15} {'Name':<14} {'WS mean/med [min-max]':<24} {'Foc%':>5} {'Mrg%':>5} {'Scale(fmt)'}")
    for st in ind_res["industry_stats"]:
        m = st["metrics"]
        ws_min, ws_max = m['whitespace_pct']['min'], m['whitespace_pct']['max']
        ws_mean, ws_med = m['whitespace_pct']['mean'], m['whitespace_pct']['median']
        ws_s = f"{ws_mean:4.1f}/{ws_med:4.1f} [{ws_min:g}-{ws_max:g}]" if ws_mean is not None else "N/A"
        foc_s = f"{m['focal_pct']['mean']:5.1f}" if m['focal_pct']['mean'] is not None else "  N/A"
        mrg_s = f"{m['margin_pct']['mean']:5.1f}" if m['margin_pct']['mean'] is not None else "  N/A"
        sr_m = m['scale_ratio']
        if sr_m['mean'] is not None:
            scl_s = f"{sr_m['mean']:4.2f} (num)"
        elif sr_m['derived_step_mean'] is not None:
            scl_s = f"~{sr_m['derived_step_mean']:4.2f} ({sr_m['format']})"
        else:
            scl_s = "N/A"
        print(f"  {st['industry_id']:<4} {str(st['plugin_category_mapping']):<15} {str(st['industry_name'])[:12]:<14} {ws_s:<24} {foc_s} {mrg_s} {scl_s}")

    print("\n  Top Source Platforms (Global):")
    for x in gs["top_source_platforms"][:10]:
        print(f"    - {x['name']}: {x['count']}")

    print("\n  Top Box Structures (Global):")
    for x in gs["top_box_structures"][:8]:
        print(f"    - {x['name']}: {x['count']}")

    print("\n[2] CLASSIC BOOKS (14 BOOKS)")
    print(f"  Total books        : {book_res['total_books']} / 14 (unique IDs: {book_res['unique_book_ids']})")
    print(f"  Total codable rules: {book_res['total_rules']} (unique IDs: {book_res['unique_rule_ids']})")
    for fr in book_res["files"]:
        print(f"    - {fr['file']}: books={fr['books']}, rules={fr['codable_rules']}, placeholder_hints={fr['placeholder_hints']}")

    print("\n[3] AESTHETIC METRICS & DATASETS")
    if aes_res:
        print(f"  Datasets catalog   : {aes_res['datasets_count']}")
        print(f"  Matsuda templates  : {aes_res['matsuda_templates']}")
        print(f"  Rubric             : max={aes_res['rubric_total_max_score']}, dims={aes_res['rubric_dimension_count']}, sum={aes_res['rubric_dimension_sum']}")
        print(f"  Penalties          : count={aes_res['penalty_count']}, ids={aes_res['penalty_ids']}")
        print(f"  Hex values checked : {aes_res['hex_checked']}")

    print(f"\n[4] DUPLICATE project_name CHECK ({len(ind_res['dup_project_names'])} groups)")
    for grp in ind_res["dup_project_names"]:
        print(f"  [{grp['scope']}] {grp['normalized_name']}:")
        for e in grp["entries"]:
            print(f"    - {e['id']} ({e['owner']}, {e['file']}:{e['line']}) brand={e['brand']} | {e['project_name']}")

    print(f"\n[5] PLACEHOLDER HARD-PATTERN HITS ({len(ind_res['placeholder_hits'])})")
    for h in ind_res["placeholder_hits"][:50]:
        print(f"  - [{h['owner']}] {h['file']}:{h.get('line')} {h['id']} {h['field']} ({h['pattern']}): {h['snippet']}")

    print(f"\n[6] SOFT KEYWORD HITS (info only, count={len(ind_res['soft_hits'])})")
    if ind_res["soft_hits"]:
        by_pat = Counter(h["pattern"] for h in ind_res["soft_hits"])
        print(f"  Counts by pattern: {dict(by_pat)}")
        for h in ind_res["soft_hits"][:10]:
            print(f"  - [{h['owner']}] {h['file']} {h['id']} {h['field']} ({h['pattern']}): {h['snippet']}")

    print(f"\n[7] HARD ERRORS ({len(hard_errors)})")
    for e in hard_errors[:100]:
        print(f"  - [{e['owner']}] {e['file']}:{e['line']} id={e['id']} {e['code']}: {e['message']}")

    print(f"\n[8] WARNINGS ({len(warnings)})")
    for w in warnings[:50]:
        print(f"  - [{w['owner']}] {w['file']}:{w['line']} id={w['id']} {w['code']}: {w['message']}")

    # Strict gate for aggregation: 0 hard errors AND 0 strict placeholder hits
    # Note: inspect placeholder hits carefully before declaring clean!
    if len(hard_errors) == 0:
        now_iso = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        master_doc = {
            "metadata": {
                "title": "包装设计20行业1000真实高热度样本总库",
                "schema_version": "1.0.0",
                "generated_at_utc": now_iso,
                "verified_by": "verify_corpus.py",
                "encoding": "UTF-8 (no BOM)",
                "industry_count": gs["industry_count"],
                "total_samples": gs["total_samples"],
                "unique_ids": gs["unique_ids"],
                "unique_project_names": gs["unique_project_names_normalized"],
                "duplicate_project_name_groups": gs["duplicate_project_name_groups"],
                "placeholder_pattern_hits": len(ind_res["placeholder_hits"]),
                "hard_errors": len(hard_errors),
                "warnings": len(warnings),
                "total_hex_values_checked": gs["total_hex_values_checked"],
                "global_summary": gs,
            },
            "industries_dna": [
                {
                    "industry_id": d["industry_id"],
                    "industry_name": d["industry_name"],
                    "industry_name_en": d["industry_name_en"],
                    "sector": d["sector"],
                    "plugin_category_mapping": d["plugin_category_mapping"],
                    "sample_count": d["sample_count"],
                    "industry_aesthetic_dna": d["industry_aesthetic_dna"],
                }
                for d in ind_res["industries_full"]
            ],
            "samples": [
                {
                    **s,
                    "industry_id": d["industry_id"],
                    "industry_name": d["industry_name"],
                    "sector": d["sector"],
                    "plugin_category_mapping": d["plugin_category_mapping"],
                }
                for d in ind_res["industries_full"]
                for s in d["samples"]
            ],
        }

        stats_doc = {
            "metadata": {
                "title": "20行业包装设计量化统计总表与C#引擎精简DNA包",
                "schema_version": "1.0.0",
                "generated_at_utc": now_iso,
                "verified_by": "verify_corpus.py",
                "encoding": "UTF-8 (no BOM)",
                "industry_count": gs["industry_count"],
                "total_samples": gs["total_samples"],
                "classic_books_verified": book_res["total_books"],
                "classic_rules_verified": book_res["total_rules"],
                "aesthetic_rubric_max_score": aes_res["rubric_total_max_score"] if aes_res else None,
                "anti_trash_penalties_count": aes_res["penalty_count"] if aes_res else None,
                "hard_errors": len(hard_errors),
                "warnings": len(warnings),
            },
            "global_summary": gs,
            "industries": ind_res["industry_stats"],
        }

        if len(ind_res["placeholder_hits"]) == 0:
            write_json_no_bom(OUT_MASTER, master_doc)
            write_json_no_bom(OUT_STATS, stats_doc)
            print("\n[AGGREGATION WRITTEN]")
            print(f"  - {OUT_MASTER} ({OUT_MASTER.stat().st_size:,} bytes)")
            print(f"  - {OUT_STATS} ({OUT_STATS.stat().st_size:,} bytes)")
        else:
            print("\n[AGGREGATION DEFERRED] Placeholder pattern hits found; review required before writing aggregates.")
    else:
        print("\n[AGGREGATION SKIPPED] Hard errors detected; fix source files before aggregating.")

    sys.exit(1 if hard_errors else 0)


if __name__ == "__main__":
    main()

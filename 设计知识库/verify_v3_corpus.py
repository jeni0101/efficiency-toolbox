# -*- coding: utf-8 -*-
"""
V3 Full-Corpus Verifier & Aggregator:
1. Verifies 100 industries (I01..I20 x 500 + I21..I100 x 100 = 18,000 JSONL samples)
   + 4 expand_*_dna_*.json files, and outputs:
   设计知识库/行业样本_10000/100行业18000样本总统计.json
2. Verifies 140 classic design books (14 original + 126 B15..B140) and 300+ codable rules,
   and outputs:
   设计知识库/经典书籍_140/140典籍总规则目录.json
"""

from __future__ import annotations

import datetime
import json
import pathlib
import re
import sys
from collections import Counter, defaultdict
from typing import Any

BASE_DIR = pathlib.Path(r"E:\提效小插件\efficiency-toolbox\设计知识库")
SAMPLES_DIR = BASE_DIR / "行业样本_10000"
BOOKS_14_DIR = BASE_DIR / "经典书籍"
BOOKS_140_DIR = BASE_DIR / "经典书籍_140"

OUT_SAMPLES_STATS = SAMPLES_DIR / "100行业18000样本总统计.json"
OUT_BOOKS_CATALOG = BOOKS_140_DIR / "140典籍总规则目录.json"

HEX_RE = re.compile(r"^#[0-9A-Fa-f]{6}$")

VALID_TOPOLOGIES = {
    "swiss_poster_grid",
    "apothecary_label_grid",
    "split_color_poster",
    "oriental_scroll_plaque",
    "monogram_pattern_frame",
    "cyber_tech_blueprint",
    "craft_stamp_woodcut",
    "editorial_bleed_type",
    "flavor_series_matrix",
    "quiet_luxury_emboss",
    "bauhaus_modular_poster",
    "window_cutout_theater",
}

VALID_TYPO_LOCKUPS = {
    "oversized_display_bleed",
    "vertical_cjk_seal",
    "condensed_allcaps_tracked",
    "serif_contrast_editorial",
    "tabular_mono_data",
    "calligraphy_badge",
    "giant_numeral_anchor",
    "stacked_bilingual_block",
}

VALID_HERO_MECHANISMS = {
    "photo_studio",
    "bespoke_illustration",
    "guilloche_pattern",
    "super_typography",
    "color_block_geometry",
    "data_infographic_spec",
    "monogram_emblem",
    "material_texture_emboss",
}

VALID_PANEL_CONTINUITIES = {
    "wrap_band_360",
    "bleed_edge_type",
    "inner_lid_story",
    "subbox_flavor_color_code",
    "spine_index_code",
    "framed_back_spec",
    "diecut_sleeve_reveal",
}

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
    ("Brand A/B", re.compile(r"(?<!World )\bBrand\s+[A-Z]\b")),
    ("Sample N", re.compile(r"\bSample\s+\d+\b", re.IGNORECASE)),
    ("Test Sample", re.compile(r"\bTest\s+Sample\b", re.IGNORECASE)),
    ("TBD", re.compile(r"\bTBD\b")),
    ("TODO", re.compile(r"\bTODO\b")),
    ("FIXME", re.compile(r"\bFIXME\b")),
    ("Lorem ipsum", re.compile(r"Lorem\s+ipsum", re.IGNORECASE)),
    ("placeholder", re.compile(r"\bplaceholder\b", re.IGNORECASE)),
    ("XXX", re.compile(r"\bXXX\b")),
]


def check_utf8_no_bom(path: pathlib.Path, errors: list[dict[str, Any]]) -> str | None:
    raw = path.read_bytes()
    if raw.startswith(b"\xef\xbb\xbf"):
        errors.append({
            "file": path.name,
            "line": 1,
            "code": "UTF8_BOM",
            "message": "File contains UTF-8 BOM",
        })
        try:
            return raw.decode("utf-8-sig")
        except UnicodeDecodeError as exc:
            errors.append({
                "file": path.name,
                "line": None,
                "code": "INVALID_UTF8",
                "message": str(exc),
            })
            return None
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError as exc:
        errors.append({
            "file": path.name,
            "line": None,
            "code": "INVALID_UTF8",
            "message": str(exc),
        })
        return None


def is_hex(val: Any) -> bool:
    return isinstance(val, str) and bool(HEX_RE.match(val.strip()))


def hex_relative_luminance(hex_color: str) -> float:
    h = hex_color.strip().lstrip("#")
    r = int(h[0:2], 16) / 255.0
    g = int(h[2:4], 16) / 255.0
    b = int(h[4:6], 16) / 255.0

    def lin(c: float) -> float:
        return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4

    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)


def hex_saturation(hex_color: str) -> float:
    h = hex_color.strip().lstrip("#")
    r = int(h[0:2], 16) / 255.0
    g = int(h[2:4], 16) / 255.0
    b = int(h[4:6], 16) / 255.0
    mx, mn = max(r, g, b), min(r, g, b)
    if mx <= 1e-6:
        return 0.0
    return (mx - mn) / mx


def is_dark_fullbleed_ground(hex_color: str) -> bool:
    """True when ground is a dark/deep full-bleed color (relative luminance < 0.22)."""
    return hex_relative_luminance(hex_color) < 0.22


def is_colored_brand_ground(hex_color: str) -> bool:
    """True when ground is dark OR distinctly chromatic brand ground (non-plain-white)."""
    lum = hex_relative_luminance(hex_color)
    sat = hex_saturation(hex_color)
    return lum < 0.28 or (lum < 0.72 and sat >= 0.24)


def scan_placeholders(obj: Any) -> list[tuple[str, str]]:
    hits: list[tuple[str, str]] = []
    if isinstance(obj, str):
        for label, pat in PLACEHOLDER_PATTERNS:
            if pat.search(obj):
                hits.append((label, obj[:80]))
    elif isinstance(obj, list):
        for item in obj:
            hits.extend(scan_placeholders(item))
    elif isinstance(obj, dict):
        for v in obj.values():
            hits.extend(scan_placeholders(v))
    return hits


def norm_key(s: str) -> str:
    return re.sub(r"\s+", " ", (s or "").strip()).lower()


def verify_and_aggregate_samples() -> tuple[dict[str, Any], list[dict[str, Any]], list[dict[str, Any]]]:
    hard_errors: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []

    seen_global_ids: dict[str, str] = {}
    total_samples = 0
    total_hex_checked = 0
    placeholder_hit_count = 0

    global_topo = Counter()
    global_typo = Counter()
    global_hero = Counter()
    global_cont = Counter()
    global_price = Counter()
    global_channel = Counter()
    global_dark_count = 0
    global_colored_ground_count = 0
    global_ws_sum = 0.0
    global_hero_sum = 0.0
    global_text_sum = 0.0
    global_margin_sum = 0.0
    global_ar_sum = 0.0
    global_ratio_count = 0

    per_industry: dict[str, dict[str, Any]] = {}

    for i in range(1, 101):
        iid = f"I{i:02d}"
        expected_count = 500 if i <= 20 else 100
        fname = f"{iid}_{expected_count}.jsonl"
        fpath = SAMPLES_DIR / fname
        if not fpath.exists():
            hard_errors.append({
                "file": fname,
                "line": None,
                "code": "MISSING_FILE",
                "message": f"Expected sample file missing: {fname}",
            })
            continue

        text = check_utf8_no_bom(fpath, hard_errors)
        if text is None:
            continue

        raw_lines = [ln for ln in text.splitlines() if ln.strip()]
        if len(raw_lines) != expected_count:
            hard_errors.append({
                "file": fname,
                "line": None,
                "code": "ROW_COUNT_MISMATCH",
                "message": f"Expected {expected_count} rows, got {len(raw_lines)}",
            })

        seen_brand_sku: dict[tuple[str, str], int] = {}
        topo_c = Counter()
        typo_c = Counter()
        hero_c = Counter()
        cont_c = Counter()
        price_c = Counter()
        channel_c = Counter()
        ground_c = Counter()
        accent_c = Counter()
        brands_set: set[str] = set()

        dark_cnt = 0
        colored_cnt = 0
        ws_sum = 0.0
        hero_sum = 0.0
        text_sum = 0.0
        margin_sum = 0.0
        ar_sum = 0.0
        ratio_cnt = 0
        valid_rows = 0

        for idx, line in enumerate(raw_lines, start=1):
            try:
                rec = json.loads(line)
            except json.JSONDecodeError as exc:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_JSON",
                    "message": str(exc),
                })
                continue

            if not isinstance(rec, dict):
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "ROW_NOT_OBJECT",
                    "message": "JSONL line is not a JSON object",
                })
                continue

            valid_rows += 1
            total_samples += 1

            # industry_id match
            rec_iid = rec.get("industry_id")
            if rec_iid != iid:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INDUSTRY_ID_MISMATCH",
                    "message": f"Expected {iid}, got {rec_iid!r}",
                })

            # id uniqueness
            rid = rec.get("id")
            if not isinstance(rid, str) or not rid.strip():
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "MISSING_ID",
                    "message": "Missing or empty id",
                })
            elif rid in seen_global_ids:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "DUPLICATE_ID",
                    "message": f"Duplicate id {rid!r} already seen in {seen_global_ids[rid]}",
                })
            else:
                seen_global_ids[rid] = f"{fname}:{idx}"

            # (brand, project_or_sku) uniqueness within industry
            brand = str(rec.get("brand", "") or "").strip()
            sku = str(rec.get("project_or_sku", "") or "").strip()
            if not brand or not sku:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "EMPTY_BRAND_OR_SKU",
                    "message": f"Empty brand ({brand!r}) or project_or_sku ({sku!r})",
                })
            else:
                brands_set.add(norm_key(brand))
                bs_key = (norm_key(brand), norm_key(sku))
                if bs_key in seen_brand_sku:
                    hard_errors.append({
                        "file": fname,
                        "line": idx,
                        "code": "DUPLICATE_BRAND_SKU",
                        "message": f"Duplicate (brand, project_or_sku)={bs_key!r} (first at line {seen_brand_sku[bs_key]})",
                    })
                else:
                    seen_brand_sku[bs_key] = idx

            # Enum checks
            lt = rec.get("layout_topology")
            tl = rec.get("typo_lockup")
            hm = rec.get("hero_mechanism")
            pc = rec.get("panel_continuity")
            if lt not in VALID_TOPOLOGIES:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_TOPOLOGY",
                    "message": f"Invalid layout_topology: {lt!r}",
                })
            else:
                topo_c[lt] += 1
                global_topo[lt] += 1

            if tl not in VALID_TYPO_LOCKUPS:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_TYPO_LOCKUP",
                    "message": f"Invalid typo_lockup: {tl!r}",
                })
            else:
                typo_c[tl] += 1
                global_typo[tl] += 1

            if hm not in VALID_HERO_MECHANISMS:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_HERO_MECHANISM",
                    "message": f"Invalid hero_mechanism: {hm!r}",
                })
            else:
                hero_c[hm] += 1
                global_hero[hm] += 1

            if pc not in VALID_PANEL_CONTINUITIES:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_PANEL_CONTINUITY",
                    "message": f"Invalid panel_continuity: {pc!r}",
                })
            else:
                cont_c[pc] += 1
                global_cont[pc] += 1

            pt = str(rec.get("price_tier", "") or "").strip()
            ch = str(rec.get("channel", "") or "").strip()
            if pt:
                price_c[pt] += 1
                global_price[pt] += 1
            if ch:
                channel_c[ch] += 1
                global_channel[ch] += 1

            # Palette hex check
            pal = rec.get("palette_4")
            if not isinstance(pal, list) or len(pal) != 4:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_PALETTE_LEN",
                    "message": f"palette_4 must be length 4, got {pal!r}",
                })
            else:
                pal_ok = True
                for hx in pal:
                    total_hex_checked += 1
                    if not is_hex(hx):
                        pal_ok = False
                        hard_errors.append({
                            "file": fname,
                            "line": idx,
                            "code": "INVALID_HEX",
                            "message": f"Invalid hex color: {hx!r}",
                        })
                if pal_ok:
                    g_hex = pal[0].upper()
                    a_hex = pal[2].upper()
                    ground_c[g_hex] += 1
                    accent_c[a_hex] += 1
                    if is_dark_fullbleed_ground(g_hex):
                        dark_cnt += 1
                        global_dark_count += 1
                    if is_colored_brand_ground(g_hex):
                        colored_cnt += 1
                        global_colored_ground_count += 1

            # composition_ratios: [whitespace_pct, hero_pct, text_pct, margin_pct, aspect_ratio]
            ratios = rec.get("composition_ratios")
            if isinstance(ratios, list) and len(ratios) >= 5 and all(isinstance(x, (int, float)) for x in ratios[:5]):
                ws_sum += float(ratios[0])
                hero_sum += float(ratios[1])
                text_sum += float(ratios[2])
                margin_sum += float(ratios[3])
                ar_sum += float(ratios[4])
                ratio_cnt += 1
                global_ws_sum += float(ratios[0])
                global_hero_sum += float(ratios[1])
                global_text_sum += float(ratios[2])
                global_margin_sum += float(ratios[3])
                global_ar_sum += float(ratios[4])
                global_ratio_count += 1
            else:
                hard_errors.append({
                    "file": fname,
                    "line": idx,
                    "code": "INVALID_COMPOSITION_RATIOS",
                    "message": f"Invalid composition_ratios: {ratios!r}",
                })

            # Placeholder scan
            ph_hits = scan_placeholders(rec)
            if ph_hits:
                placeholder_hit_count += len(ph_hits)
                for lbl, snippet in ph_hits:
                    hard_errors.append({
                        "file": fname,
                        "line": idx,
                        "code": "PLACEHOLDER_WORD",
                        "message": f"Placeholder '{lbl}' in {rid}: {snippet!r}",
                    })

        denom = max(1, valid_rows)
        r_denom = max(1, ratio_cnt)
        per_industry[iid] = {
            "industry_id": iid,
            "file": fname,
            "sample_count": valid_rows,
            "unique_brands": len(brands_set),
            "top_topology": topo_c.most_common(1)[0][0] if topo_c else "",
            "secondary_topology": topo_c.most_common(2)[1][0] if len(topo_c) >= 2 else (topo_c.most_common(1)[0][0] if topo_c else ""),
            "top_typo_lockup": typo_c.most_common(1)[0][0] if typo_c else "",
            "top_hero_mechanism": hero_c.most_common(1)[0][0] if hero_c else "",
            "top_panel_continuity": cont_c.most_common(1)[0][0] if cont_c else "",
            "top_price_tier": price_c.most_common(1)[0][0] if price_c else "premium",
            "top_topologies": [[k, v] for k, v in topo_c.most_common(5)],
            "top_typo_lockups": [[k, v] for k, v in typo_c.most_common(4)],
            "top_hero_mechanisms": [[k, v] for k, v in hero_c.most_common(4)],
            "top_panel_continuities": [[k, v] for k, v in cont_c.most_common(4)],
            "dark_fullbleed_ground_pct": round(100.0 * dark_cnt / denom, 2),
            "colored_brand_ground_pct": round(100.0 * colored_cnt / denom, 2),
            "avg_whitespace_pct": round(ws_sum / r_denom, 2),
            "avg_hero_pct": round(hero_sum / r_denom, 2),
            "avg_text_pct": round(text_sum / r_denom, 2),
            "avg_margin_pct": round(margin_sum / r_denom, 2),
            "avg_aspect_ratio": round(ar_sum / r_denom, 3),
            "top_ground_hexes": [[k, v] for k, v in ground_c.most_common(4)],
            "top_accent_hexes": [[k, v] for k, v in accent_c.most_common(4)],
            "price_tier_distribution": dict(price_c),
        }

    # Verify & summarize the 4 expand_*_dna_*.json files
    expand_files = [
        "expand_1_dna_I21_I40.json",
        "expand_2_dna_I41_I60.json",
        "expand_3_dna_I61_I80.json",
        "expand_4_dna_I81_I100.json",
    ]
    expand_summary: list[dict[str, Any]] = []
    seen_expand_ids: set[str] = set()
    for ef in expand_files:
        ep = SAMPLES_DIR / ef
        if not ep.exists():
            hard_errors.append({
                "file": ef,
                "line": None,
                "code": "MISSING_EXPAND_DNA",
                "message": f"Missing expand DNA file: {ef}",
            })
            continue
        etext = check_utf8_no_bom(ep, hard_errors)
        if etext is None:
            continue
        try:
            ed = json.loads(etext)
        except json.JSONDecodeError as exc:
            hard_errors.append({
                "file": ef,
                "line": exc.lineno,
                "code": "INVALID_JSON",
                "message": str(exc),
            })
            continue
        inds = ed.get("industries", [])
        if len(inds) != 20:
            hard_errors.append({
                "file": ef,
                "line": None,
                "code": "EXPAND_COUNT_MISMATCH",
                "message": f"Expected 20 industries in {ef}, got {len(inds)}",
            })
        for ind in inds:
            eid = ind.get("industry_id", "")
            if eid in seen_expand_ids:
                hard_errors.append({
                    "file": ef,
                    "line": None,
                    "code": "DUPLICATE_EXPAND_ID",
                    "message": f"Duplicate industry_id {eid} in expand DNA files",
                })
            seen_expand_ids.add(eid)
            # Extract compact summary for stats file
            st = per_industry.get(eid, {})
            expand_summary.append({
                "industry_id": eid,
                "source_file": ef,
                "category_key": ind.get("category_key", ""),
                "display_name": ind.get("display_name", ""),
                "display_name_en": ind.get("display_name_en", ""),
                "legacy_bucket": ind.get("legacy_bucket") or ind.get("legacy_category_bucket", "custom"),
                "mapped_system_key": ind.get("mapped_system_key", "swiss_flagship"),
                "preferred_topology": ind.get("preferred_topology") or st.get("top_topology", "swiss_poster_grid"),
                "preferred_typo_lockup": ind.get("preferred_typo_lockup") or st.get("top_typo_lockup", "condensed_allcaps_tracked"),
                "preferred_hero_mechanism": ind.get("preferred_hero_mechanism") or st.get("top_hero_mechanism", "super_typography"),
                "measured_top_topology": st.get("top_topology", ""),
                "measured_dark_fullbleed_pct": st.get("dark_fullbleed_ground_pct", 0.0),
            })

    if total_samples != 18000:
        hard_errors.append({
            "file": "行业样本_10000",
            "line": None,
            "code": "TOTAL_SAMPLES_MISMATCH",
            "message": f"Expected strictly 18000 samples, got {total_samples}",
        })
    if len(seen_expand_ids) != 80:
        hard_errors.append({
            "file": "expand_*_dna_*.json",
            "line": None,
            "code": "TOTAL_EXPAND_MISMATCH",
            "message": f"Expected 80 expanded industries I21..I100, got {len(seen_expand_ids)}",
        })

    g_denom = max(1, total_samples)
    gr_denom = max(1, global_ratio_count)
    stats_doc = {
        "schema_version": "3.0",
        "generated_at": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "verification": {
            "total_industries": len(per_industry),
            "core_20_samples": sum(per_industry[f"I{i:02d}"]["sample_count"] for i in range(1, 21) if f"I{i:02d}" in per_industry),
            "extended_80_samples": sum(per_industry[f"I{i:02d}"]["sample_count"] for i in range(21, 101) if f"I{i:02d}" in per_industry),
            "total_samples": total_samples,
            "unique_ids": len(seen_global_ids),
            "hex_colors_checked": total_hex_checked,
            "placeholder_hits": placeholder_hit_count,
            "hard_errors_count": len(hard_errors),
            "warnings_count": len(warnings),
            "passed": len(hard_errors) == 0,
        },
        "global_distributions": {
            "layout_topology": dict(global_topo.most_common()),
            "typo_lockup": dict(global_typo.most_common()),
            "hero_mechanism": dict(global_hero.most_common()),
            "panel_continuity": dict(global_cont.most_common()),
            "price_tier": dict(global_price.most_common()),
            "channel": dict(global_channel.most_common()),
            "dark_fullbleed_ground_pct": round(100.0 * global_dark_count / g_denom, 2),
            "colored_brand_ground_pct": round(100.0 * global_colored_ground_count / g_denom, 2),
            "avg_whitespace_pct": round(global_ws_sum / gr_denom, 2),
            "avg_hero_pct": round(global_hero_sum / gr_denom, 2),
            "avg_text_pct": round(global_text_sum / gr_denom, 2),
            "avg_margin_pct": round(global_margin_sum / gr_denom, 2),
            "avg_aspect_ratio": round(global_ar_sum / gr_denom, 3),
        },
        "industries": [per_industry[f"I{i:02d}"] for i in range(1, 101) if f"I{i:02d}" in per_industry],
        "expand_dna_80_summary": expand_summary,
    }
    return stats_doc, hard_errors, warnings


def verify_and_aggregate_books() -> tuple[dict[str, Any], list[dict[str, Any]], list[dict[str, Any]]]:
    hard_errors: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []

    books_list: list[dict[str, Any]] = []
    rules_list: list[dict[str, Any]] = []
    seen_book_ids: dict[str, str] = {}
    seen_titles: dict[str, str] = {}
    seen_rule_ids: dict[str, str] = {}

    # 1. Original 14 books in 经典书籍/*.json
    orig_files = [
        (BOOKS_14_DIR / "01_网格版式与包装结构七书规则.json", "grid_layout_structure_core7", 1),
        (BOOKS_14_DIR / "02_色彩构图与东方美学七书规则.json", "color_composition_eastern_core7", 8),
    ]
    for fpath, pillar, start_idx in orig_files:
        if not fpath.exists():
            hard_errors.append({
                "file": fpath.name,
                "line": None,
                "code": "MISSING_BOOK_FILE",
                "message": f"Missing {fpath.name}",
            })
            continue
        text = check_utf8_no_bom(fpath, hard_errors)
        if text is None:
            continue
        try:
            data = json.loads(text)
        except json.JSONDecodeError as exc:
            hard_errors.append({
                "file": fpath.name,
                "line": exc.lineno,
                "code": "INVALID_JSON",
                "message": str(exc),
            })
            continue

        for offset, b in enumerate(data.get("books", [])):
            canonical_id = f"B{start_idx + offset:02d}"
            raw_id = str(b.get("id", canonical_id))
            title_en = str(b.get("title_en", "") or "").strip()
            title_zh = str(b.get("title_zh", "") or "").strip()
            author = str(b.get("author", "") or "").strip()
            year = b.get("first_published", "")
            norm_t = norm_key(title_en)
            if not title_en:
                hard_errors.append({
                    "file": fpath.name,
                    "line": None,
                    "code": "EMPTY_BOOK_TITLE",
                    "message": f"Empty title_en for {raw_id}",
                })
            elif norm_t in seen_titles:
                hard_errors.append({
                    "file": fpath.name,
                    "line": None,
                    "code": "DUPLICATE_BOOK_TITLE",
                    "message": f"Duplicate book title {title_en!r} (already in {seen_titles[norm_t]})",
                })
            else:
                seen_titles[norm_t] = f"{fpath.name}:{canonical_id}"

            if canonical_id in seen_book_ids:
                hard_errors.append({
                    "file": fpath.name,
                    "line": None,
                    "code": "DUPLICATE_BOOK_ID",
                    "message": f"Duplicate canonical book id {canonical_id}",
                })
            seen_book_ids[canonical_id] = fpath.name

            books_list.append({
                "canonical_id": canonical_id,
                "raw_id": raw_id,
                "title_en": title_en,
                "title_zh": title_zh,
                "author": author,
                "year": year,
                "pillar": pillar,
                "source_file": fpath.name,
            })

        for r in data.get("codable_rules", []):
            rid = str(r.get("rule_id", "") or "").strip()
            if not rid:
                hard_errors.append({
                    "file": fpath.name,
                    "line": None,
                    "code": "EMPTY_RULE_ID",
                    "message": "Codable rule missing rule_id",
                })
                continue
            if rid in seen_rule_ids:
                hard_errors.append({
                    "file": fpath.name,
                    "line": None,
                    "code": "DUPLICATE_RULE_ID",
                    "message": f"Duplicate rule_id {rid} (first in {seen_rule_ids[rid]})",
                })
                continue
            seen_rule_ids[rid] = fpath.name
            rules_list.append({
                "rule_id": rid,
                "source_file": fpath.name,
                "source_books": [r.get("source_book_id") or r.get("source_book", "")],
                "category": r.get("domain", ""),
                "name": r.get("name") or r.get("implementation_hint", "")[:48],
                "threshold_or_formula": r.get("quantitative_formula_or_threshold") or r.get("formula") or r.get("quantitative_thresholds", ""),
                "action_or_hint": r.get("implementation_hint") or r.get("csharp_algorithm_hint") or r.get("principle", ""),
                "severity": r.get("severity", "medium"),
            })

    # 2. Expanded 126 books (B15..B140) in 经典书籍_140/*.jsonl
    book_jsonl_files = [
        "B15_B56_版式排印与网格42书.jsonl",
        "B57_B98_包装结构工艺与品牌42书.jsonl",
        "B99_B140_美术色彩构图与东西方美学42书.jsonl",
    ]
    for fn in book_jsonl_files:
        fp = BOOKS_140_DIR / fn
        if not fp.exists():
            hard_errors.append({
                "file": fn,
                "line": None,
                "code": "MISSING_BOOK_JSONL",
                "message": f"Missing {fn}",
            })
            continue
        text = check_utf8_no_bom(fp, hard_errors)
        if text is None:
            continue
        lines = [ln for ln in text.splitlines() if ln.strip()]
        if len(lines) != 42:
            hard_errors.append({
                "file": fn,
                "line": None,
                "code": "BOOK_COUNT_MISMATCH",
                "message": f"Expected 42 books in {fn}, got {len(lines)}",
            })
        for idx, ln in enumerate(lines, start=1):
            try:
                b = json.loads(ln)
            except json.JSONDecodeError as exc:
                hard_errors.append({
                    "file": fn,
                    "line": idx,
                    "code": "INVALID_JSON",
                    "message": str(exc),
                })
                continue
            bid = str(b.get("book_id", "") or "").strip()
            title_en = str(b.get("title_en", "") or "").strip()
            title_zh = str(b.get("title_zh", "") or "").strip()
            norm_t = norm_key(title_en)
            if not bid:
                hard_errors.append({
                    "file": fn,
                    "line": idx,
                    "code": "EMPTY_BOOK_ID",
                    "message": "Missing book_id",
                })
            elif bid in seen_book_ids:
                hard_errors.append({
                    "file": fn,
                    "line": idx,
                    "code": "DUPLICATE_BOOK_ID",
                    "message": f"Duplicate book_id {bid} (already in {seen_book_ids[bid]})",
                })
            else:
                seen_book_ids[bid] = f"{fn}:{idx}"

            if not title_en:
                hard_errors.append({
                    "file": fn,
                    "line": idx,
                    "code": "EMPTY_BOOK_TITLE",
                    "message": f"Empty title_en for {bid}",
                })
            elif norm_t in seen_titles:
                hard_errors.append({
                    "file": fn,
                    "line": idx,
                    "code": "DUPLICATE_BOOK_TITLE",
                    "message": f"Duplicate book title {title_en!r} (already in {seen_titles[norm_t]})",
                })
            else:
                seen_titles[norm_t] = f"{fn}:{bid}"

            ph_hits = scan_placeholders(b)
            if ph_hits:
                for lbl, snippet in ph_hits:
                    hard_errors.append({
                        "file": fn,
                        "line": idx,
                        "code": "PLACEHOLDER_WORD",
                        "message": f"Placeholder '{lbl}' in {bid}: {snippet!r}",
                    })

            books_list.append({
                "canonical_id": bid,
                "raw_id": bid,
                "title_en": title_en,
                "title_zh": title_zh,
                "author": str(b.get("author", "") or "").strip(),
                "year": b.get("year", ""),
                "pillar": str(b.get("pillar", "") or "").strip(),
                "source_file": fn,
            })

    # 3. Expanded codable rules JSONs in 经典书籍_140/*.json
    rule_json_files = [
        "B15_B56_可编码法则汇总.json",
        "B57_B98_可编码法则汇总.json",
        "B99_B140_可编码法则汇总.json",
    ]
    for fn in rule_json_files:
        fp = BOOKS_140_DIR / fn
        if not fp.exists():
            hard_errors.append({
                "file": fn,
                "line": None,
                "code": "MISSING_RULE_JSON",
                "message": f"Missing {fn}",
            })
            continue
        text = check_utf8_no_bom(fp, hard_errors)
        if text is None:
            continue
        try:
            data = json.loads(text)
        except json.JSONDecodeError as exc:
            hard_errors.append({
                "file": fn,
                "line": exc.lineno,
                "code": "INVALID_JSON",
                "message": str(exc),
            })
            continue
        for r in data.get("codable_rules", []):
            rid = str(r.get("rule_id", "") or "").strip()
            if not rid:
                hard_errors.append({
                    "file": fn,
                    "line": None,
                    "code": "EMPTY_RULE_ID",
                    "message": "Codable rule missing rule_id",
                })
                continue
            if rid in seen_rule_ids:
                hard_errors.append({
                    "file": fn,
                    "line": None,
                    "code": "DUPLICATE_RULE_ID",
                    "message": f"Duplicate rule_id {rid} (first in {seen_rule_ids[rid]})",
                })
                continue
            seen_rule_ids[rid] = fn

            src_books = r.get("source_book_ids")
            if not src_books:
                sb = r.get("source_book_id")
                src_books = [sb] if sb else []

            rules_list.append({
                "rule_id": rid,
                "source_file": fn,
                "source_books": src_books,
                "category": r.get("category", ""),
                "name": r.get("name") or r.get("name_zh", ""),
                "threshold_or_formula": r.get("threshold") or r.get("quantified_threshold") or r.get("formula_or_threshold", ""),
                "action_or_hint": r.get("action") or r.get("packaging_application") or r.get("packaging_action", ""),
                "severity": r.get("severity", "medium"),
            })

    if len(books_list) != 140:
        hard_errors.append({
            "file": "经典书籍+经典书籍_140",
            "line": None,
            "code": "TOTAL_BOOKS_MISMATCH",
            "message": f"Expected strictly 140 books, got {len(books_list)}",
        })
    if len(rules_list) < 300:
        hard_errors.append({
            "file": "经典书籍+经典书籍_140",
            "line": None,
            "code": "RULES_BELOW_300",
            "message": f"Expected >=300 codable rules, got {len(rules_list)}",
        })

    pillar_counts = Counter(b["pillar"] for b in books_list)
    rule_cat_counts = Counter(r["category"] for r in rules_list)
    rule_sev_counts = Counter(str(r["severity"]).lower() for r in rules_list)

    catalog_doc = {
        "schema_version": "3.0",
        "generated_at": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "verification": {
            "total_books": len(books_list),
            "original_core_books": 14,
            "expanded_books_b15_b140": len(books_list) - 14,
            "unique_book_ids": len(seen_book_ids),
            "unique_book_titles": len(seen_titles),
            "total_codable_rules": len(rules_list),
            "unique_rule_ids": len(seen_rule_ids),
            "hard_errors_count": len(hard_errors),
            "warnings_count": len(warnings),
            "passed": len(hard_errors) == 0,
        },
        "pillar_counts": dict(pillar_counts),
        "rule_category_counts": dict(rule_cat_counts.most_common()),
        "rule_severity_counts": dict(rule_sev_counts.most_common()),
        "books": books_list,
        "codable_rules": rules_list,
    }
    return catalog_doc, hard_errors, warnings


def main() -> int:
    samples_stats, sample_errs, sample_warns = verify_and_aggregate_samples()
    books_catalog, book_errs, book_warns = verify_and_aggregate_books()

    all_hard = sample_errs + book_errs
    print("=== V3 CORPUS VERIFICATION REPORT ===")
    print(f"Industries: {samples_stats['verification']['total_industries']} | "
          f"Samples: {samples_stats['verification']['total_samples']} "
          f"(Core20={samples_stats['verification']['core_20_samples']}, Ext80={samples_stats['verification']['extended_80_samples']})")
    print(f"Hex colors checked: {samples_stats['verification']['hex_colors_checked']} | "
          f"Placeholder hits: {samples_stats['verification']['placeholder_hits']}")
    print(f"Dark full-bleed ratio: {samples_stats['global_distributions']['dark_fullbleed_ground_pct']}% | "
          f"Colored brand ground ratio: {samples_stats['global_distributions']['colored_brand_ground_pct']}%")
    print(f"Avg whitespace: {samples_stats['global_distributions']['avg_whitespace_pct']}% | "
          f"Avg hero: {samples_stats['global_distributions']['avg_hero_pct']}% | "
          f"Avg margin: {samples_stats['global_distributions']['avg_margin_pct']}%")
    print(f"Books: {books_catalog['verification']['total_books']} (unique titles={books_catalog['verification']['unique_book_titles']}) | "
          f"Codable rules: {books_catalog['verification']['total_codable_rules']} (unique IDs={books_catalog['verification']['unique_rule_ids']})")
    print(f"Hard errors: {len(all_hard)} (samples={len(sample_errs)}, books={len(book_errs)}) | "
          f"Warnings: {len(sample_warns) + len(book_warns)}")

    if all_hard:
        print("\n--- HARD ERRORS (first 30) ---")
        for e in all_hard[:30]:
            print(" ", e)
        return 1

    OUT_SAMPLES_STATS.write_text(json.dumps(samples_stats, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    OUT_BOOKS_CATALOG.write_text(json.dumps(books_catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"\nWrote: {OUT_SAMPLES_STATS}")
    print(f"Wrote: {OUT_BOOKS_CATALOG}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

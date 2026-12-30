#!/usr/bin/env python3
"""
Generate macOS Palma.icns with all 11 official Apple Retina PNG-backed layers
(16px through 1024px) directly inside Standard Sandbox.

- If Human's canonical master PNG exists at <workspace-root>/Logo/Palma.png,
  composites it cleanly onto an Apple HIG macOS squircle with Heritage Nilavilakku Maroon framing.
- Until Human delivers Logo/Palma.png (P0.02), deterministically renders the swappable
  Palma Logo Slot (Ceremonial Nilavilakku Lamp & Generational Courtyard Roots on Teak-Obsidian
  #100B0C with Heritage Nilavilakku Maroon #E05263 / #F27A88, Antique Brass #D4A373, and
  Verdigris Story Teal #3FB6A8) so packaging works immediately and upgrades atomically when the
  final logo drops in.
"""

from __future__ import annotations

import io
import math
import pathlib
import struct
import sys
from PIL import Image, ImageDraw, ImageFilter


def build_logo_slot_fallback(size: int = 1024) -> Image.Image:
    """Render the Palma Nilavilakku Heritage Logo Slot onto a HIG macOS squircle."""
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pad = int(round(size * 0.09765625))  # 100px at 1024
    tile_size = size - pad * 2
    radius = int(round(tile_size * 0.225))

    # 1. Soft macOS contact elevation shadow.
    shadow_mask = Image.new("L", (size, size), 0)
    shadow_offset = int(round(size * 0.014))
    ImageDraw.Draw(shadow_mask).rounded_rectangle(
        (pad, pad + shadow_offset, size - pad, size - pad + shadow_offset),
        radius=radius,
        fill=84,
    )
    shadow_blur = shadow_mask.filter(ImageFilter.GaussianBlur(radius=size * 0.022))
    shadow_layer = Image.new("RGBA", (size, size), (12, 6, 8, 255))
    shadow_layer.putalpha(shadow_blur)
    canvas.alpha_composite(shadow_layer)

    # 2. Teak-Obsidian to Warm Rosewood squircle gradient (#2A1419 -> #100B0C).
    grad = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    grad_px = grad.load()
    for y in range(size):
        ty = max(0.0, min(1.0, (y - pad) / max(1, tile_size)))
        r = int(round(42 - 26 * ty))
        g = int(round(20 - 9 * ty))
        b = int(round(25 - 13 * ty))
        for x in range(size):
            grad_px[x, y] = (r, g, b, 255)

    hi_mask = Image.new("L", (size * 2, size * 2), 0)
    ImageDraw.Draw(hi_mask).rounded_rectangle(
        (pad * 2, pad * 2, (size - pad) * 2, (size - pad) * 2),
        radius=radius * 2,
        fill=255,
    )
    grad.putalpha(hi_mask.resize((size, size), Image.Resampling.LANCZOS))
    canvas.alpha_composite(grad)

    # 3. Warm Nilavilakku ambient glow behind the ceremonial flame.
    glow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    glow_cx = size // 2
    glow_cy = int(round(size * 0.34))
    glow_r = int(round(tile_size * 0.24))
    gd.ellipse(
        (glow_cx - glow_r, glow_cy - glow_r, glow_cx + glow_r, glow_cy + glow_r),
        fill=(224, 82, 99, 115),
    )
    glow = glow.filter(ImageFilter.GaussianBlur(radius=size * 0.065))
    glow_clipped = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    glow_clipped.paste(glow, (0, 0), hi_mask.resize((size, size), Image.Resampling.LANCZOS))
    canvas.alpha_composite(glow_clipped)

    # 4. Render crisp 2x supersampled Heritage Nilavilakku emblem & generational rings.
    hi = Image.new("RGBA", (size * 2, size * 2), (0, 0, 0, 0))
    d = ImageDraw.Draw(hi)
    s = 2
    cx = size  # center in 2x coordinates

    # Outer Heritage Maroon specular rim
    d.rounded_rectangle(
        (pad * s, pad * s, (size - pad) * s, (size - pad) * s),
        radius=radius * s,
        outline=(224, 82, 99, 138),
        width=10 * s,
    )

    # Subtle top Heritage tri-bar (Maroon #E05263 · Antique Brass #D4A373 · Verdigris Teal #3FB6A8)
    hair_y = int(round((pad + tile_size * 0.115) * s))
    seg_w = int(round(tile_size * 0.16 * s))
    gap = int(round(14 * s))
    d.line((cx - seg_w - gap - seg_w // 2, hair_y, cx - gap - seg_w // 2, hair_y), fill=(224, 82, 99, 245), width=13 * s)
    d.line((cx - seg_w // 2, hair_y, cx + seg_w // 2, hair_y), fill=(212, 163, 115, 245), width=13 * s)
    d.line((cx + gap + seg_w // 2, hair_y, cx + seg_w + gap + seg_w // 2, hair_y), fill=(63, 182, 168, 240), width=13 * s)

    # Generational Courtyard Halo Ring (subtle Brass + Maroon concentric arc)
    ring_cy = int(round(size * 0.53 * s))
    r_halo = int(round(tile_size * 0.32 * s))
    d.ellipse(
        (cx - r_halo, ring_cy - r_halo, cx + r_halo, ring_cy + r_halo),
        outline=(212, 163, 115, 92),
        width=10 * s,
    )

    # Ceremonial Nilavilakku Flame (smooth curved teardrop: Maroon-Rose outer + Warm Brass inner core)
    def teardrop_points(top_y: float, bot_y: float, max_half_w: float, steps: int = 48) -> list[tuple[float, float]]:
        pts: list[tuple[float, float]] = [(cx, top_y)]
        height = bot_y - top_y
        # Right half from pointed tip down to rounded base
        for i in range(1, steps + 1):
            t = i / steps
            # Classic flame profile: pointed tip at t=0, full rounded belly around t=0.68
            w = max_half_w * math.sin(math.pi * ((1.0 - t) ** 0.62))
            y = top_y + height * t
            pts.append((cx + w, y))
        # Left half from rounded base back up to pointed tip
        for i in range(steps - 1, 0, -1):
            t = i / steps
            w = max_half_w * math.sin(math.pi * ((1.0 - t) ** 0.62))
            y = top_y + height * t
            pts.append((cx - w, y))
        return pts

    flame_top_y = size * 0.235 * s
    flame_base_y = size * 0.448 * s
    flame_w = tile_size * 0.095 * s
    d.polygon(teardrop_points(flame_top_y, flame_base_y, flame_w), fill=(242, 122, 136, 255))

    inner_top = flame_top_y + 48 * s
    inner_bot = flame_base_y - 16 * s
    d.polygon(teardrop_points(inner_top, inner_bot, flame_w * 0.50), fill=(248, 224, 184, 255))

    # Oil Bowl (Thakali) in Antique Brass
    bowl_y = int(round(size * 0.465 * s))
    bowl_w = int(round(tile_size * 0.23 * s))
    bowl_h = int(round(tile_size * 0.068 * s))
    d.polygon(
        [
            (cx - bowl_w, bowl_y),
            (cx + bowl_w, bowl_y),
            (cx + int(round(bowl_w * 0.62)), bowl_y + bowl_h),
            (cx - int(round(bowl_w * 0.62)), bowl_y + bowl_h),
        ],
        fill=(212, 163, 115, 255),
    )
    # Maroon bowl accent band
    d.line(
        (cx - int(round(bowl_w * 0.88)), bowl_y + int(round(bowl_h * 0.22)),
         cx + int(round(bowl_w * 0.88)), bowl_y + int(round(bowl_h * 0.22))),
        fill=(224, 82, 99, 255),
        width=12 * s,
    )

    # Central Nilavilakku Pillar (Thandu) + 3 Generational Kinship Nodes along the shaft
    pillar_top = bowl_y + bowl_h - 4 * s
    pillar_bot = int(round(size * 0.725 * s))
    pillar_w = int(round(tile_size * 0.032 * s))
    d.rounded_rectangle(
        (cx - pillar_w, pillar_top, cx + pillar_w, pillar_bot),
        radius=12 * s,
        fill=(212, 163, 115, 255),
    )

    # Branching kinship nodes (Matrilineal & Patrilineal roots)
    mid_y = int(round((pillar_top + pillar_bot) * 0.50))
    branch_dx = int(round(tile_size * 0.16 * s))
    branch_dy = int(round(tile_size * 0.045 * s))
    d.line((cx, mid_y, cx - branch_dx, mid_y + branch_dy), fill=(224, 82, 99, 240), width=14 * s)
    d.line((cx, mid_y, cx + branch_dx, mid_y + branch_dy), fill=(63, 182, 168, 240), width=14 * s)
    node_r = int(round(24 * s))
    d.ellipse((cx - branch_dx - node_r, mid_y + branch_dy - node_r, cx - branch_dx + node_r, mid_y + branch_dy + node_r), fill=(242, 122, 136, 255))
    d.ellipse((cx + branch_dx - node_r, mid_y + branch_dy - node_r, cx + branch_dx + node_r, mid_y + branch_dy + node_r), fill=(63, 182, 168, 255))
    d.ellipse((cx - node_r, mid_y - node_r, cx + node_r, mid_y + node_r), fill=(250, 247, 245, 255))

    # Tiered Ceremonial Base (Peedam)
    base1_w = int(round(tile_size * 0.16 * s))
    base2_w = int(round(tile_size * 0.24 * s))
    d.rounded_rectangle(
        (cx - base1_w, pillar_bot - 12 * s, cx + base1_w, pillar_bot + 26 * s),
        radius=12 * s,
        fill=(212, 163, 115, 255),
    )
    d.rounded_rectangle(
        (cx - base2_w, pillar_bot + 24 * s, cx + base2_w, pillar_bot + 64 * s),
        radius=16 * s,
        fill=(224, 82, 99, 255),
    )

    canvas.alpha_composite(hi.resize((size, size), Image.Resampling.LANCZOS))
    return canvas


def build_from_canonical_png(logo_png_path: pathlib.Path, size: int = 1024) -> Image.Image:
    """Composite Human-delivered canonical Logo/Palma.png onto a HIG macOS squircle."""
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pad = int(round(size * 0.09765625))
    tile_size = size - pad * 2
    radius = int(round(tile_size * 0.225))

    shadow_mask = Image.new("L", (size, size), 0)
    shadow_offset = int(round(size * 0.014))
    ImageDraw.Draw(shadow_mask).rounded_rectangle(
        (pad, pad + shadow_offset, size - pad, size - pad + shadow_offset),
        radius=radius,
        fill=76,
    )
    shadow_layer = Image.new("RGBA", (size, size), (16, 11, 12, 255))
    shadow_layer.putalpha(shadow_mask.filter(ImageFilter.GaussianBlur(radius=size * 0.022)))
    canvas.alpha_composite(shadow_layer)

    tile = Image.new("RGBA", (size, size), (250, 247, 245, 255))
    hi_mask = Image.new("L", (size * 2, size * 2), 0)
    ImageDraw.Draw(hi_mask).rounded_rectangle(
        (pad * 2, pad * 2, (size - pad) * 2, (size - pad) * 2),
        radius=radius * 2,
        fill=255,
    )
    tile.putalpha(hi_mask.resize((size, size), Image.Resampling.LANCZOS))
    canvas.alpha_composite(tile)

    logo = Image.open(logo_png_path).convert("RGBA")
    target_px = int(round(tile_size * 0.90))
    logo_resized = logo.resize((target_px, target_px), Image.Resampling.LANCZOS)
    offset = (size - target_px) // 2
    canvas.alpha_composite(logo_resized, (offset, offset))
    return canvas


def png_bytes(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def main() -> int:
    if len(sys.argv) < 2 or len(sys.argv) > 3:
        print(f"Usage: {sys.argv[0]} <output.icns> [optional-preview-1024.png]", file=sys.stderr)
        return 2

    out_icns = pathlib.Path(sys.argv[1]).resolve()
    out_icns.parent.mkdir(parents=True, exist_ok=True)

    script_dir = pathlib.Path(__file__).resolve().parent
    repo_root = script_dir.parent.parent.parent
    canonical_logo_png = repo_root / "Logo" / "Palma.png"

    if canonical_logo_png.is_file():
        master = build_from_canonical_png(canonical_logo_png, size=1024)
        source_label = canonical_logo_png.name
    else:
        master = build_logo_slot_fallback(size=1024)
        source_label = "Palma Logo Slot (Nilavilakku fallback pending Logo/Palma.png)"

    if len(sys.argv) == 3:
        preview_path = pathlib.Path(sys.argv[2]).resolve()
        preview_path.parent.mkdir(parents=True, exist_ok=True)
        master.save(preview_path, format="PNG", optimize=True)

    icns_entries = [
        (b"icp4", 16),
        (b"icp5", 32),
        (b"ic11", 32),
        (b"icp6", 64),
        (b"ic12", 64),
        (b"ic07", 128),
        (b"ic08", 256),
        (b"ic13", 256),
        (b"ic09", 512),
        (b"ic14", 512),
        (b"ic10", 1024),
    ]

    png_cache: dict[int, bytes] = {}
    body = bytearray()
    for tag, px in icns_entries:
        if px not in png_cache:
            layer = master if px == 1024 else master.resize((px, px), Image.Resampling.LANCZOS)
            png_cache[px] = png_bytes(layer)
        payload = png_cache[px]
        body.extend(tag)
        body.extend(struct.pack(">I", len(payload) + 8))
        body.extend(payload)

    icns_bytes = b"icns" + struct.pack(">I", len(body) + 8) + bytes(body)
    out_icns.write_bytes(icns_bytes)

    print(
        f"Generated {out_icns} from {source_label} "
        f"({len(icns_bytes)} bytes, {len(icns_entries)} Retina ICNS layers)"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

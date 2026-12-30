#!/usr/bin/env python3
"""
Generate Windows MSIX visual tile PNG assets and Palma.ico inside Standard Sandbox.

- Uses Human's canonical master PNG at <workspace-root>/Logo/Palma.png if present;
- Otherwise imports Palma's deterministic Heritage Nilavilakku Logo Slot renderer from
  generate-macos-icns.py so Windows MSIX staging upgrades atomically when Logo/Palma.png arrives.

Usage:
  generate-windows-msix-assets.py <assets-output-dir>
"""

from __future__ import annotations

import importlib.util
import pathlib
import sys
from PIL import Image


def load_master_icon(script_dir: pathlib.Path, repo_root: pathlib.Path) -> Image.Image:
    human_logo = repo_root / "Logo" / "Palma.png"
    if human_logo.is_file():
        return Image.open(human_logo).convert("RGBA").resize((1024, 1024), Image.Resampling.LANCZOS)

    icns_script = script_dir / "generate-macos-icns.py"
    spec = importlib.util.spec_from_file_location("palma_icns_gen", icns_script)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Unable to load icon generator module from {icns_script}")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod.build_logo_slot_fallback(1024)


def main() -> int:
    if len(sys.argv) != 2:
        print(f"Usage: {sys.argv[0]} <assets-output-dir>", file=sys.stderr)
        return 2

    out_dir = pathlib.Path(sys.argv[1]).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)

    script_dir = pathlib.Path(__file__).resolve().parent
    repo_root = script_dir.parents[2]
    master = load_master_icon(script_dir, repo_root)

    square_targets = {
        "StoreLogo.png": 50,
        "Square44x44Logo.png": 44,
        "Square150x150Logo.png": 150,
    }
    for filename, px in square_targets.items():
        master.resize((px, px), Image.Resampling.LANCZOS).save(out_dir / filename, format="PNG")

    # Wide 310x150 tile centered on Teak-Obsidian #100B0C canvas
    wide = Image.new("RGBA", (310, 150), (16, 11, 12, 255))
    centered = master.resize((126, 126), Image.Resampling.LANCZOS)
    wide.alpha_composite(centered, ((310 - 126) // 2, (150 - 126) // 2))
    wide.save(out_dir / "Wide310x150Logo.png", format="PNG")

    # Multi-resolution Windows ICO
    master.save(
        out_dir / "Palma.ico",
        format="ICO",
        sizes=[(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )

    print(f"Generated Windows MSIX assets in {out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

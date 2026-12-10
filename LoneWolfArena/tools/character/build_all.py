"""Rebuild the whole character asset: python3 tools/character/build_all.py
Order: MPFB human+clothes -> mesh/texture processing -> animations -> GLB export -> validation ->
manifest -> the sneakers' branding painted out -> the committed GLB's triangle order kept in every
mesh whose geometry did not change (keep_layout.py: stage B's varies from run to run) -> NIGHT ALPHA's
textures and its manifest entry (its skins and the pieces it shares; finalize_manifest.py rewrites the
bundles without them) -> previews.
Intermediates go to tools/character/work/, previews to tools/character/previews/, outputs to
assets/character/.
Needs the MakeHuman/MPFB CC0 packs and extension under MH_ROOT (default ~/mh, see mpfb_boot.py)."""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
for step in ["build_stage_a.py", "build_stage_b.py", "animate.py", "export_glb.py", "validate_glb.py",
             "finalize_manifest.py", "debrand_shoes.py", "keep_layout.py", "make_wolf_bundle.py",
             "render_previews.py"]:
    print("==>", step, flush=True)
    subprocess.run([sys.executable, os.path.join(HERE, step)], check=True)

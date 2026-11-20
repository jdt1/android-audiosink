# Branding and application icons

The original Audio Sink application mark in `app/`, including its SVG sources,
generated PNG/ICO files and Android drawable equivalents, is covered by the
repository's [MIT licence](../LICENSE). It depicts waveform bars arriving in an
open receiver. The smaller tray drawing simplifies the waveform for 16–24 pixels.

The separate `jdt-logo-*.svg` and `spectrumlijn.svg` files are unchanged JDT
Engineering corporate brand assets from `jdtengineering/jdt-branding` at `2e95eb0`.
They are **not covered by the MIT licence**. Their inclusion identifies the project
owner and does not grant trademark rights or permission to imply JDT endorsement.
Use your own corporate branding for unrelated projects.

## Regenerate the application assets

From the repository root, with Python 3.10 or later:

```powershell
python -m venv .venv
./.venv/Scripts/python -m pip install -r scripts/requirements-icons.txt
./.venv/Scripts/python scripts/generate-icons.py
```

CairoSVG also needs Cairo available on the host. On Linux, install your
distribution's Cairo runtime package. On Windows, use a Cairo-enabled Python
environment or install the Cairo runtime separately. Generated assets are
checked in, so building either app does not require Python or Cairo.

The generator produces a 512-pixel PNG; Windows icons at 16–256 pixels; Android
adaptive, themed and notification vectors; and an ignored size preview under
`_local/`. Keep both SVG source drawings when changing the icon.

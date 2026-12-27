"""Download the NBA Stats (1947-present) CSV files used by the importer into data/raw/.

Source: Sumitro Datta, "NBA Stats (1947-present)", https://github.com/sumitrodatta/bball-reference-datasets
(data from Basketball-Reference). Pinned to one commit so imports are reproducible.

Usage:  python tools/download_dataset.py [target_dir]     (default: data/raw)
"""

import sys
import urllib.parse
import urllib.request
from pathlib import Path

REPO = "sumitrodatta/bball-reference-datasets"
COMMIT = "76a70b41ad1c13948f25c62c921ed822e5db7f0e"  # "2025-2026 end of season update", 2026-04-13
FILES = [
    "Player Season Info.csv",
    "Player Career Info.csv",
    "All-Star Selections.csv",
    "Player Totals.csv",
]


def main() -> int:
    target = Path(sys.argv[1] if len(sys.argv) > 1 else "data/raw")
    target.mkdir(parents=True, exist_ok=True)

    for name in FILES:
        url = f"https://raw.githubusercontent.com/{REPO}/{COMMIT}/Data/{urllib.parse.quote(name)}"
        destination = target / name
        with urllib.request.urlopen(url, timeout=60) as response:
            data = response.read()
        destination.write_bytes(data)
        print(f"{name}: {len(data):,} bytes")

    return 0


if __name__ == "__main__":
    sys.exit(main())

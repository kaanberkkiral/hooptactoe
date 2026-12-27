"""Write the current NBA rosters to data/current_season.csv (fallback source for the current-season sync).

Uses nba_api CommonAllPlayers with is_only_current_season=1: every row is a player of this season with his
NBA.com person id and current team. The sync matches players by that id (data/nba_person_map.csv links it to
Basketball-Reference ids), so no name matching is needed. stats.nba.com often blocks cloud servers: run this on
your own computer, then set DataSync:Source to Csv (or copy the file to the server).

Usage:  pip install nba_api==1.12.0
        python tools/build_current_season.py [output_csv]
"""

import csv
import sys
from pathlib import Path

from nba_api.stats.endpoints import commonallplayers


def main() -> int:
    output = Path(sys.argv[1] if len(sys.argv) > 1 else "data/current_season.csv")
    rows = commonallplayers.CommonAllPlayers(is_only_current_season=1, timeout=90).get_normalized_dict()["CommonAllPlayers"]

    written = 0
    with open(output, "w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["nba_person_id", "first_name", "last_name", "team_abbreviation"])
        for p in sorted(rows, key=lambda r: r["PERSON_ID"]):
            # DISPLAY_LAST_COMMA_FIRST is "Last, First"; players without a team have an empty abbreviation.
            last, _, first = p["DISPLAY_LAST_COMMA_FIRST"].partition(", ")
            writer.writerow([p["PERSON_ID"], first.strip(), last.strip(), p["TEAM_ABBREVIATION"] or ""])
            written += 1

    print(f"Written: {written} players to {output}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

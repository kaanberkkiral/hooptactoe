"""Map Basketball-Reference player ids to NBA.com person ids (for headshot photos).

Reads the dataset in data/raw/ (see download_dataset.py), fetches the full NBA.com player list with career
years (nba_api CommonAllPlayers) and writes data/nba_person_map.csv, which the importer reads.

Matching: normalized full name (accents, punctuation and case removed), then without a Jr./Sr./II/III suffix.
Namesakes are separated by career years. NBA.com years are season start years (2003 = 2003-04),
Basketball-Reference years are season end years (2004), hence the +1.

Photo check: the NBA CDN answers every id with HTTP 200 and serves a generic silhouette for players without a
headshot, so a photo counts only if its ETag differs from the silhouette's.

Usage:  pip install nba_api==1.12.0
        python tools/build_person_map.py [raw_dir] [output_csv] [--no-photo-check]
"""

import csv
import http.client
import re
import sys
import time
import unicodedata
import urllib.request
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from nba_api.stats.endpoints import commonallplayers

PHOTO_URL = "https://cdn.nba.com/headshots/nba/latest/1040x760/{}.png"
YEAR_TOLERANCE = 2
SUFFIX = re.compile(r"\s+(jr|sr|ii|iii|iv|v)$")
SPECIAL = str.maketrans({"ı": "i", "ø": "o", "ł": "l", "đ": "d", "æ": "ae", "œ": "oe", "ß": "ss"})


def normalize(name: str) -> str:
    """Same rules as HoopTacToe.Application NameNormalizer."""
    name = unicodedata.normalize("NFKD", name.lower().translate(SPECIAL))
    name = "".join(c for c in name if not unicodedata.combining(c))
    name = re.sub(r"[^a-z0-9\s]", "", name.replace("-", " "))
    return re.sub(r"\s+", " ", name).strip()


def load_bbref_players(raw: Path) -> list[dict]:
    # Career years from NBA/BAA seasons only: Player Career Info also counts ABA years, NBA.com does not.
    seasons = defaultdict(list)
    with open(raw / "Player Season Info.csv", encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if r["lg"] in ("NBA", "BAA"):
                seasons[r["player_id"]].append(int(r["season"]))
    with open(raw / "Player Career Info.csv", encoding="utf-8") as f:
        return [
            {"id": r["player_id"], "name": r["player"], "from": min(seasons[r["player_id"]]), "to": max(seasons[r["player_id"]])}
            for r in csv.DictReader(f)
            if r["player_id"] in seasons
        ]


def load_nba_players() -> list[dict]:
    rows = commonallplayers.CommonAllPlayers(is_only_current_season=0, timeout=90).get_normalized_dict()
    return [
        {"id": p["PERSON_ID"], "name": p["DISPLAY_FIRST_LAST"], "from": int(p["FROM_YEAR"]) + 1, "to": int(p["TO_YEAR"]) + 1}
        for p in rows["CommonAllPlayers"]
        if p["FROM_YEAR"] and p["TO_YEAR"]
    ]


def last_name(name: str) -> str:
    parts = SUFFIX.sub("", normalize(name)).split(" ")
    return parts[-1] if parts else ""


def year_distance(a: dict, b: dict) -> int:
    return abs(a["from"] - b["from"]) + abs(a["to"] - b["to"])


def match(bbref: list[dict], nba: list[dict]) -> dict[str, tuple[int, str]]:
    by_name, by_short = defaultdict(list), defaultdict(list)
    for p in nba:
        by_name[normalize(p["name"])].append(p)
        by_short[SUFFIX.sub("", normalize(p["name"]))].append(p)

    proposals = []  # (distance, bbref id, nba id, method)
    for player in bbref:
        key = normalize(player["name"])
        for candidates, method in ((by_name.get(key), "name"), (by_short.get(SUFFIX.sub("", key)), "name-no-suffix")):
            fitting = [c for c in candidates or [] if abs(c["from"] - player["from"]) <= YEAR_TOLERANCE]
            if fitting:
                best = min(fitting, key=lambda c: year_distance(c, player))
                proposals.append((year_distance(best, player), player["id"], best["id"], method))
                break

    # Nicknames ("Tiny" Archibald = "Nate" Archibald): same last name and both career ends within one season,
    # accepted only when that combination is unique on both sides.
    matched = {bbref_id for _, bbref_id, _, _ in proposals}
    by_surname = defaultdict(list)
    for p in nba:
        by_surname[last_name(p["name"])].append(p)
    bbref_by_surname = defaultdict(list)
    for player in bbref:
        bbref_by_surname[last_name(player["name"])].append(player)
    for player in bbref:
        if player["id"] in matched:
            continue
        surname = last_name(player["name"])
        close = lambda a, b: abs(a["from"] - b["from"]) <= 1 and abs(a["to"] - b["to"]) <= 1
        fitting = [c for c in by_surname.get(surname, []) if close(c, player)]
        rivals = [b for b in bbref_by_surname[surname] if fitting and close(fitting[0], b)]
        if len(fitting) == 1 and len(rivals) == 1:
            proposals.append((10 + year_distance(fitting[0], player), player["id"], fitting[0]["id"], "surname-years"))

    # Each NBA id goes to the closest Basketball-Reference player only.
    result, taken = {}, set()
    for _, bbref_id, nba_id, method in sorted(proposals):
        if bbref_id not in result and nba_id not in taken:
            result[bbref_id] = (nba_id, method)
            taken.add(nba_id)
    return result


def etag(person_id: int) -> str:
    request = urllib.request.Request(
        PHOTO_URL.format(person_id), method="HEAD", headers={"User-Agent": "Mozilla/5.0 (HoopTacToe person map)"})
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                return response.headers.get("ETag", "")
        except (OSError, http.client.HTTPException):
            if attempt == 4:
                raise
            time.sleep(2 ** attempt)
    return ""


def check_photos(person_ids: list[int]) -> set[int]:
    silhouette = etag(0)
    with ThreadPoolExecutor(max_workers=8) as pool:
        tags = list(pool.map(etag, person_ids))
    return {pid for pid, tag in zip(person_ids, tags) if tag and tag != silhouette}


def main() -> int:
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    raw = Path(args[0] if args else "data/raw")
    output = Path(args[1] if len(args) > 1 else "data/nba_person_map.csv")

    bbref = load_bbref_players(raw)
    nba = load_nba_players()
    matches = match(bbref, nba)

    if "--no-photo-check" in sys.argv:
        with_photo = {nba_id for nba_id, _ in matches.values()}
    else:
        with_photo = check_photos(sorted(nba_id for nba_id, _ in matches.values()))

    with open(output, "w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["bbref_id", "nba_person_id", "has_photo", "match"])
        for bbref_id in sorted(matches):
            nba_id, method = matches[bbref_id]
            writer.writerow([bbref_id, nba_id, "true" if nba_id in with_photo else "false", method])

    print(f"Basketball-Reference players: {len(bbref)}, NBA.com players: {len(nba)}")
    print(f"Matched: {len(matches)} ({len(matches) / len(bbref):.1%}), with photo: {len(with_photo)}")
    print(f"Written: {output}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

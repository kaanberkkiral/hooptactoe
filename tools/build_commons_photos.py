"""Find Wikimedia Commons photos for players without an NBA CDN headshot (second photo source).

Wikidata links Basketball-Reference player ids (property P2685, e.g. "j/jamesle01") to an image on Commons (P18),
so no name matching is needed. For every dataset player whose data/nba_person_map.csv row has no photo, the
script takes that image, asks the Commons API for a thumbnail (400 px requested; Commons
rounds up to its next standard width) and its author and license, and writes
data/commons_photos.csv, which the importer reads. Only CC BY, CC BY-SA, CC0 and public-domain files are kept;
the author, license and file page are stored so the client can show the attribution these licenses require.

Usage:  python tools/build_commons_photos.py [raw_dir] [person_map_csv] [output_csv]
"""

import csv
import html
import json
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

USER_AGENT = "HoopTacToe/0.1 (graduation project; https://github.com/kaanberkkiral/hooptactoe)"
WIKIDATA_SPARQL = "https://query.wikidata.org/sparql"
COMMONS_API = "https://commons.wikimedia.org/w/api.php"
THUMB_WIDTH = 400
BATCH = 50  # titles per Commons API request
FREE_LICENSE = re.compile(r"^(cc[ -]by(-sa)?([ -][\d.]+)?|cc0|public domain|pd\b)", re.IGNORECASE)
TAGS = re.compile(r"<[^>]+>")


def get_json(url: str, params: dict) -> dict:
    request = urllib.request.Request(url + "?" + urllib.parse.urlencode(params), headers={"User-Agent": USER_AGENT})
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                return json.load(response)
        except OSError:
            if attempt == 4:
                raise
            time.sleep(2 ** attempt)
    return {}


def players_without_cdn_photo(raw: Path, person_map: Path) -> set[str]:
    with open(raw / "Player Season Info.csv", encoding="utf-8") as f:
        players = {r["player_id"] for r in csv.DictReader(f) if r["lg"] in ("NBA", "BAA")}
    with open(person_map, encoding="utf-8") as f:
        with_photo = {r["bbref_id"] for r in csv.DictReader(f) if r["has_photo"] == "true"}
    return players - with_photo


def wikidata_images() -> dict[str, str]:
    """Basketball-Reference id → Commons file name (first image when Wikidata lists several)."""
    query = "SELECT ?id ?img WHERE { ?p wdt:P2685 ?id ; wdt:P18 ?img . }"
    rows = get_json(WIKIDATA_SPARQL, {"format": "json", "query": query})["results"]["bindings"]
    images = {}
    for row in sorted(rows, key=lambda r: (r["id"]["value"], r["img"]["value"])):
        bbref_id = row["id"]["value"].split("/")[-1]
        file_name = urllib.parse.unquote(row["img"]["value"].rsplit("/", 1)[-1])
        images.setdefault(bbref_id, file_name)
    return images


def plain(value: str) -> str:
    text = re.sub(r"\s+", " ", html.unescape(TAGS.sub("", value))).strip()
    return "Unknown author" if "unknown author" in text.lower() else text


def clean_url(url: str) -> str:
    """Drops the utm_* tracking query of thumbnail URLs and percent-encodes non-ASCII (the columns are varchar)."""
    return urllib.parse.quote(urllib.parse.urlsplit(url)._replace(query="").geturl(), safe=":/#[]@!$&'()*+,;=%")


def commons_info(file_names: list[str]) -> dict[str, dict]:
    """Commons file name → thumbnail URL, author, license and file page."""
    info = {}
    for start in range(0, len(file_names), BATCH):
        batch = file_names[start:start + BATCH]
        data = get_json(COMMONS_API, {
            "action": "query", "format": "json", "prop": "imageinfo",
            "iiprop": "url|extmetadata", "iiurlwidth": THUMB_WIDTH,
            "iiextmetadatafilter": "Artist|Credit|LicenseShortName|LicenseUrl",
            "titles": "|".join("File:" + name for name in batch),
        })["query"]
        # The API normalizes titles (underscores → spaces); map them back to the requested names.
        requested = {n["to"]: n["from"] for n in data.get("normalized", [])}
        for page in data["pages"].values():
            if "imageinfo" not in page:
                continue
            image = page["imageinfo"][0]
            meta = image.get("extmetadata", {})
            title = requested.get(page["title"], page["title"])
            info[title.removeprefix("File:")] = {
                "photo_url": clean_url(image.get("thumburl") or image["url"]),
                "author": plain(meta.get("Artist", {}).get("value", "")) or plain(meta.get("Credit", {}).get("value", "")),
                "license": plain(meta.get("LicenseShortName", {}).get("value", "")),
                "license_url": clean_url(meta.get("LicenseUrl", {}).get("value", "")),
                "source_url": clean_url(image["descriptionurl"]),
            }
        time.sleep(0.5)
    return info


def main() -> int:
    raw = Path(sys.argv[1] if len(sys.argv) > 1 else "data/raw")
    person_map = Path(sys.argv[2] if len(sys.argv) > 2 else "data/nba_person_map.csv")
    output = Path(sys.argv[3] if len(sys.argv) > 3 else "data/commons_photos.csv")

    wanted = players_without_cdn_photo(raw, person_map)
    images = {bbref_id: name for bbref_id, name in wikidata_images().items() if bbref_id in wanted}
    info = commons_info(sorted(set(images.values())))

    written, not_free = 0, []
    with open(output, "w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["bbref_id", "file", "photo_url", "author", "license", "license_url", "source_url"])
        for bbref_id in sorted(images):
            file_info = info.get(images[bbref_id])
            if file_info is None:
                continue
            if not FREE_LICENSE.match(file_info["license"]):
                not_free.append(f"{bbref_id}: {file_info['license'] or '?'}")
                continue
            writer.writerow([bbref_id, images[bbref_id], file_info["photo_url"], file_info["author"][:256] or "Unknown",
                             file_info["license"], file_info["license_url"], file_info["source_url"]])
            written += 1

    print(f"Players without an NBA CDN photo: {len(wanted)}, with a Wikidata image: {len(images)}")
    print(f"Written: {written} to {output}; skipped (license not accepted): {len(not_free)}")
    for line in not_free:
        print("  " + line)
    return 0


if __name__ == "__main__":
    sys.exit(main())

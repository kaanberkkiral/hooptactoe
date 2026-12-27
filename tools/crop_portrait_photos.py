"""Crop a head-and-shoulders portrait out of every Commons photo (Easy mode shows them as "who is this?" pictures).

Commons images for players without an NBA CDN headshot are a mix of portraits, action shots, team photos and
scans. This script takes each photo listed in data/commons_photos.csv (a 1280 px version when Commons has one,
cached in %TEMP%/hooptactoe-commons-large), finds the player's face with OpenCV's Haar face and eye detectors and
crops a square portrait around it, like an NBA.com headshot:
  * the face must be found by two different detectors (default and alt2 cascades), with an eye in its upper half
    (this removes false "faces" on shirts, hair, balls and crowds),
  * when there are several faces the largest must be clearly the largest (otherwise it is unclear who to show),
  * the face must be sharp and at least MIN_FACE px tall, so the portrait is not a blown-up blur.
Portraits are written to src/HoopTacToe.Web/Portraits/{bbref_id}.webp (served only through the match photo proxy,
never as static files) and listed in data/commons_portraits.csv with the original author, license and file page,
marked as cropped, which the importer reads. Photos without a usable face are left out (listed with the reason in
data/commons_portraits_rejected.csv), so those players have no photo and are not Easy targets.

Run after tools/build_commons_photos.py, then re-import:  python tools/crop_portrait_photos.py
Needs:  pip install opencv-python numpy pillow
"""

import csv
import hashlib
import io
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

USER_AGENT = "HoopTacToe/0.1 (graduation project; https://github.com/kaanberkkiral/hooptactoe)"
CACHE = Path(os.environ.get("TEMP", "/tmp")) / "hooptactoe-commons-large"
SOURCE = Path("data/commons_photos.csv")
OUTPUT = Path("data/commons_portraits.csv")
REJECTED = Path("data/commons_portraits_rejected.csv")
PORTRAITS = Path("src/HoopTacToe.Web/Portraits")
SIZE = 360  # output portrait, square
MIN_FACE = 56  # face height in source pixels
MIN_SHARPNESS = 40.0  # variance of the Laplacian on the face, resized to 128 px
SECOND_FACE_MAX = 0.6  # another face may be at most this share of the main face's height
SIDE = 2.5  # portrait side / face height
ABOVE = 0.55  # space above the face / face height
THUMB = re.compile(r"/\d+px-")
# Hand-picked crops (left, top, side in the downloaded picture) where the detector cannot decide on its own, e.g.
# fans behind the player whose faces are as big as his. Keeps every franchise pair at three Easy candidates.
MANUAL_CROPS = {
    "pavloal01": (580, 568, 600),  # Sasha Pavlović (NOP and UTA); fans in the background
}
FACES = cv2.CascadeClassifier(cv2.data.haarcascades + "haarcascade_frontalface_default.xml")
EYES = cv2.CascadeClassifier(cv2.data.haarcascades + "haarcascade_eye.xml")
CONFIRM = cv2.CascadeClassifier(cv2.data.haarcascades + "haarcascade_frontalface_alt2.xml")


def confirmed(gray, face) -> bool:
    """True when the second face detector also finds a face of about the same size at the same place."""
    x, y, w, h = face
    pad = h // 2
    top, left = max(0, y - pad), max(0, x - pad)
    region = gray[top:y + h + pad, left:x + w + pad]
    found = CONFIRM.detectMultiScale(region, scaleFactor=1.05, minNeighbors=4, minSize=(int(h * .6),) * 2)
    return any(abs((fx + fw / 2) - (x - left + w / 2)) < w / 3 and abs((fy + fh / 2) - (y - top + h / 2)) < h / 3
               for fx, fy, fw, fh in found)


def fetch(url: str) -> bytes | None:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    for attempt in range(6):
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                data = response.read()
            time.sleep(0.25)  # be polite to upload.wikimedia.org
            return data
        except urllib.error.HTTPError as error:
            if error.code in (400, 404, 500):
                return None
            time.sleep(5 * (attempt + 1))
        except OSError:
            time.sleep(5 * (attempt + 1))
    return None


def download(url: str) -> bytes | None:
    """The 1280 px thumbnail when the listed URL is a smaller thumbnail, else the listed file."""
    target = CACHE / (hashlib.sha1(url.encode()).hexdigest() + ".img")
    if target.exists():
        return target.read_bytes()
    large = THUMB.sub("/1280px-", url) if THUMB.search(url) else None
    data = (fetch(large) if large else None) or fetch(url)
    if data is not None:
        target.write_bytes(data)
    return data


def portrait(data: bytes | None, manual: tuple[int, int, int] | None = None) -> tuple[Image.Image | None, str | None]:
    """The cropped portrait, or None and the reason there is none."""
    if data is None:
        return None, "download failed"
    image = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
    if image is None:
        return None, "not an image"
    if manual is not None:
        left, top, side = manual
        crop = cv2.cvtColor(image[top:top + side, left:left + side], cv2.COLOR_BGR2RGB)
        return Image.fromarray(crop).resize((SIZE, SIZE), Image.LANCZOS), None
    gray = cv2.equalizeHist(cv2.cvtColor(image, cv2.COLOR_BGR2GRAY))
    height, width = gray.shape
    faces = FACES.detectMultiScale(gray, scaleFactor=1.08, minNeighbors=6, minSize=(MIN_FACE, MIN_FACE))
    faces = [f for f in sorted(faces, key=lambda f: f[3], reverse=True)
             if len(EYES.detectMultiScale(cv2.resize(gray[f[1]:f[1] + f[3], f[0]:f[0] + f[2]], (128, 128))[:72],
                                          scaleFactor=1.1, minNeighbors=5, minSize=(14, 14))) > 0
             and confirmed(gray, f)]
    if not faces:
        return None, "no face"
    x, y, w, h = faces[0]
    if len(faces) > 1 and faces[1][3] > SECOND_FACE_MAX * h:
        return None, "several faces"
    sharpness = cv2.Laplacian(cv2.resize(gray[y:y + h, x:x + w], (128, 128)), cv2.CV_64F).var()
    if sharpness < MIN_SHARPNESS:
        return None, f"blurry ({sharpness:.0f})"

    side = min(int(SIDE * h), width, height)
    left = min(max(0, x + w // 2 - side // 2), width - side)
    top = min(max(0, y - int(ABOVE * h)), height - side)
    crop = cv2.cvtColor(image[top:top + side, left:left + side], cv2.COLOR_BGR2RGB)
    return Image.fromarray(crop).resize((SIZE, SIZE), Image.LANCZOS), None


def main() -> int:
    CACHE.mkdir(parents=True, exist_ok=True)
    PORTRAITS.mkdir(parents=True, exist_ok=True)
    for old in PORTRAITS.glob("*.webp"):
        old.unlink()
    with SOURCE.open(encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f))

    kept, rejected = [], []
    for number, row in enumerate(rows, 1):
        picture, reason = portrait(download(row["photo_url"]), MANUAL_CROPS.get(row["bbref_id"]))
        if picture is None:
            rejected.append([row["bbref_id"], row["file"], reason])
        else:
            buffer = io.BytesIO()
            picture.save(buffer, "WEBP", quality=82, method=6)
            (PORTRAITS / f"{row['bbref_id']}.webp").write_bytes(buffer.getvalue())
            kept.append([row["bbref_id"], row["file"], f"portrait:{row['bbref_id']}.webp", row["author"],
                         row["license"] + ", cropped", row["license_url"], row["source_url"]])
        if number % 100 == 0:
            print(f"{number}/{len(rows)} checked, {len(kept)} portraits", flush=True)

    with OUTPUT.open("w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["bbref_id", "file", "photo_url", "author", "license", "license_url", "source_url"])
        writer.writerows(kept)
    with REJECTED.open("w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["bbref_id", "file", "reason"])
        writer.writerows(rejected)
    print(f"{len(kept)} portraits from {len(rows)} Commons photos; {len(rejected)} without a usable face.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

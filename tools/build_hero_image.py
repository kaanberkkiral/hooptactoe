"""Build the background picture of the sign-in and menu screens (src/HoopTacToe.Web/wwwroot/img/stars.webp).

Six free-licensed Wikimedia Commons photos of NBA stars are downloaded, cut out from their backgrounds with
rembg (BiRefNet segmentation model), desaturated a little and placed side by side on a transparent 2400 x 900 canvas whose bottom
fades out. The photos are listed in PHOTOS with author and license; the client shows the same list as credits
(js/credits.js). Because some photos are CC BY-SA, the composite is shared under CC BY-SA 4.0.

If a photo changes on Commons, check the result (a preview is written to the temp folder) and adjust LAYOUT.

Usage:  pip install "rembg[cpu]" opencv-python pillow numpy
        python tools/build_hero_image.py [output_webp]
"""

import sys
import tempfile
import time
import urllib.request
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageEnhance
from rembg import new_session, remove

USER_AGENT = "HoopTacToe/0.1 (graduation project; https://github.com/kaanberkkiral/hooptactoe)"
COMMONS = "https://upload.wikimedia.org/wikipedia/commons/"

# name: (path under COMMONS, author, license) — kept in step with js/credits.js
PHOTOS = {
    "giannis": ("thumb/9/9c/Giannis_Antetokounmpo_%2851915153421%29_%28cropped%29.jpg/960px-Giannis_Antetokounmpo_%2851915153421%29_%28cropped%29.jpg", "Erik Drost", "CC BY 2.0"),
    "curry": ("5/52/Stephen_Curry%2C_Olympic_Games_2024_%28cropped%29.jpg", "Clément Bardot", "CC BY-SA 4.0"),
    "lebron": ("thumb/7/7a/LeBron_James_%2851959977144%29_%28cropped2%29.jpg/960px-LeBron_James_%2851959977144%29_%28cropped2%29.jpg", "Erik Drost", "CC BY 2.0"),
    "kobe": ("thumb/3/36/Kobe_Bryant_Dec_2014.jpg/960px-Kobe_Bryant_Dec_2014.jpg", "Keith Allison", "CC BY-SA 2.0"),
    "durant": ("thumb/d/d3/Kevin_Durant%2C_Paris_2024_%28cropped%29.jpg/960px-Kevin_Durant%2C_Paris_2024_%28cropped%29.jpg", "Clément Bardot", "CC BY-SA 4.0"),
    "wemby": ("thumb/6/65/Victor_Wembanyama_San_Antonio_Spurs_2024.jpg/960px-Victor_Wembanyama_San_Antonio_Spurs_2024.jpg", "Frenchieinportland", "CC BY 4.0"),
}

# rembg model that finds the people in a photo (BiRefNet, portrait weights); downloaded on first use (~1 GB).
MODEL = "birefnet-portrait"
# Left to right: (name, height as share of the canvas, x centre as share of the width, layer)
LAYOUT = [("giannis", .76, .09, 0), ("curry", .80, .245, 1), ("lebron", .90, .415, 2),
          ("kobe", .80, .625, 1), ("durant", .78, .785, 0), ("wemby", .72, .925, 0)]
WIDTH, HEIGHT = 2400, 900


def download(folder: Path) -> None:
    for name, (path, _, _) in PHOTOS.items():
        target = folder / f"{name}.jpg"
        if target.exists():
            continue
        request = urllib.request.Request(COMMONS + path, headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(request, timeout=60) as response:
            target.write_bytes(response.read())
        time.sleep(2)  # Commons rate limit


def cut_out(file: Path, session) -> Image.Image:
    """The player on a transparent background, cropped to its outline."""
    image = remove(Image.open(file).convert("RGB"), session=session, post_process_mask=True)
    alpha = np.array(image.split()[3])
    # Keep the player and pieces of a real size (a ball); drop small leftover islands of crowd.
    count, labels, stats, _ = cv2.connectedComponentsWithStats((alpha > 24).astype(np.uint8))
    if count > 1:
        biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        keep = [i for i in range(1, count)
                if i == biggest or stats[i, cv2.CC_STAT_AREA] > .04 * stats[biggest, cv2.CC_STAT_AREA]]
        alpha = np.where(np.isin(labels, keep), alpha, 0).astype(np.uint8)
    image.putalpha(Image.fromarray(alpha))
    return image.crop(image.getbbox())


def compose(folder: Path) -> Image.Image:
    session = new_session(MODEL)
    canvas = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    for name, height_share, x_share, layer in sorted(LAYOUT, key=lambda item: item[3]):
        player = cut_out(folder / f"{name}.jpg", session)
        height = int(HEIGHT * height_share)
        player = player.resize((int(player.width * height / player.height), height), Image.LANCZOS)
        rgb = ImageEnhance.Color(player.convert("RGB")).enhance(.55)
        rgb = ImageEnhance.Brightness(rgb).enhance(1 if layer == 2 else .9)
        player = Image.merge("RGBA", (*rgb.split(), player.split()[3]))
        canvas.alpha_composite(player, (int(WIDTH * x_share - player.width / 2), HEIGHT - height))

    # Fade the bottom so the group sinks into the page.
    alpha = np.array(canvas.split()[3], dtype=np.float32)
    fade = np.ones(HEIGHT, np.float32)
    start = int(HEIGHT * .72)
    fade[start:] = np.linspace(1, 0, HEIGHT - start) ** 1.4
    canvas.putalpha(Image.fromarray((alpha * fade[:, None]).astype(np.uint8)))
    return canvas


def main() -> None:
    output = Path(sys.argv[1] if len(sys.argv) > 1 else "src/HoopTacToe.Web/wwwroot/img/stars.webp")
    folder = Path(tempfile.gettempdir()) / "hooptactoe-hero"
    folder.mkdir(exist_ok=True)
    download(folder)
    canvas = compose(folder)
    canvas.save(output, "WEBP", quality=78, method=6)
    preview = Image.new("RGBA", canvas.size, (15, 26, 46, 255))
    preview.alpha_composite(canvas)
    preview.convert("RGB").resize((1200, 450)).save(folder / "preview.jpg")
    print(f"wrote {output} ({output.stat().st_size // 1024} KB); preview: {folder / 'preview.jpg'}")


if __name__ == "__main__":
    main()

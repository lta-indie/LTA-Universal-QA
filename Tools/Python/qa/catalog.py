import json
import re
from pathlib import Path
from urllib.parse import urlparse

ROOT = Path(__file__).resolve().parent.parent
SUITES = {
    "ios": "iOS", "ipados": "iPadOS", "iphone-duo": "iOS",
    "watchos": "watchOS", "tvos": "tvOS", "visionos": "visionOS",
    "macos": "macOS", "carplay": "iOS",
}
FAMILIES = (
    "iPhone Standard", "iPhone Plus", "iPhone Pro", "iPhone Pro Max",
    "iPhone Mini", "iPhone SE", "iPhone Air", "iPhone e-series", "iPhone Duo",
    "Legacy iPhone", "Future foldable iPhone", "Future expandable iPhone",
    "iPod touch", "iPad", "iPad mini", "iPad Air", "iPad Pro", "Apple Watch",
    "Apple Watch SE", "Apple Watch Ultra", "Apple TV HD", "Apple TV 4K",
    "Apple Vision Pro", "MacBook Air", "MacBook Pro", "Mac mini", "Mac Studio",
    "Mac Pro", "iMac",
)
SERVICES = (
    "sign-in-with-apple", "game-center", "storekit", "iap", "subscription",
    "restore-purchase", "icloud", "cloud-save", "att", "privacy-manifest",
    "permissions", "push", "universal-links", "haptics", "audio-session",
    "bluetooth-interruption", "background-foreground", "memory-warning",
    "process-termination", "native-keyboard", "system-dialogs", "controllers",
    "apple-pencil", "voiceover",
)
DISPLAY = (
    "home-button", "notch", "dynamic-island", "rounded-corners", "retina",
    "display-zoom", "outer-display", "inner-display", "fold-posture", "safe-area",
    "multitasking", "stage-manager", "split-view", "window-resize",
    "external-display", "iphone-on-ipad", "ios-on-mac", "ios-on-vision",
    "spatial-window",
)
PHYSICAL = (
    "metal", "ram", "memory-pressure", "storage", "refresh-rate", "promotion",
    "thermal", "low-power", "battery", "cpu", "gpu", "soc",
)
RELEASE = ("fresh-install", "update", "save-migration", "testflight", "store-settings")
STATUSES = ("PASS", "FAIL", "NOT_RUN", "NOT_APPLICABLE", "MANUAL_REQUIRED", "BLOCKED")


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def version(value):
    if not isinstance(value, str) or not re.fullmatch(r"\d+(?:\.\d+){0,2}", value):
        raise ValueError(f"Expected numeric OS version, got {value!r}")
    parts = tuple(map(int, value.split(".")))
    return parts + (0,) * (3 - len(parts))


def official(url):
    if not isinstance(url, str):
        return False
    parsed = urlparse(url)
    return parsed.scheme == "https" and parsed.hostname in {
        "support.apple.com", "developer.apple.com", "www.apple.com",
    } and parsed.username is None


def load_catalog(path=ROOT / "data/devices.json"):
    records = read_json(path)["devices"]
    ids = set()
    for item in records:
        if item["id"] in ids or item["family"] not in FAMILIES or not official(item.get("source")):
            raise ValueError(f"Invalid or duplicate sourced device: {item['id']}")
        if not item.get("identifiers") or item.get("os") not in SUITES.values():
            raise ValueError(f"Missing model identifiers or unknown OS: {item['id']}")
        ids.add(item["id"])
    return records


def catalog_coverage(records):
    return [{"family": family, "records": sum(item["family"] == family for item in records)}
            for family in FAMILIES]

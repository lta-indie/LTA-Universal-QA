"""Import model identifiers from saved English-language Apple identification pages."""
import argparse
import json
import re
from html import unescape
from pathlib import Path
from urllib.parse import urljoin

from .catalog import official

SOURCES = {
    "iphone": ("en-us/108044", "iOS", "iPhone"),
    "ipad": ("en-us/108043", "iPadOS", "iPad"),
    "ipod": ("en-us/103823", "iOS", "iPod touch"),
    "watch": ("en-us/108056", "watchOS", "Apple Watch"),
    "tv": ("en-us/101605", "tvOS", "Apple TV"),
    "vision": ("en-us/125375", "visionOS", "Apple Vision Pro"),
    "air": ("en-asia/102869", "macOS", "MacBook Air"),
    "mbp": ("en-us/108052", "macOS", "MacBook Pro"),
    "mini": ("en-ie/102852", "macOS", "Mac mini"),
    "studio": ("en-ie/102231", "macOS", "Mac Studio"),
    "pro": ("en-gb/102887", "macOS", "Mac Pro"),
    "imac": ("en-us/108054", "macOS", "iMac"),
}


def plain(fragment):
    text = unescape(re.sub(r"</(?:p|li|ul|ol|div)>|<br\s*/?>", "\n", fragment, flags=re.I))
    return re.sub(r"<[^>]+>", "", text)


def family(name, base):
    key = name.lower()
    if base == "iPhone":
        for word, label in (("duo", "Duo"), ("pro max", "Pro Max"), ("pro", "Pro"),
                            ("plus", "Plus"), ("mini", "Mini"), ("se", "SE"), ("air", "Air")):
            if re.search(rf"\b{word}\b", key):
                return f"iPhone {label}"
        if re.search(r"\b\d+e\b", key):
            return "iPhone e-series"
        return "iPhone Standard" if re.match(r"iphone (?:1[1-9]|[2-9]\d)\b", key) else "Legacy iPhone"
    if base == "iPad":
        return next(("iPad " + s for s in ("mini", "Air", "Pro") if key.startswith("ipad " + s.lower())), base)
    if base == "Apple Watch":
        return next(("Apple Watch " + s for s in ("SE", "Ultra") if re.match(r"apple watch " + s.lower() + r"\b", key)), base)
    if base == "Apple TV":
        return next(("Apple TV " + s for s in ("HD", "4K") if key.startswith("apple tv " + s.lower())), None)
    return base


def parse_page(html, source, os_name, base):
    sections = re.split(r"<h[23]\b[^>]*>(.*?)</h[23]>", html, flags=re.I | re.S)
    records = []
    for title, content in zip(sections[1::2], sections[2::2]):
        title = " ".join(plain(title).split())
        if not title.lower().startswith(base.lower()) or not (group := family(title, base)):
            continue
        body = plain(content)
        if os_name == "macOS":
            ids = re.findall(r"\b(?:Mac\s?(?:Book(?:Air|Pro)?|mini|Pro)?|iMac(?:Pro)?)\d+,\d+\b", body, re.I)
        else:
            ids = re.findall(r"\bA\d{4}\b", body)
        if not ids:
            continue
        slug = re.sub(r"[^a-z0-9]+", "-", title.lower()).strip("-")
        identifiers = list(dict.fromkeys(ids))
        record = {"id": slug + "-" + re.sub(r"[^a-z0-9]+", "-", identifiers[0].lower()),
                  "name": title, "family": group, "os": os_name, "identifiers": identifiers, "source": source}
        year = re.search(r"Year introduced:\s*(\d{4})", body, re.I)
        chip = re.search(r"Chip:\s*(M\d+(?:\s+(?:Max|Ultra|Pro))?)\s*(?:\n|$)", body, re.I)
        chip = chip or re.search(r"\b(M\d+(?:\s+(?:Max|Ultra|Pro))?)[,)]", title)
        if " or " in title:
            chip = None
        maximum = re.search(r"Newest compatible operating system:\s*([^\n]+)", body, re.I)
        capacity = re.search(r"\bCapacity:\s*([^\n]+)", body, re.I)
        specs = re.search(r'<a\b[^>]*href="([^"]+)"[^>]*>[^<]*(?:tech specs|technical specifications)[^<]*</a>',
                          content, re.I)
        if year:
            record["introduced"] = int(year[1])
        if chip:
            record["soc"] = "Apple " + chip[1]
        if maximum:
            record["latest_os_documented"] = maximum[1].strip()
        if capacity:
            record["storage_options_documented"] = capacity[1].strip()
        if specs:
            specs_url = urljoin(source, unescape(specs[1]))
            if official(specs_url):
                record["technical_specs_source"] = specs_url
        if group == "iPhone Duo":
            for area in ("outer", "inner"):
                screen = re.search(rf"(\d+(?:\.\d+)?)-inch [^.]*?\b{area} display", body, re.I)
                if screen:
                    record.setdefault("display", {})[area] = {"diagonal_inches": float(screen[1])}
        else:
            screen = re.search(r"(\d+(?:\.\d+)?)-inch", title)
            if base in {"iPhone", "iPad", "iMac", "MacBook Air", "MacBook Pro"}:
                screen = screen or re.search(r"(\d+(?:\.\d+)?)-inch [^.]*?\bdisplay\b", body, re.I)
                if screen:
                    record["display"] = {"diagonal_inches": float(screen[1])}
        records.append(record)
    return records


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("snapshots", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    records = {}
    for name, (route, os_name, family_name) in SOURCES.items():
        page = (args.snapshots / f"{name}.html").read_text(encoding="utf-8", errors="replace")
        found = parse_page(page, "https://support.apple.com/" + route, os_name, family_name)
        if not found:
            parser.error(f"No identifiable device entries in {name}.html")
        for item in found:
            if item["id"] in records and records[item["id"]] != item:
                parser.error(f"Ambiguous Apple source entry: {item['id']}")
            records[item["id"]] = item
    args.output.write_text(json.dumps({"devices": list(records.values())}, ensure_ascii=False, indent=2) + "\n",
                           encoding="utf-8")
    print(f"{len(records)} Apple identification records")


if __name__ == "__main__":
    main()

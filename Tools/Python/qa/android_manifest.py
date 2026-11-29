import re


ANDROID = "{http://schemas.android.com/apk/res/android}"
IDENTIFIER = re.compile(r"\.?[A-Za-z_$][\w$]*(?:\.[A-Za-z_$][\w$]*)+", re.ASCII)


def manifest_entries(elements):
    features, providers = [], []
    for kind, attributes in elements:
        name = attributes.get("name", "")
        if kind == "uses-feature":
            level = attributes.get("glEsVersion", "")
            if IDENTIFIER.fullmatch(name) or re.fullmatch(r"0x[0-9a-fA-F]{1,8}|[0-9]{1,10}", level):
                features.append({"name": name if IDENTIFIER.fullmatch(name) else None,
                                 "gl_es_version": level if not name else None,
                                 "required": attributes.get("required", "true") != "false"})
        if kind == "provider" and IDENTIFIER.fullmatch(name):
            providers.append({"class": name, "enabled": attributes.get("enabled", "true") != "false",
                              "exported": {"true": True, "false": False}.get(attributes.get("exported"))})
    return {"required_features": features, "startup_provider_candidates": providers}


def xml_tree_entries(text):
    entries = []
    for line in text.splitlines():
        stripped = line.strip()
        if stripped.startswith("E: "):
            entries.append((stripped.split()[1], {}))
        elif entries and stripped.startswith("A: "):
            match = re.match(r"A: http://schemas.android.com/apk/res/android:(\w+)(?:\(0x[0-9a-f]+\))?=(.*)", stripped)
            if match and match[1] in {"name", "required", "glEsVersion", "enabled", "exported"}:
                value = match[2]
                quoted = re.match(r'"([^"]*)"', value)
                entries[-1][1][match[1]] = quoted[1] if quoted else value
    return entries

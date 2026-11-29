import hashlib
import json
import re
from datetime import datetime, timezone


ADAPTERS = {
    "simulator": {"apple-xcresult"},
    "physical": {"apple-xcresult", "physical-review"},
    "manual": {"manual-review"},
    "artifact": {"apple-artifact", "unity-build", "manual-review"},
}
SCOPE_FIELDS = ("build", "suite", "device", "os", "version", "kind", "channel", "test", "hardware_model")


def sha256(value):
    return isinstance(value, str) and re.fullmatch(r"[a-f0-9]{64}", value) is not None


def identity(value):
    return isinstance(value, str) and re.fullmatch(r"[a-f0-9]{32}", value) is not None and int(value, 16) != 0


def revision(value):
    return isinstance(value, str) and re.fullmatch(r"(?:[a-f0-9]{40}|[a-f0-9]{64})", value) is not None and int(value, 16) != 0


def utc_timestamp(value):
    if not isinstance(value, str) or not re.fullmatch(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})", value):
        return None
    try:
        return datetime.fromisoformat(value)
    except ValueError:
        return None


def entry_digest(entry):
    canonical = json.dumps(entry, sort_keys=True, separators=(",", ":"), ensure_ascii=True, allow_nan=False)
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


def payload_files(entry, root):
    files = entry.get("files")
    if not isinstance(files, list) or not files:
        raise ValueError("Execution evidence requires a nonempty files list")
    seen = set()
    for file in files:
        name = file.get("path") if isinstance(file, dict) else file
        if not isinstance(name, str) or not name:
            raise ValueError("Evidence file requires a path")
        path = (root / name).resolve()
        if path in seen or not path.is_relative_to(root) or not path.is_file() or path.stat().st_size == 0:
            raise ValueError(f"Missing or invalid evidence file: {name}")
        seen.add(path)
        yield name, path, file.get("sha256") if isinstance(file, dict) else None


def nonempty(value):
    return isinstance(value, str) and bool(value.strip())


class ReleaseEvidence:
    def __init__(self, rules):
        self.now = datetime.now(timezone.utc)
        self.approvals = {}
        for approval in rules.get("evidence_approvals", []):
            digest = approval.get("sha256")
            if not sha256(digest) or not nonempty(approval.get("approved_by")) or digest in self.approvals:
                raise ValueError("Evidence approvals require unique SHA-256 pins and an approver")
            self.approvals[digest] = approval["approved_by"]
        self.waivers = rules.get("waivers", [])

    def verify(self, entry, root, build, artifact, kind):
        if entry.get("schema_version") != 1:
            return "Legacy result is diagnostic only; submit evidence schema version 1"
        if not sha256(artifact.get("fingerprint")) or entry.get("fingerprint") != artifact["fingerprint"]:
            return "Artifact SHA-256 does not match the selected build"
        if not revision(build.get("revision")) or entry.get("revision") != build["revision"]:
            return "Source revision does not match the selected build"
        if not identity(build.get("build_id")) or entry.get("build_id") != build["build_id"]:
            return "Build ID does not match the selected build"
        if not identity(entry.get("run_id")) or entry.get("adapter") not in ADAPTERS.get(kind, ()):
            return "Missing runner identity or unsupported adapter for this evidence kind"
        recorded = utc_timestamp(entry.get("recorded_at"))
        if recorded is None or recorded > self.now:
            return "Evidence timestamp must be a valid, non-future RFC 3339 date and time"
        if entry_digest(entry) not in self.approvals:
            return "Evidence digest has no approval in the trusted release profile"
        for name, path, digest in payload_files(entry, root):
            with path.open("rb") as stream:
                if not sha256(digest) or hashlib.file_digest(stream, "sha256").hexdigest() != digest:
                    return f"Evidence file SHA-256 mismatch: {name}"
        return None

    def waiver(self, scope, build, artifact):
        if not (sha256(artifact.get("fingerprint")) and identity(build.get("build_id")) and revision(build.get("revision"))):
            return None
        for waiver in self.waivers:
            if not all(waiver.get(field) == scope.get(field) for field in SCOPE_FIELDS):
                continue
            if (waiver.get("fingerprint"), waiver.get("revision"), waiver.get("build_id")) != (
                    artifact["fingerprint"], build["revision"], build["build_id"]):
                continue
            expiry = utc_timestamp(waiver.get("expires_at"))
            if expiry and expiry > self.now and all(nonempty(waiver.get(field)) for field in ("id", "approved_by", "reason")):
                return {field: waiver[field] for field in ("id", "approved_by", "reason", "expires_at")}
        return None

from xml.etree import ElementTree

from .apple import run


def read_test_results(path):
    root = ElementTree.parse(path).getroot()
    if root.tag != "test-run":
        raise ValueError("Expected Unity NUnit test-run XML")
    counts = {key: int(root.get(key, "0")) for key in ("total", "passed", "failed", "skipped", "inconclusive")}
    failures = [{"test": case.get("fullname") or case.get("name"),
                 "message": case.findtext("failure/message")}
                for case in root.iter("test-case") if case.get("result") == "Failed"]
    status = "FAIL" if counts["failed"] or root.get("result") == "Failed" else (
        "PASS" if counts["passed"] and not counts["skipped"] and not counts["inconclusive"]
        and counts["passed"] == counts["total"] and root.get("result") == "Passed" else "NOT_RUN")
    return {"status": status, "kind": "unity-editor", "counts": counts, "failures": failures}


def read_execution_result(xml, exit_code):
    report = {"status": "BLOCKED", "kind": "unity-editor", "reason": "Unity did not produce NUnit results"}
    if xml.is_file():
        try:
            report = read_test_results(xml)
        except (OSError, ValueError, ElementTree.ParseError) as error:
            report["reason"] = f"Unity produced unusable NUnit results: {error}"
    if exit_code != 0 and report["status"] == "PASS":
        report["status"] = "BLOCKED"
        report["reason"] = "Unity exited without confirming the passing test results"
    return report


def test(project, editor, out, mode, graphics="headless", category=None, *, timeout=1800):
    project, editor, out = project.resolve(), editor.resolve(), out.resolve()
    if not (project / "ProjectSettings/ProjectVersion.txt").is_file() or not editor.is_file():
        raise ValueError("Select a Unity project and a valid Unity editor executable.")
    out.mkdir(parents=True, exist_ok=True)
    xml, log = out / "results.xml", out / "unity.log"
    if xml.exists() or log.exists():
        raise ValueError("Use a new output directory for each Unity test run.")
    render_flags = {"headless": ["-nographics"], "default": [], "d3d11": ["-force-d3d11"]}[graphics]
    if graphics == "headless" and mode == "PlayMode" and category is None:
        category = "!LTA.Visual"
    args = [str(editor), "-batchmode", *render_flags, "-projectPath", str(project), "-runTests",
            "-testPlatform", mode, "-testResults", str(xml), "-logFile", str(log)]
    if category:
        args.extend(["-testCategory", category])
    visual = out / "visual"
    if mode == "PlayMode" and graphics != "headless":
        if visual.exists():
            raise ValueError("Use a new visual evidence directory for each Unity test run.")
        args.extend(["-ltaQaVisualOutput", str(visual)])
    operation = run(*args, timeout=timeout)
    report = read_execution_result(xml, operation["exit_code"])
    return {**report, "mode": mode, "graphics": graphics, "test_category": category,
            "visual_output": str(visual) if visual.is_dir() else None,
            "results": str(xml), "log": str(log), "operation": operation}

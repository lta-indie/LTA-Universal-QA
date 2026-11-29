from xml.etree import ElementTree as ET

from .sandbox_check import UNITY_LANES
from .sandbox_history import verify_run


def write_junit(directory, output):
    summary, _ = verify_run(directory.resolve())
    root = ET.Element("testsuites")
    for lane in ["python", *(lane for lane, _, _ in UNITY_LANES)]:
        suite = ET.SubElement(root, "testsuite", name=lane)
        raw = directory / lane / "results.xml"
        if lane != "python" and raw.is_file():
            for item in ET.parse(raw).iter("test-case"):
                test = ET.SubElement(suite, "testcase", name=item.get("name") or item.get("fullname", lane),
                                     classname=item.get("classname", lane), time=item.get("duration", "0"))
                status = item.get("result")
                if status == "Failed":
                    ET.SubElement(test, "failure", message="Unity test failed")
                elif status != "Passed":
                    ET.SubElement(test, "skipped", message=item.get("label") or status or "Unknown result")
        if not len(suite):
            status = summary["lanes"][lane]["status"]
            check = ET.SubElement(suite, "testcase", name=f"{lane} execution", classname="LTA.QA.CI")
            if status == "FAIL":
                ET.SubElement(check, "failure", message="Read the corresponding test lane report")
            elif status != "PASS":
                ET.SubElement(check, "skipped", message=status)
        for key, value in (("tests", len(suite)), ("failures", len(suite.findall("testcase/failure"))),
                           ("skipped", len(suite.findall("testcase/skipped")))):
            suite.set(key, str(value))
    output.parent.mkdir(parents=True, exist_ok=True)
    ET.ElementTree(root).write(output, encoding="utf-8", xml_declaration=True)

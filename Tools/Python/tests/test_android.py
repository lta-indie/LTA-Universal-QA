import io
import struct
import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock, patch
from zipfile import ZipFile

from qa.android import adb_destinations
from qa.android_artifact import aab_manifest, apk_manifest, apk_signer_certificates, file_sha256, inspect_artifact, inspect_elf, read_archive
from qa.android_emulator import emulator_name, emulator_smoke, stop_emulator, wait_for_boot
from qa.android_smoke import SANDBOX_APPLICATION_ID, SmokeStop, UpgradeApk, app_crash_events, smoke


def elf64(machine=183, alignment=16384):
    ident = b"\x7fELF\x02\x01\x01" + bytes(9)
    header = struct.pack("<HHIQQQIHHHHHH", 3, machine, 1, 0, 64, 0, 0, 64, 56, 1, 0, 0, 0)
    segment = struct.pack("<IIQQQQQQ", 1, 5, 0, 0, 0, 120, 120, alignment)
    return ident + header + segment


def process(args, stdout="", exit_code=0):
    return {"command": list(args), "exit_code": exit_code, "stdout": stdout, "stderr": ""}


AAB_MANIFEST = f'''<manifest xmlns:android="http://schemas.android.com/apk/res/android"
    package="{SANDBOX_APPLICATION_ID}" android:versionCode="2">
    <uses-sdk android:minSdkVersion="25" android:targetSdkVersion="36" />
    <uses-permission android:name="android.permission.VIBRATE" />
    <application><activity-alias android:name=".Launcher"><intent-filter>
    <action android:name="android.intent.action.MAIN" />
    <category android:name="android.intent.category.LAUNCHER" />
    </intent-filter></activity-alias></application>
</manifest>'''


class AndroidArtifactTests(unittest.TestCase):
    def test_only_verified_apk_signer_digests_are_recorded(self):
        output = f"Signer #1 certificate SHA-256 digest: {'A' * 64}\nSource Stamp Signer certificate SHA-256 digest: {'b' * 64}\n"
        self.assertEqual(apk_signer_certificates(process(("apksigner",), output)), ["a" * 64])
        self.assertEqual(apk_signer_certificates(process(("apksigner",), output, exit_code=1)), [])

    def test_elf_validates_architecture_and_all_load_segment_alignment(self):
        body = elf64()
        info = inspect_elf(io.BytesIO(body), len(body), "arm64-v8a")
        self.assertEqual(info["load_alignments"], [16384])
        self.assertTrue(info["supports_16k"])
        body = elf64(alignment=4096)
        self.assertFalse(inspect_elf(io.BytesIO(body), len(body), "arm64-v8a")["supports_16k"])
        with self.assertRaisesRegex(ValueError, "machine architecture"):
            inspect_elf(io.BytesIO(body), len(body), "x86_64")
        with self.assertRaisesRegex(ValueError, "header table"):
            inspect_elf(io.BytesIO(body[:80]), 80, "arm64-v8a")

    def test_manifest_parsers_read_android_ids_sdk_permissions_and_launchers(self):
        apk = apk_manifest(f"package: name='{SANDBOX_APPLICATION_ID}' versionCode='2'\n"
                           "sdkVersion:'25'\ntargetSdkVersion:'36'\nuses-permission-sdk-23: name='android.permission.VIBRATE'\n"
                           "launchable-activity: name='com.example.Launcher'\n")
        bundle = aab_manifest(AAB_MANIFEST)
        for manifest in (apk, bundle):
            self.assertEqual(manifest["application_id"], SANDBOX_APPLICATION_ID)
            self.assertEqual((manifest["min_sdk"], manifest["target_sdk"], manifest["version_code"]), (25, 36, 2))
            self.assertEqual(manifest["permissions"], ["android.permission.VIBRATE"])
        self.assertEqual(bundle["launcher_activities"], [".Launcher"])

    def test_unsafe_package_blocks_before_any_external_tool(self):
        with tempfile.TemporaryDirectory() as temp:
            artifact = Path(temp) / "broken.apk"
            with ZipFile(artifact, "w") as archive:
                archive.writestr("AndroidManifest.xml", b"fixture")
                archive.writestr("assets/../outside.txt", b"fixture")
            with patch("qa.android_artifact.run") as run:
                result = inspect_artifact(artifact)
            self.assertEqual(result["status"], "FAIL")
            self.assertIn("Unsafe", result["checks"]["archive"]["detail"])
            run.assert_not_called()

    def test_unity_qa_assembly_in_metadata_is_detected(self):
        with io.BytesIO() as apk:
            with ZipFile(apk, "w") as archive:
                archive.writestr("AndroidManifest.xml", b"test fixture")
                archive.writestr("assets/bin/Data/ScriptingAssemblies.json", '{"names":["UnityEngine.CoreModule.dll","LTA.UniversalQA.Runtime.dll"]}')
            apk.seek(0)
            with ZipFile(apk) as archive:
                checks = {}
                read_archive(archive, False, checks)
        self.assertEqual(checks["unity_test_assembly_exclusion"]["status"], "FAIL")
        self.assertEqual(checks["unity_test_assembly_exclusion"]["detail"]["qa_assemblies"], ["LTA.UniversalQA.Runtime.dll"])

    def test_unsigned_aab_fails_even_if_jarsigner_exits_zero(self):
        signature_output = ""

        def run(*args):
            if "manifest" in args:
                return process(args, AAB_MANIFEST)
            if "config" in args:
                return process(args, 'alignment: PAGE_ALIGNMENT_16K\n')
            if "-verify" in args:
                return process(args, signature_output)
            return process(args)

        with tempfile.TemporaryDirectory() as temp:
            artifact = Path(temp) / "fixture.aab"
            with ZipFile(artifact, "w") as archive:
                archive.writestr("base/manifest/AndroidManifest.xml", b"fixture")
                archive.writestr("BundleConfig.pb", b"fixture")
                archive.writestr("base/lib/arm64-v8a/libexample.so", elf64())
            for signature_output in ("jar is unsigned.\n", "jar verified.\nThis jar contains unsigned entries.\n"):
                with self.subTest(signature_output=signature_output), patch("qa.android_artifact.AndroidTools") as tools, \
                        patch("qa.android_artifact.run", side_effect=run):
                    tools.return_value.java_tool.side_effect = lambda name: name
                    tools.return_value.bundletool = Path(temp) / "bundletool.jar"
                    result = inspect_artifact(artifact, min_target_sdk=36)
                    self.assertEqual(result["status"], "FAIL")
                    self.assertEqual(result["checks"]["signature"]["status"], "FAIL")
                    self.assertEqual(result["checks"]["bundle_16k_request"]["status"], "PASS")


class AndroidSmokeTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.apk = self.root / "fixture.apk"
        self.apk.write_bytes(b"test app bytes")
        self.serial = "emulator-5554"
        self.selector = ("-s", self.serial)
        self.digest = file_sha256(self.apk)
        self.calls = []
        self.device_state = "device"
        self.preinstalled = False
        self.crash = False
        self.page_size = "4096"
        self.resumed_pid = "1234"
        self.foreground = True
        self.reopened = False
        self.installed_code = 0
        self.recycle_after_install = False
        self.candidate = self.root / "candidate.apk"
        self.candidate.write_bytes(b"updated test app bytes")
        self.candidate_digest = file_sha256(self.candidate)
        self.upgrade_mode = False
        self.candidate_token = "b" * 32
        self.inspection = {"status": "PASS", "checks": {}, "build": None, "artifact_sha256": self.digest,
                           "manifest": {"launcher_activities": [".Launcher"], "min_sdk": 25, "version_code": 1},
                           "signer_certificate_sha256": ["a" * 64],
                           "libraries": [{"abi": "arm64-v8a"}]}
        self.candidate_inspection = {**self.inspection, "artifact_sha256": self.candidate_digest,
                                     "manifest": {**self.inspection["manifest"], "version_code": 2}}

    def fake_adb(self, *args, **kwargs):
        self.calls.append(args)
        command = args[3:]
        if args[1:] == ("devices", "-l"):
            if self.recycle_after_install and self.installed_code:
                return process(args, "List of devices attached\nemulator-5576\tdevice transport_id:4\n")
            return process(args, f"List of devices attached\n{self.serial}\t{self.device_state} model:Test transport_id:4\n")
        self.assertEqual(args[1:3], self.selector)
        if command[:2] == ("shell", "getprop"):
            props = {"ro.product.model": "Test", "ro.build.version.release": "16", "ro.build.version.sdk": "36",
                     "ro.product.cpu.abilist": "arm64-v8a", "ro.build.fingerprint": "test/emulator/fixture",
                     "ro.kernel.qemu": "1", "ro.boot.qemu": ""}
            return process(args, props[command[-1]])
        if command == ("shell", "getconf", "PAGE_SIZE"):
            return process(args, self.page_size, exit_code=0 if self.page_size else 127)
        if command[:4] == ("shell", "pm", "list", "packages"):
            return process(args, "package:" + SANDBOX_APPLICATION_ID if self.preinstalled else "")
        if command == ("shell", "date", "+%s"):
            return process(args, "1800000000")
        if command[0] == "install":
            replacing = "-r" in command
            self.assertEqual(replacing, self.installed_code == 1)
            self.assertEqual(file_sha256(Path(command[-1])), self.candidate_digest if replacing else self.digest)
            self.installed_code = 2 if replacing else 1
            return process(args, "Success\n")
        if command[0] == "uninstall":
            self.assertEqual(command[-1], SANDBOX_APPLICATION_ID)
            return process(args, "Success\n")
        if command[:3] == ("shell", "am", "start"):
            if not self.foreground:
                self.foreground = True
                self.reopened = True
            return process(args, "Status: ok\n")
        if command == ("shell", "input", "keyevent", "KEYCODE_HOME"):
            self.foreground = False
            return process(args)
        if command[:2] == ("shell", "pidof"):
            return process(args, self.resumed_pid if self.reopened else "1234")
        if command[:3] == ("shell", "dumpsys", "activity"):
            app = SANDBOX_APPLICATION_ID if self.foreground else "com.android.launcher"
            return process(args, f"  topResumedActivity=ActivityRecord{{a1b2 u0 {app}/.Launcher}}\n")
        if command[:3] == ("shell", "dumpsys", "package"):
            return process(args, f"    versionCode={self.installed_code} minSdk=25 targetSdk=36\n")
        if command[:3] == ("logcat", "-b", "events"):
            text = f"1800000001.123 1000 1001 I am_anr: [{SANDBOX_APPLICATION_ID}, reason]\n" if self.crash else ""
            return process(args, text)
        if command[0] == "logcat":
            if self.upgrade_mode:
                if self.installed_code == 1:
                    return process(args, f"I Unity   : LTA_SANDBOX_UPGRADE_SEEDED {'b' * 32}\n")
                return process(args, f"I Unity   : LTA_SANDBOX_UPGRADE_RETAINED {self.candidate_token}\n")
            return process(args, "Sandbox log line\n")
        self.fail(f"Unexpected ADB call: {args}")

    def execute(self, digest=None, **options):
        def inspect(path, *args, **kwargs):
            return self.candidate_inspection if path == self.candidate else self.inspection

        with patch("qa.android_smoke.AndroidTools") as tools, patch("qa.android_smoke.run", side_effect=self.fake_adb), \
                patch("qa.android_smoke.inspect_artifact", side_effect=inspect), patch("qa.android_smoke.time.sleep"), \
                patch("qa.android_smoke.screencap", return_value={"path": "screen.png", "sha256": "test-only"}):
            tools.return_value.sdk_tool.return_value = "adb"
            return smoke(self.apk, None, self.serial, digest or self.digest, self.root / "results", **options)

    def test_unauthorized_target_never_installs(self):
        self.device_state = "unauthorized"
        self.assertEqual(self.execute()["status"], "BLOCKED")
        self.assertEqual(self.calls, [("adb", "devices", "-l")])

    def test_preexisting_sandbox_install_is_preserved(self):
        self.preinstalled = True
        report = self.execute()
        self.assertEqual(report["status"], "BLOCKED")
        self.assertIn("preserved", report["reason"])
        self.assertNotIn("install", report["steps"])
        self.assertNotIn("uninstall_fixture", report["steps"])

    def test_different_apk_hash_is_rejected_without_adb(self):
        report = self.execute("f" * 64)
        self.assertEqual(report["status"], "BLOCKED")
        self.assertFalse(self.calls)

    def test_crash_after_launch_fails_and_cleans_up_only_owned_install(self):
        self.crash = True
        report = self.execute()
        self.assertEqual(report["status"], "FAIL")
        self.assertEqual(report["destination"]["kind"], "emulator")
        self.assertEqual(len(report["crash_or_anr_events"]), 1)
        self.assertEqual(self.calls[-1], ("adb", "-s", self.serial, "uninstall", SANDBOX_APPLICATION_ID))

    def test_verified_launch_keeps_hashes_and_cleans_up_owned_install(self):
        report = self.execute()
        self.assertEqual(report["status"], "PASS")
        self.assertEqual(report["artifact_sha256"], self.digest)
        self.assertEqual(report["destination"]["api"], 36)
        self.assertEqual(report["steps"]["uninstall_fixture"]["exit_code"], 0)
        log = report["files"][1]
        self.assertEqual(log["sha256"], file_sha256(self.root / "results" / log["path"]))

    def test_page_size_mismatch_blocks_before_install(self):
        report = self.execute(require_page_size=16384)
        self.assertEqual(report["status"], "BLOCKED")
        self.assertEqual(report["destination"]["page_size_bytes"], 4096)
        self.assertNotIn("install", report["steps"])
        self.assertNotIn("uninstall_fixture", report["steps"])

    def test_unavailable_page_size_blocks_when_required(self):
        self.page_size = ""
        report = self.execute(require_page_size=16384)
        self.assertEqual(report["status"], "BLOCKED")
        self.assertIsNone(report["destination"]["page_size_bytes"])
        self.assertNotIn("install", report["steps"])

    def test_unavailable_page_size_is_optional_for_normal_smoke(self):
        self.page_size = ""
        report = self.execute()
        self.assertEqual(report["status"], "PASS")
        self.assertIsNone(report["destination"]["page_size_bytes"])
        self.assertNotIn("home", report["steps"])

    def test_matching_page_size_and_background_resume(self):
        self.page_size = "16384"
        report = self.execute(require_page_size=16384, verify_resume=True)
        self.assertEqual(report["status"], "PASS")
        self.assertEqual(report["destination"]["page_size_bytes"], 16384)
        self.assertTrue(report["resume_lifecycle"]["background_confirmed"])
        self.assertTrue(report["resume_lifecycle"]["same_process"])
        self.assertGreater(report["resume_lifecycle"]["observation_seconds"], 0)
        self.assertIn(SANDBOX_APPLICATION_ID, report["resume_lifecycle"]["resumed_activity"])

    def test_process_restart_during_resume_fails_and_cleans_up(self):
        self.resumed_pid = "1235"
        report = self.execute(verify_resume=True)
        self.assertEqual(report["status"], "FAIL")
        self.assertFalse(report["resume_lifecycle"]["same_process"])
        self.assertIn("uninstall_fixture", report["steps"])

    def test_transport_id_is_used_for_app_commands(self):
        self.selector = ("-t", "4")
        report = self.execute(transport_id=4)
        self.assertEqual(report["status"], "PASS")
        self.assertEqual(report["adb_transport_id"], 4)
        self.assertEqual(self.calls[-1], ("adb", "-t", "4", "uninstall", SANDBOX_APPLICATION_ID))

    def test_replaced_transport_blocks_without_device_actions(self):
        report = self.execute(transport_id=9)
        self.assertEqual(report["status"], "BLOCKED")
        self.assertIn("transport changed", report["reason"])
        self.assertEqual(self.calls, [("adb", "devices", "-l")])

    def run_upgrade(self):
        self.selector = ("-t", "4")
        self.upgrade_mode = True
        upgrade = UpgradeApk(self.candidate, self.candidate_digest, self.root / "candidate-receipt.json")
        return self.execute(receipt=self.root / "baseline-receipt.json", transport_id=4, upgrade=upgrade)

    def test_upgrade_replaces_owned_baseline_and_compares_save_token(self):
        report = self.run_upgrade()
        self.assertEqual(report["status"], "PASS")
        self.assertEqual(report["upgrade"]["installed_baseline_version_code"], 1)
        self.assertEqual(report["upgrade"]["installed_candidate_version_code"], 2)
        self.assertTrue(report["upgrade"]["save_state"]["retained"])
        self.assertIn("-r", report["steps"]["upgrade_install"]["command"])
        self.assertEqual(sum(call[3:4] == ("uninstall",) for call in self.calls), 1)

    def test_equal_version_never_installs_either_apk(self):
        self.candidate_inspection["manifest"]["version_code"] = 1
        report = self.run_upgrade()
        self.assertIn("must exceed", report["reason"])
        self.assertEqual(report["status"], "BLOCKED")
        self.assertEqual(self.calls, [])

    def test_other_signer_never_installs_either_apk(self):
        self.candidate_inspection["signer_certificate_sha256"] = ["b" * 64]
        report = self.run_upgrade()
        self.assertIn("signer certificates", report["reason"])
        self.assertEqual(report["status"], "BLOCKED")
        self.assertEqual(self.calls, [])

    def test_changed_save_token_fails_after_update_and_cleans_up(self):
        self.candidate_token = "c" * 32
        report = self.run_upgrade()
        self.assertEqual(report["status"], "FAIL")
        self.assertFalse(report["upgrade"]["save_state"]["retained"])
        self.assertIn("uninstall_fixture", report["steps"])

    def test_recycled_transport_after_install_skips_update_and_uninstall(self):
        self.recycle_after_install = True
        report = self.run_upgrade()
        self.assertEqual(report["status"], "BLOCKED")
        self.assertIn("transport changed", report["reason"])
        self.assertIn("install", report["steps"])
        self.assertNotIn("upgrade_install", report["steps"])
        self.assertNotIn("uninstall_fixture", report["steps"])

    def test_discovery_and_crash_scope_are_not_mistaken_for_device_success(self):
        self.assertEqual(adb_destinations("List of devices attached\n\n"), [])
        self.assertEqual(adb_destinations("physical-1\toffline\n")[0]["state"], "offline")
        log = (f"99.0 1 2 I am_crash: [{SANDBOX_APPLICATION_ID}]\n"
               f"101.0 1 2 I am_anr: [{SANDBOX_APPLICATION_ID}.other]\n"
               f"102.0 1 2 I am_anr: [{SANDBOX_APPLICATION_ID}:service]\n")
        self.assertEqual(len(app_crash_events(log, 100)), 1)


class ManagedEmulatorTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.apk = self.root / "fixture.apk"
        self.apk.write_bytes(b"test app bytes")
        self.emulator = self.root / "emulator"
        self.emulator.touch()
        self.image = self.root / "image"
        self.image.mkdir()
        (self.image / "system.img").touch()
        (self.image / "source.properties").write_text(
            "AndroidVersion.ApiLevel=35\nSystemImage.Abi=x86_64\nSystemImage.TagId=google_apis,page_size_16kb\n",
            encoding="utf-8")
        self.devices = ""
        self.occupied = False
        self.immersive_confirmation = "confirmed"

    def fake_adb(self, *args, **kwargs):
        if args[1:] == ("devices", "-l"):
            return process(args, "List of devices attached\n" + self.devices)
        if args[1:5] == ("-t", "7", "shell", "settings"):
            self.assertEqual(args[6:8], ("secure", "immersive_mode_confirmations"))
            return process(args, self.immersive_confirmation + "\n" if args[5] == "get" else "")
        self.assertEqual(args[1:], ("-t", "7", "shell", "getprop", "ro.build.version.sdk"))
        return process(args, "35\n")

    def execute(self, boot_error=None, digest=None):
        with patch("qa.android_emulator.AndroidTools") as tools, patch("qa.android_emulator.run", side_effect=self.fake_adb), \
                patch("qa.android_emulator.port_open", return_value=self.occupied), patch("qa.android_emulator.subprocess.Popen") as launcher, \
                patch("qa.android_emulator.wait_for_boot", return_value=7, side_effect=boot_error), \
                patch("qa.android_emulator.stop_emulator", return_value={"stopped": True}) as cleanup, \
                patch("qa.android_emulator.smoke", return_value={"status": "PASS"}) as sandbox:
            tools.return_value.sdk = self.root
            tools.return_value.sdk_tool.return_value = "adb"
            launcher.return_value.pid = 101
            report = emulator_smoke(self.apk, self.root, self.image, 5554, digest or file_sha256(self.apk),
                                    self.root / "results", emulator=self.emulator, require_page_size=16384)
        return report, launcher, cleanup, sandbox

    def test_occupied_serial_blocks_even_if_offline(self):
        self.devices = "emulator-5554\toffline transport_id:7\n"
        report, launcher, cleanup, sandbox = self.execute()
        self.assertEqual(report["status"], "BLOCKED")
        launcher.assert_not_called()
        cleanup.assert_not_called()
        sandbox.assert_not_called()

    def test_used_port_without_registered_device_is_preserved(self):
        self.occupied = True
        report, launcher, cleanup, sandbox = self.execute()
        self.assertIn("already in use", report["reason"])
        launcher.assert_not_called()
        cleanup.assert_not_called()
        sandbox.assert_not_called()

    def test_wrong_hash_does_not_start_emulator(self):
        report, launcher, cleanup, sandbox = self.execute(digest="a" * 64)
        self.assertEqual(report["status"], "BLOCKED")
        launcher.assert_not_called()
        cleanup.assert_not_called()
        sandbox.assert_not_called()

    def test_booted_emulator_runs_smoke_on_attested_transport_and_cleans_up(self):
        report, launcher, cleanup, sandbox = self.execute()
        self.assertEqual(report["status"], "PASS")
        self.assertTrue(report["temporary_avd_removed"])
        self.assertEqual(sandbox.call_args.kwargs["transport_id"], 7)
        self.assertEqual(sandbox.call_args.kwargs["require_page_size"], 16384)
        self.assertEqual(sandbox.call_args.args[2], "emulator-5554")
        child_environment = launcher.call_args.kwargs["env"]
        self.assertFalse(Path(child_environment["ANDROID_AVD_HOME"]).exists())
        cleanup.assert_called_once()

    def test_boot_error_preserves_evidence_and_cleans_up(self):
        report, launcher, cleanup, sandbox = self.execute(boot_error=SmokeStop("BLOCKED", "boot timeout"))
        self.assertEqual(report["status"], "BLOCKED")
        self.assertEqual(report["reason"], "boot timeout")
        self.assertTrue(report["temporary_avd_removed"])
        self.assertEqual(len(report["files"]), 2)
        launcher.assert_called_once()
        cleanup.assert_called_once()
        sandbox.assert_not_called()

    def test_fullscreen_tutorial_setup_failure_skips_smoke_and_cleans_up(self):
        self.immersive_confirmation = "null"
        report, launcher, cleanup, sandbox = self.execute()
        self.assertEqual(report["status"], "BLOCKED")
        self.assertIn("fullscreen tutorial", report["reason"])
        self.assertTrue(report["temporary_avd_removed"])
        launcher.assert_called_once()
        cleanup.assert_called_once()
        sandbox.assert_not_called()

    def test_foreign_console_is_never_treated_as_owned(self):
        serial = "emulator-5554"
        launcher = Mock(pid=101)
        launcher.poll.return_value = None
        with patch("qa.android_emulator.run", return_value=process(("adb", "devices", "-l"), f"{serial}\tdevice transport_id:7\n")), \
                patch("qa.android_emulator.emulator_name", return_value=("another-avd", {})):
            with self.assertRaisesRegex(SmokeStop, "another AVD"):
                wait_for_boot(launcher, "adb", serial, "owned-avd", {}, 30, {})
        launcher.poll.return_value = 0
        with patch("qa.android_emulator.port_open", return_value=True), \
                patch("qa.android_emulator.emulator_name", return_value=("another-avd", {})), patch("qa.android_emulator.run") as adb:
            report = stop_emulator(launcher, "adb", serial, "owned-avd", {}, 5554)
        adb.assert_not_called()
        self.assertTrue(report["stopped"])

    def test_console_name_ignores_blank_lines_between_records(self):
        reply = process(("adb",), "LTAQA_fixture\n\nOK\n\n")
        with patch("qa.android_emulator.run", return_value=reply):
            self.assertEqual(emulator_name("adb", "emulator-5554", {})[0], "LTAQA_fixture")

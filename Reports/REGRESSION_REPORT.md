# Regression results

The final Windows Sandbox run used Unity 6000.3.21f1 on an isolated source snapshot. Unity NUnit output and JUnit export are retained. The corrected run includes both prefab candidate tests, one successful candidate and one forced validation rollback. The runner rejects an invalid meta GUID before Unity can silently omit a test asset.

| Lane | Result |
|---|---:|
| Python unittest | 70/70 passed |
| Unity EditMode | 33/33 passed |
| Unity headless PlayMode | 11/11 passed |
| Unity D3D11 PlayMode | 13/13 passed |

The D3D11 run captures five approved layout comparisons and verifies an intentional visual regression. The local CI entry point produced JUnit XML. A missing Editor returned exit code 2. The release check accepted the current framework run and rejected an older snapshot for production readiness. [Final regression](../out/phase22/delivery-regression/report.json) · [JUnit XML](../out/phase22/delivery-regression/junit.xml) · [Stale report control](../out/phase22/delivery-stale/readiness.json)

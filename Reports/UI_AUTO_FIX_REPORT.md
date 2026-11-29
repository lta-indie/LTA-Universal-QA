# UI repair candidate validation

**Preview UI repair** proposes a change to an invalid root Canvas Scaler reference resolution. The user supplies the new resolution and approves a new prefab path. The proposal records the property change and original SHA-256. The transaction backs up the prefab and metadata, verifies the imported candidate and runs the Inspector and viewport scanner. It removes the candidate if validation fails. The source prefab remains byte-identical.

The candidate status is `CANDIDATE_FOR_REVIEW`. It needs render validation for the actual game screen before adoption. Before/after screenshot checks tied to each candidate, bulk repair, additional fix rules and application to existing assets are open. The repaired candidate and rollback control passed on temporary Sandbox prefabs. [NUnit evidence](../out/phase22/delivery-regression/editmode/results.xml) · [Repair implementation](../Package/Editor/PrefabUiRepair.cs)

# Visual QA

`IQaScreenScenario` declares navigation, readiness and capture. The Sandbox adapter navigates the existing viewport fixture. Before comparing PNGs, it checks the expected viewport and verifies that the actual render includes the green control. The Editor scanner additionally recognizes Canvas Scalers, scroll views and UI Toolkit documents. Viewport allowlists scope intentional overlap to a pair of sibling-index paths under the selected Canvas.

The D3D11 regression compares portrait, landscape, square, dual-hinge and ultrawide fixtures with reviewed baselines. The intentional color change remains the negative control. Full runtime UI Toolkit inspection, annotated capture, OCR, localization and game-defined screen traversal are open. [Unity graphics results](../out/phase20/verified-check/playmode-d3d11/results.xml)

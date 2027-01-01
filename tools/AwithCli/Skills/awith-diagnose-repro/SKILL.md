---
name: awith-diagnose-repro
description: Diagnose a reported build, test, engine, or gameplay failure.
---

# Reproducible Failure Diagnosis

Reproduce at the affected entry point using the smallest repeatable input. Prefer a targeted project build, filtered test, or real Unity case. For a visual failure, inspect the captured image and assertion report.

Locate the first failing boundary. Fix it and rerun the same reproducer. Add a regression case when existing checks miss the symptom. Report the command, outcome and any reproduction limit.

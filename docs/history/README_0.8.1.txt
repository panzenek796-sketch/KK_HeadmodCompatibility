0.8.1 diagnostic build (source only, not compiled or tested in Unity).
Build.bat and replace previous DLL, do not keep duplicate versions.
Existing config remains valid. First test with ApplyExperimental=true and IgnoreKKPEForTest=false. Look for blocked, request, immediate, readback lines.
Then optionally set IgnoreKKPEForTest=true and restart. This may conflict with KKPE; test on a copy only.
Pause Timeline. Ctrl+F9 toggles probe, Ctrl+F10 cycles 0,25,50,75,100. Probe bypasses ownership and mouth caps intentionally, applies to all recognized eligible faces; use a single character and stop probe with Ctrl+F9. Restore is conditional on current weight matching last write. Readback detects some overwrites, not all intra-frame writes. No guarantee that M_is represents lip width. No new mappings.

# SPACE CLEANER Art Delivery V1
This is an isolated **asset delivery** branch, not a gameplay change or release. Do not merge the branch into main or the development PR. The 85,257,752-byte original archive is stored as 116 binary Git blobs because the upload API cannot transfer one archive of this size. Restore it byte-for-byte and verify SHA-256 before using it.

From an existing local clone without switching branches:

```powershell
git fetch origin refs/heads/art-delivery-v1:refs/remotes/origin/art-delivery-v1
python -c "import pathlib,subprocess,tempfile; p=pathlib.Path(tempfile.gettempdir())/'sc_restore_art_pack.py'; p.write_bytes(subprocess.check_output(['git','cat-file','blob','origin/art-delivery-v1:art-delivery/v1/restore_art_pack.py'])); print(p)"
python "$env:TEMP\sc_restore_art_pack.py" --repo .
```

Linux/macOS: replace the last line with `python3 /tmp/sc_restore_art_pack.py --repo .` (use the path printed by the previous command). Python 3 standard library only. The script verifies all parts, total size, SHA-256 and ZIP CRC; it refuses to overwrite a mismatching existing ZIP. It prints the restored location. If Python is named `py` on Windows use `py -3` instead.

Expected ZIP filename: SPACE_CLEANER_ART_DELIVERY_V1.zip
Bytes: 85257752
SHA-256: f2f76c6c8482a979183ed7226323b41f33e65f8dfb33efc1ecc6b8f80b78e700

Extract to a temporary directory outside the Unity repo. Read START_HERE.md, CLAUDE_CODE_IMPORT.md, Docs/ART_BIBLE.md and the real repo register reconciliation CSV in that ZIP. This is a package with procedural candidate models and approved concept directions, **not** a tested Unity release. Blender imports passed, Unity tests have not been run. No game publication or automatic merge is authorized.

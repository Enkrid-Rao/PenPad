# -*- coding: utf-8 -*-
"""Print the Gaomon M7 Xournal++ / pen key mapping without modifying anything."""
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

PATH = os.path.join(os.environ["APPDATA"], "GAOMON", "data", "EKeySetting.dt")
DEVICE = "GM001_T220"

raw = open(PATH, "rb").read()
data = json.loads(raw.decode("utf-8-sig").rstrip("\x00"))
dev = data[DEVICE]
print("EnableHKey=", dev.get("EnableHKey"), "EnableSKey=", dev.get("EnableSKey"))
for app in dev.get("Apps") or []:
    if str(app.get("AppPath", "")).lower().endswith("xournalpp.exe"):
        print("APP:", app["AppPath"])
        for i in range(13):
            k = app["HKeys"].get("key%d" % i)
            if not k:
                continue
            print("H key%-2d mask=%-2s vk=%-3s name=%-12s func=%s mouse=%s" % (
                i, k.get("CombKeyMask"), (k.get("Keys") or [None])[0], k.get("CustomName"),
                k.get("EKFunc"), k.get("MouseKeyFun")))
print("PenKeys:")
for name in ("key1", "key2"):
    k = dev["PenKeys"][name]
    print("  %s mask=%-2s vk=%-3s name=%-8s func=%s mouse=%s" % (
        name, k.get("CombKeyMask"), (k.get("Keys") or [None])[0], k.get("CustomName"),
        k.get("EKFunc"), k.get("MouseKeyFun")))

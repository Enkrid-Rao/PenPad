# -*- coding: utf-8 -*-
"""Apply the PenPad keymap to the Gaomon M7 driver profile.

Run ONLY after GaomonTablet.exe / TabletDriver.exe / TabletServer.exe are stopped.
Backs up EKeySetting.dt next to itself before writing.
"""
import json
import os
import shutil
import sys
import time

PATH = os.path.join(os.environ["APPDATA"], "GAOMON", "data", "EKeySetting.dt")
DEVICE = "GM001_T220"

# key index -> (label, VK)
HKEYS = {
    0:  ("笔盘",        0x7B),  # F12
    1:  ("橡皮",        0x7C),  # F13
    2:  ("手型",        0x7D),  # F14
    3:  ("圈选",        0x7E),  # F15
    4:  ("笔刷 +",      0x7F),  # F16
    5:  ("上一支笔",    0x80),  # F17
    6:  ("橡皮/确认",   0x81),  # F18
    7:  ("下一支笔",    0x82),  # F19
    8:  ("笔刷 −",      0x83),  # F20
    9:  ("撤销",        0x84),  # F21
    10: ("重做",        0x85),  # F22
    11: ("上一页",      0x86),  # F23
    12: ("下一页",      0x87),  # F24
}

PENKEYS = {
    "key1": ("手型", 0x72),  # F3
    "key2": ("笔盘", 0x73),  # F4
}


def set_key(obj, label, vk):
    obj["CombKeyMask"] = 0
    obj["EKFunc"] = 1
    obj["Keys"] = [vk]
    if "KeyValue" in obj:
        obj["KeyValue"] = vk
    obj["MouseKeyFun"] = 0
    obj["Multimedia"] = 0
    obj["SwitchFun"] = 0
    obj["CustomName"] = label
    for field in ("AppPath", "PluginAppPath", "PluginCmd"):
        if field in obj:
            obj[field] = ""
    if "ModifyKeyForMouse" in obj:
        obj["ModifyKeyForMouse"] = 0
    if "mekIndex" in obj:
        obj["mekIndex"] = 0


def main():
    raw = open(PATH, "rb").read()
    text = raw.decode("utf-8-sig").rstrip("\x00")
    data = json.loads(text)

    dev = data[DEVICE]
    apps = dev.get("Apps") or []
    app = next((a for a in apps if str(a.get("AppPath", "")).lower().endswith("xournalpp.exe")), None)
    if app is None:
        raise SystemExit("找不到 xournalpp 应用配置")

    for idx, (label, vk) in HKEYS.items():
        key = app["HKeys"]["key%d" % idx]
        set_key(key, label, vk)

    # 设备级 + Xournal++ 应用级都写一份；OneNote 的 PenKeys 保持原样。
    for name, (label, vk) in PENKEYS.items():
        set_key(dev["PenKeys"][name], label, vk)
        if "PenKeys" in app and name in app["PenKeys"]:
            set_key(app["PenKeys"][name], label, vk)

    # 软键带在绘图区顶部，误触 Win+L/Win+E/Win+Tab 的代价太高，默认关闭。
    dev["EnableSKey"] = False

    backup = PATH + ".bak-" + time.strftime("%Y%m%d-%H%M%S")
    shutil.copy2(PATH, backup)
    print("backup:", backup)

    out = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    with open(PATH, "wb") as f:
        f.write(out.encode("utf-8"))
        f.write(b"\x00")
    print("written:", PATH, len(out) + 1, "bytes")


if __name__ == "__main__":
    main()

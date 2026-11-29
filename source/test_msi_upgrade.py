"""Install and upgrade Report Interview on a disposable Windows test runner."""

import ctypes
from ctypes import wintypes
import os
from pathlib import Path
import subprocess
import sys
import time
import winreg

import msilib

ROOT = Path(__file__).resolve().parent.parent
VERSION = (ROOT / "VERSION").read_text(encoding="utf-8").strip()
OLD = Path(sys.argv[1]).resolve()
NEW = ROOT / "dist" / ("ReportInterview-" + VERSION + "-x64.msi")
LOGS = Path(sys.argv[2]).resolve()
APP_HOME = Path(os.environ["LOCALAPPDATA"]) / "Programs" / "ReportInterview"
DRAFTS = Path(os.environ["LOCALAPPDATA"]) / "ReportInterview" / "Drafts"
MSIEXEC = Path(os.environ["SystemRoot"]) / "System32" / "msiexec.exe"

msi = ctypes.WinDLL("msi")
msi.MsiQueryProductStateW.argtypes = [wintypes.LPCWSTR]
msi.MsiOpenPackageExW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, ctypes.POINTER(wintypes.UINT)]
msi.MsiDoActionW.argtypes = [wintypes.UINT, wintypes.LPCWSTR]
msi.MsiEnableLogW.argtypes = [wintypes.DWORD, wintypes.LPCWSTR, wintypes.DWORD]


def product_code(package):
    database = msilib.OpenDatabase(str(package), msilib.MSIDBOPEN_READONLY)
    view = database.OpenView("SELECT `Value` FROM `Property` WHERE `Property`='ProductCode'")
    view.Execute(None)
    try:
        return view.Fetch().GetString(1)
    finally:
        view.Close()


def run_installer(mode, argument, log):
    log_path = LOGS / (log + ".log")
    result = subprocess.run([str(MSIEXEC), mode, str(argument), "/qn", "/norestart", "/l*v", str(log_path)],
                            timeout=90)
    if result.returncode != 0:
        print(log_path.read_text(encoding="utf-16", errors="replace")[-15000:])
        raise RuntimeError(f"Windows Installer returned {result.returncode} during {log}")


def installed_version():
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\ReportInterview\Desktop") as key:
        return winreg.QueryValueEx(key, "Version")[0]


def processes():
    command = "Get-Process -Name ReportInterview -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }"
    result = subprocess.run(["powershell.exe", "-NoProfile", "-Command", command], capture_output=True,
                            text=True, timeout=15)
    return {int(line) for line in result.stdout.splitlines() if line.strip().isdigit()}


def test_launch_action():
    # Invoke the same installed-file custom action used by the Finish button. This
    # tests process creation without needing to click dialogs on the hosted runner.
    msi.MsiSetInternalUI(2, None)
    log = LOGS / "launch-action.log"
    assert msi.MsiEnableLogW(0x1FFF, str(log), 0) == 0
    session = wintypes.UINT()
    try:
        assert msi.MsiOpenPackageExW(str(NEW), 0, ctypes.byref(session)) == 0
        for action in ("CostInitialize", "FileCost", "CostFinalize", "LaunchReportInterview"):
            code = msi.MsiDoActionW(session, action)
            if code:
                raise RuntimeError(f"{action} failed with Windows Installer code {code}")
    finally:
        if session.value:
            msi.MsiCloseHandle(session)
        msi.MsiEnableLogW(0, None, 0)
        if log.exists():
            print(log.read_text(encoding="utf-16" if log.read_bytes().startswith(b"\xff\xfe") else "utf-8",
                            errors="replace")[-3000:])
    deadline = time.monotonic() + 15
    while time.monotonic() < deadline:
        if processes():
            return
        time.sleep(0.25)
    raise AssertionError("Finish custom action did not start Report Interview")


old_code, new_code = product_code(OLD), product_code(NEW)
assert old_code != new_code
assert all(msi.MsiQueryProductStateW(code) == -1 for code in (old_code, new_code))
assert not APP_HOME.exists() and not processes(), "Use a clean, disposable Windows runner"

LOGS.mkdir(parents=True, exist_ok=True)
DRAFTS.mkdir(parents=True, exist_ok=True)
draft = DRAFTS / "msi-upgrade-test.txt"
with draft.open("xb") as sentinel:
    sentinel.write(b"Synthetic saved draft sentinel")
try:
    run_installer("/i", OLD, "install-previous")
    assert msi.MsiQueryProductStateW(old_code) == 5
    assert installed_version() != VERSION
    run_installer("/i", NEW, "upgrade")
    assert msi.MsiQueryProductStateW(old_code) == -1, "Old MSI registration was not removed"
    assert msi.MsiQueryProductStateW(new_code) == 5
    assert installed_version() == VERSION
    assert (APP_HOME / "ReportInterview.exe").read_bytes() == (ROOT / "app" / "ReportInterview.exe").read_bytes()
    assert draft.read_bytes() == b"Synthetic saved draft sentinel"
    assert not processes(), "Quiet setup unexpectedly launched the app"
    test_launch_action()
    print("PASS: Installed the previous release, upgraded it, preserved the saved draft, and launched the installed app.")
finally:
    try:
        for pid in processes():
            subprocess.run(["taskkill.exe", "/PID", str(pid), "/F"], timeout=15, check=True)
        for code in (new_code, old_code):
            if msi.MsiQueryProductStateW(code) == 5:
                run_installer("/x", code, "cleanup-" + code)
    finally:
        draft.unlink(missing_ok=True)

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
user32 = ctypes.WinDLL("user32")
user32.FindWindowW.argtypes = [wintypes.LPCWSTR, wintypes.LPCWSTR]
user32.FindWindowW.restype = wintypes.HWND
window_callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user32.EnumChildWindows.argtypes = [wintypes.HWND, window_callback, wintypes.LPARAM]
user32.SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
user32.GetDlgCtrlID.argtypes = [wintypes.HWND]
user32.GetParent.argtypes = [wintypes.HWND]
user32.GetParent.restype = wintypes.HWND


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


def wait_for_control(process, title, label):
    deadline = time.monotonic() + 45
    while time.monotonic() < deadline and process.poll() is None:
        dialog = user32.FindWindowW(None, title)
        if dialog:
            matching = []

            @window_callback
            def match(control, _):
                text = ctypes.create_unicode_buffer(256)
                user32.SendMessageW(control, 0x000D, len(text), ctypes.addressof(text))  # WM_GETTEXT
                if text.value.replace("&", "") == label:
                    matching.append(control)
                    return False
                return True

            user32.EnumChildWindows(dialog, match, 0)
            if matching:
                return matching[0]
        time.sleep(0.2)
    raise AssertionError(f"Installer control did not appear: {title} / {label}")


def click(control):
    # Notify the installer dialog that its button was clicked.
    assert user32.PostMessageW(user32.GetParent(control), 0x0111, user32.GetDlgCtrlID(control), control)


def upgrade_and_launch():
    log = LOGS / "upgrade.log"
    with subprocess.Popen([str(MSIEXEC), "/i", str(NEW), "/qf", "/norestart", "/l*v", str(log)]) as setup:
        try:
            click(wait_for_control(setup, "Install Report Interview", "Install"))
            checkbox = wait_for_control(setup, "Report Interview setup complete", "Start Report Interview")
            assert user32.SendMessageW(checkbox, 0x00F0, 0, 0) == 1  # BM_GETCHECK
            assert not processes(), "Report Interview launched before Finish"
            click(wait_for_control(setup, "Report Interview setup complete", "Finish"))
            assert setup.wait(timeout=30) == 0
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                if processes():
                    return
                time.sleep(0.25)
            raise AssertionError("Finish did not start Report Interview")
        except Exception:
            setup.terminate()
            if log.exists():
                print(log.read_text(encoding="utf-16", errors="replace")[-14000:])
            raise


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
    upgrade_and_launch()
    assert msi.MsiQueryProductStateW(old_code) == -1, "Old MSI registration was not removed"
    assert msi.MsiQueryProductStateW(new_code) == 5
    assert installed_version() == VERSION
    assert (APP_HOME / "ReportInterview.exe").read_bytes() == (ROOT / "app" / "ReportInterview.exe").read_bytes()
    assert draft.read_bytes() == b"Synthetic saved draft sentinel"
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

# Desktop build validation

Verified November 9, 2026.

- Built an x64 native Windows Forms interface and a Go command-line report engine. The desktop engine source contains no HTTP listener, browser assets or web-server implementation.
- All Go tests passed: Word package preservation, export validation, finding links, local command protocol, save/resume, revision conflict detection and safe import of existing-format drafts.
- Native control tests passed: required-section checks, finding/evidence entry, verification reset after edits, recommendation links, Unicode text, save/resume, Word export and draft import without changing the original draft.
- Native review and findings screens were captured and visually inspected. Tests used only clearly synthetic report content in separate scratch folders.
- Built the MSI with an embedded cabinet, per-user install location, HKCU installation marker, Start menu shortcut, standard file/registry/shortcut removal actions and repair/maintenance dialogs. Draft storage is outside the installer-managed application directory.
- Verified MSI table relationships and dialog/control references. Extracted the actual embedded cabinet and confirmed every packaged file matches the built application byte-for-byte.
- Windows Installer's in-process AppSearch and LaunchConditions actions passed for the actual package, including OS and .NET detection.
- Ran the native control tests again using the actual MSI-extracted executable and engine. All passed.

## 3.0.0-beta.1 Windows checks

The Windows build tests the numbered workflow, saving and exporting a draft with a resized cover image, and repairs to PDF table header scopes. The installer test installs the previous public beta, runs the new MSI, verifies that the previous registration is removed and a saved draft file is preserved, and checks that **Finish** starts the installed app.

## Verification limits

The installer is unsigned. Windows/organization installation policy can affect whether it can be installed. It requires 64-bit Windows 10/11 and .NET Framework 4.8 or later; the MSI checks these prerequisites.

Visual Word pagination and screen-reader behavior remain unverified. Template-package preservation tests pass, but the actual report and final public PDF still require Word and accessibility review. The optional cover image is set in Report Interview. Body images, tables, and nested headings are added in Word after export.

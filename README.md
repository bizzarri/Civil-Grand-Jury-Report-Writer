# Civil Grand Jury Report Writer

A local Windows application that guides an author through a civil grand jury report using a revised accessible CGJA Word template. It checks for missing required sections, keeps findings linked to recommendations, saves resumable drafts, and exports a `.docx` using the template’s styles.

**No AI, browser, web server, telemetry or cloud processing is used at runtime.** The application never supplies missing report facts. Its checks test completeness and author verification flags; they do not establish factual truth or legal sufficiency.

![Native Windows review screen with clearly synthetic test content](docs/native-review.png)

## Install or build

Requirements: **64-bit Windows 10 or Windows 11, with .NET Framework 4.8 or later**. Users do not need Go or Python installed.

Download **v3.0.0-beta.1** from [GitHub Releases](https://github.com/bizzarri/Civil-Grand-Jury-Report-Writer/releases/tag/v3.0.0-beta.1). The beta packages are unsigned. Compare their SHA-256 hashes with `SHA256SUMS.txt`.

- **Installer:** Run `ReportInterview-3.0.0-beta.1-x64.msi` and click **Finish** to open Report Interview.
- **Portable:** Extract `ReportInterview-3.0.0-beta.1-portable-x64.zip` to its own folder and run `ReportInterview.exe`. Keep the companion files together.

See the [release notes](RELEASE_NOTES.md) for the tested PDF review workflow.

The MSI installs for the current account and replaces earlier Report Interview MSI installations for that account. Close Report Interview before upgrading. Leave **Start Report Interview** checked and click **Finish** to open the app, or clear it to start the app later from the Start menu. Reopen the same MSI to repair or uninstall. Uninstalling retains drafts and exported reports. Application files are installed at `%LOCALAPPDATA%\Programs\ReportInterview`; drafts are stored separately.

## Report workflow

Use the numbered buttons along the top of Report Interview. **Help → About** explains each step.

1. **Write report** opens the choices to start, resume or import a draft.
2. **Export Word** saves the report as a Word document. Finish editing and check accessibility in Word.
3. **Review PDF** opens the finished Word document and produces a review copy.
4. **Publication PDF** produces a clean PDF from the approved Word document. Recheck that PDF before publishing.

## Write a report

1. Choose **1. Write report → New report** or **Report Logic Matrix** to start with facts and sources. Link facts to findings and findings to recommendations in the matrix. When ready, select **Open report** and enter the report details.
2. Follow the sections in the left navigation. Each section includes its original template guidance. Optional empty sections are omitted from export.
3. Enter findings with evidence references, then explicitly verify them. Editing a finding or its evidence resets its verification checkbox. Evidence notes stay in the draft and are not published.
4. Enter recommendations with responsible entities, actions and timing; link them to supporting findings. A finding cannot be removed while recommendations reference it.
5. Open **Review and export**. Missing required entries are listed; double-click one to return to its section. Export becomes available when the required information is complete.

Work autosaves after a short pause and before section changes. Ctrl+S saves explicitly; Ctrl+O opens a saved draft; Ctrl+N starts a report; Ctrl+E exports Word. Revision checks protect against silently overwriting a draft changed on disk.

Use **Report Logic Matrix** in the top toolbar to return at any time. You can append selected verified fact statements to Discussion. Source references remain in the matrix. Changes to supporting facts flag their findings for review. Use **File → Export confidential draft** to mark a working Word copy, including a report still in progress.

## Continue a draft from the browser version

Choose **File → Import existing draft**, then select the `.json` file from the old application's `data` folder. The import makes a new copy and preserves text, evidence notes, verification flags and finding/recommendation links. The original file is unchanged. A Word export is not a resumable draft; use its source JSON.

Desktop drafts live at `%LOCALAPPDATA%\ReportInterview\Drafts`. Use **File → Open drafts folder** to find and back them up. Files contain plaintext report content and evidence notes. Keep them on approved storage; do not attach actual reports, drafts, interview identities or confidential evidence to public issues or pull requests.

## Word export and accessibility

The engine embeds the exact revised accessible template used by this project. It preserves all untouched Word package parts byte-for-byte, retains the template’s named styles and separate automatic F/R numbering, and creates recommendation hyperlinks to finding bookmarks. The export updates the report body and document title metadata, and embeds the cover image if you choose one. Author instructions, unused placeholders, sample tables/images and empty optional sections are omitted.

In **Report details**, choose an optional PNG or JPEG cover image up to 40 MB and 64 megapixels. Report Interview resizes larger images locally to fit the draft, with up to 1,800 pixels on the longest side. Your original photo stays on disk. It appears centered above the report headings. Describe what it conveys in **Cover image alt text**, or mark it decorative if it adds no information. The image is saved with the local draft. Add nested discussion headings, tables, additional figures, attachments and automatic contents in Word after export. In Word, give informative figures alt text and designate the first row of a data table as its header row. Required/invited response wording, recipients, deadlines and manually entered F/R references need author review; legal requirements are not calculated automatically.

Run Word’s Accessibility Checker and arrange review of the exact final public PDF with the responsible court. Preserving source features does not establish accessibility conformance. See [template provenance](NOTICE.md) and [validation limits](docs/VALIDATION.md).

### Prepare the finished PDF for review

1. Finish editing the exported report in desktop Word, run Word’s Accessibility Checker, then save and close the finished `.docx`.
2. In Report Interview, choose **PDF → Prepare PDF for review**, select that Word file, and choose where to save the PDF. The PDF menu is available when no interview draft is open. You can also use the command in the **File** menu.
3. Open the saved PDF in **Acrobat Pro**. Run **Check for accessibility** and complete the manual checks. Then run **Print Production → Preflight → Verify compliance with PDF/UA-1 (syntax checks only)** in the **PDF Standards** library.
4. Fix any issues and recheck the saved PDF. For issues in the report itself, correct the Word file and prepare a fresh PDF.

The app uses desktop Microsoft Word to export a tagged PDF with heading bookmarks, carries over the document title, sets it to display in Acrobat, adds the PDF/UA-1 identifier, and fills missing link descriptions where it can identify the link. Both PDF commands preserve the figures, tables and tags Word exports. The app fills in missing row and column scope for clearly tagged simple tables and flags figures without descriptions and tables with header tagging that needs review. It lists the affected PDF pages when available. Correct issues in the Word report and prepare the PDF again. Preparation runs on the PC and requires desktop Word. The reviewer uses Acrobat Pro. This workflow requires neither Java nor veraPDF.

### Prepare the publication copy

When the edits are complete, choose **PDF → Prepare PDF for publication** and select the finished Word file. The writer makes a clean PDF by removing its **CONFIDENTIAL DRAFT** watermark from a temporary Word copy. It preserves the original Word draft and any Word edits. **Prepare PDF for review** keeps the watermark if the selected Word draft has it. Run the final accessibility and publication checks on the exact clean PDF.

## Build from source

Build dependencies: Go 1.22 or later, the Windows .NET Framework C# compiler, and **Python 3.11** with standard `msilib`. The build freezes the PDF helper and packages it with the app. A separate Python installation is unnecessary on the review PC. Python 3.13+ removed `msilib` and cannot run these packaging scripts.

```powershell
git clone https://github.com/bizzarri/Civil-Grand-Jury-Report-Writer.git
cd Civil-Grand-Jury-Report-Writer
.\source\build.ps1 -PythonExecutable 'C:\Path\To\Python311\python.exe'
```

Outputs are `app/ReportInterview.exe`, its companion engine/configuration/documentation files, and `dist/ReportInterview-<version>-x64.msi` with a SHA-256 file. `VERSION` supplies the application, assembly and installer versions. The build installs the pinned PDF helper dependencies from `source/pdf-build-requirements.txt`. No NuGet packages are required.

```powershell
# Engine tests
Push-Location .\source\engine
go test ./...
Pop-Location

# Native-control test with synthetic data only; use a fresh scratch folder
$qa = Join-Path $PWD 'work\native-test'
$p = Start-Process .\app\ReportInterview.exe -ArgumentList @('--self-test', ('"' + $qa + '"')) -Wait -PassThru
if ($p.ExitCode -ne 0) { throw 'Native test failed; inspect work\native-test\FAIL.txt' }

# Read-only MSI verification and actual cabinet/payload comparison
python .\source\verify_msi.py .\work\msi-test
```

The Windows workflow builds the application and installer, runs the engine/native tests, verifies the MSI payload, and uploads the installer, checksums, portable ZIP and validation artifacts. Changing `VERSION` to an alpha version on `main` requests an alpha prerelease after all build checks pass. Maintainers can also run the workflow explicitly with `publish_alpha` or `publish_beta`. Beta publication requires a matching GitHub draft release. The publishing job verifies package checksums and tags the exact tested commit. Existing release tags are never overwritten. Stable publication is not enabled. The Windows workflow also installs the previous release on a clean runner, upgrades it, checks draft retention, and verifies that **Finish** launches the installed app.

## Structure and contributions

- `source/Desktop.cs`: native C# Windows Forms interface and local engine client.
- `source/engine/`: Go draft store, template reader, validation and Word exporter. Commands use stdin/stdout; there is no network listener.
- `source/build.ps1`, `source/build_msi.py`: application and per-user MSI builds.
- `source/verify_msi.py`: package/database/payload verification without installation.
- `source/engine/template/revised.docx`: supplied authoring template; its hash binds drafts to this version.

See [contributing](CONTRIBUTING.md), [security and private data](SECURITY.md), and the [changelog](CHANGELOG.md). AI-assisted coding was used to develop the project; no AI is integrated into its operation. Optional AI conversation is deferred and would require a separate, explicit design and approval process.

Original application code is [MIT licensed](LICENSE). See [NOTICE.md](NOTICE.md) for the separately attributed template material; the project does not claim CGJA endorsement.

# Report Interview 3.0.0-beta.1

This Windows beta is for civil grand jury testing. Report Interview saves drafts locally and uses desktop Microsoft Word to prepare PDFs.

- The numbered toolbar follows the report workflow from **Write report** through **Publication PDF**. **Help → About** explains each step.
- Add an optional PNG or JPEG cover image in **Report details**. The app resizes larger images locally and lets you enter alt text or mark the image decorative.
- Edit the exported report in Word to add body images and tables. PDF preparation preserves Word’s tags, fills in missing row and column scope for simple tables with clear header tags, and flags figure or table tags that need review.
- The MSI replaces earlier MSI installations for the current Windows account and keeps saved drafts. The final **Start Report Interview** checkbox is selected by default.

## Try the workflow

1. Close Report Interview and run **ReportInterview-3.0.0-beta.1-x64.msi**. A portable ZIP is also available.
2. Start with a dummy report. Write and export it, then make edits in Word. Try a cover image, a body image, and a simple table with labeled headers.
3. Select the edited Word file to make the review PDF. After review, make the publication PDF from the approved Word file. Check the exact publication copy in Acrobat Pro and PAC before using it for publication.

The Windows packages are unsigned. The release includes SHA-256 checksums. PDF preparation requires desktop Microsoft Word.

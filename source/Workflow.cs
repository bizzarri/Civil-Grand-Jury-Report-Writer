using System;
using System.Drawing;
using System.Windows.Forms;

public sealed partial class ReportForm
{
    internal const string WriteReportCommand = "1. Write report…";
    internal const string ExportWordCommand = "2. Export Word…";
    internal const string ReviewPdfCommand = "3. Review PDF…";
    internal const string PublicationPdfCommand = "4. Publication PDF…";

    private Button exportWordButton;

    private void AddWorkflowButtons(FlowLayoutPanel toolbar)
    {
        var draftChoices = new ContextMenuStrip();
        draftChoices.Items.Add("&New report", null, delegate { Guard(NewDraft); });
        draftChoices.Items.Add("&Open saved draft…", null, delegate { Guard(OpenDraft); });
        draftChoices.Items.Add("&Import existing draft…", null, delegate { Guard(ImportDraft); });

        Button write = null;
        write = AddButton(toolbar, WriteReportCommand,
            delegate { draftChoices.Show(write, new Point(0, write.Height)); });
        write.AccessibleDescription = "Choose whether to start, resume, or import a report draft.";
        write.Disposed += delegate { draftChoices.Dispose(); };

        exportWordButton = AddButton(toolbar, ExportWordCommand, delegate { Guard(Export); });
        exportWordButton.AccessibleDescription = "Export your interview draft to a Word document.";
        AddButton(toolbar, ReviewPdfCommand, delegate { PreparePdf(false); }).AccessibleDescription =
            "Choose the finished Word document and generate a review PDF, keeping any draft watermark.";
        AddButton(toolbar, PublicationPdfCommand, delegate { PreparePdf(true); }).AccessibleDescription =
            "Choose the approved Word document and generate a publication PDF.";

        AddButton(toolbar, "Report Logic Matrix", delegate { Guard(OpenMatrixFromToolbar); });
    }

    private void ShowAbout()
    {
        using (Form dialog = CreateAboutDialog())
            dialog.ShowDialog(this);
    }

    internal Form CreateAboutDialog()
    {
        var dialog = new Form
        {
            Text = "About Report Interview",
            Font = Font,
            ClientSize = new Size(690, 545),
            MinimumSize = new Size(460, 360),
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Note(layout, "Report Interview " + Program.BuildVersion, true);
        layout.Controls.Add(new TextBox
        {
            AccessibleName = "Report Interview workflow and instructions",
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window,
            Text = String.Join("\r\n\r\n", new[]
            {
                "Report Interview runs locally and uses the revised accessible CGJA Word template.",
                WriteReportCommand + "\r\nStart a report or open a saved draft. A new report starts in the Logic Matrix, where you can organize facts and evidence. " +
                    "Choose Open report to fill in the sections on the left. In Report details, you can add a cover image with alt text or mark it decorative. Drafts save automatically.",
                ExportWordCommand + "\r\nComplete the required sections and export a Word file. In desktop Word, make final edits, " +
                    "add tables or images, and run Word’s Accessibility Checker. Give informative images alt text and mark table headers. Save and close the edited .docx.",
                ReviewPdfCommand + "\r\nChoose the edited .docx and save a review PDF. This keeps any Confidential Draft watermark. " +
                    "Run Acrobat Pro’s accessibility and PDF/UA-1 Preflight checks and check the PDF in PAC. Fix report content in Word, then make a fresh PDF.",
                PublicationPdfCommand + "\r\nOnce review is complete, select the approved .docx and generate the publication PDF. " +
                    "Report Interview removes its Confidential Draft watermark from the publication copy. Run the final accessibility checks on that exact PDF before publishing.",
                "Drafts are stored in " + engine.DataDir + ". Use File → Open drafts folder to find them."
            })
        }, 0, 1);
        var close = new Button { Text = "&Close", DialogResult = DialogResult.OK, Anchor = AnchorStyles.Right };
        SetupButton(close);
        layout.Controls.Add(close, 0, 2);
        dialog.Controls.Add(layout);
        dialog.CancelButton = close;
        return dialog;
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Report Interview")]
[assembly: AssemblyDescription("Local guided report authoring")]
[assembly: AssemblyCompany("Report Interview")]
[assembly: AssemblyProduct("Report Interview")]

public class Finding { public Finding(){factIds=new List<string>();} public List<string> factIds {get;set;} public bool noRecommendation {get;set;} public string id {get;set;} public string text {get;set;} public string evidence {get;set;} public bool verified {get;set;} }
public class Recommendation { public string id {get;set;} public string action {get;set;} public string owner {get;set;} public string due {get;set;} public List<string> findingIds {get;set;} }
public class CoverImage
{
 public string name { get; set; }
 public string data { get; set; }
 public string alt { get; set; }
 public bool decorative { get; set; }
}

public class Draft { public CoverImage coverImage { get; set; } public Draft(){facts=new List<Fact>();} public List<Fact> facts {get;set;}
 public string id {get;set;} public int revision {get;set;} public string templateHash {get;set;} public string title {get;set;} public string county {get;set;} public string term {get;set;} public string releaseDate {get;set;} public string updated {get;set;} public int current {get;set;}
 public Dictionary<string,string> answers {get;set;} public List<Finding> findings {get;set;} public List<Recommendation> recommendations {get;set;}
}
public class Section {public string id {get;set;} public string title {get;set;} public List<string> guidance {get;set;} public bool optional {get;set;} }
public class Template {public string hash {get;set;} public List<Section> sections {get;set;} public List<string> instructions {get;set;} }
public class Result {public bool ok {get;set;} public string error {get;set;} public Template template {get;set;} public Draft draft {get;set;} public List<Draft> drafts {get;set;} public string data {get;set;} }

public sealed class Engine {
 public readonly string DataDir;
 readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=16*1024*1024};
 public Engine(string dir){DataDir=Path.GetFullPath(dir);}
 public Result Call(string op,object body=null) {
  Dictionary<string,object> q=new Dictionary<string,object>{{"op",op},{"dir",DataDir}};
  if(body is Draft)q["draft"]=body;else if(body!=null)q[op=="import"?"content":"id"]=body;
  ProcessStartInfo start=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ReportEngine.exe"));
  start.UseShellExecute=false;start.CreateNoWindow=true;start.RedirectStandardInput=true;start.RedirectStandardOutput=true;start.RedirectStandardError=true;start.StandardOutputEncoding=Encoding.UTF8;
  using(Process p=Process.Start(start)) {
   // Write UTF-8 explicitly: redirected Console encodings differ between Windows versions.
   byte[] request=Encoding.UTF8.GetBytes(json.Serialize(q));p.StandardInput.BaseStream.Write(request,0,request.Length);p.StandardInput.Close();
   System.Threading.Tasks.Task<string> output=p.StandardOutput.ReadToEndAsync();System.Threading.Tasks.Task<string> error=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(20000)){p.Kill();throw new IOException("The local engine timed out. Your previous saved draft is unchanged.");}
   string text=output.Result;if(p.ExitCode!=0)throw new IOException("The local engine could not complete the operation. "+error.Result);
   Result result=json.Deserialize<Result>(text);if(result==null||!result.ok)throw new IOException(result==null?"The local engine returned an invalid response.":result.error);return result;
  }
 }
}

public sealed partial class ReportForm:Form {
 readonly Engine engine;readonly Template template;Draft draft;int step;bool rendering,dirty,changing;readonly bool testMode;
 readonly ListBox steps=new ListBox();readonly Panel editor=new Panel();readonly FlowLayoutPanel fields=new FlowLayoutPanel();readonly Label heading=new Label(),prompt=new Label(),progress=new Label();readonly ToolStripStatusLabel status=new ToolStripStatusLabel();
 readonly Button previous=new Button(),next=new Button();readonly System.Windows.Forms.Timer autosave=new System.Windows.Forms.Timer();readonly ToolStripMenuItem saveMenu=new ToolStripMenuItem("&Save draft",null,null,Keys.Control|Keys.S),exportMenu=new ToolStripMenuItem("&Export Word report…",null,null,Keys.Control|Keys.E);
 readonly Color ink=Color.FromArgb(23,49,53),teal=Color.FromArgb(21,79,79);readonly Font titleFont=new Font("Segoe UI",20,FontStyle.Bold);
 public ReportForm(string dataDir,bool testing=false) {
  testMode=testing;engine=new Engine(dataDir);template=engine.Call("template").template;
  Text="Report Interview "+Program.BuildVersion;Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,246,242);ForeColor=ink;MinimumSize=new Size(860,650);Size=new Size(1160,850);StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
  MenuStrip menu=new MenuStrip();ToolStripMenuItem file=new ToolStripMenuItem("&File");file.DropDownItems.Add(new ToolStripMenuItem("&New report",null,delegate{Guard(NewDraft);},Keys.Control|Keys.N));file.DropDownItems.Add(new ToolStripMenuItem("&Open saved draft…",null,delegate{Guard(OpenDraft);},Keys.Control|Keys.O));file.DropDownItems.Add(new ToolStripMenuItem("&Import existing draft…",null,delegate{Guard(ImportDraft);}));file.DropDownItems.Add(new ToolStripSeparator());file.DropDownItems.Add(saveMenu);file.DropDownItems.Add(exportMenu);AddPdfCommands(file);AddMatrixCommands(file);file.DropDownItems.Add(new ToolStripSeparator());file.DropDownItems.Add(new ToolStripMenuItem("Open drafts &folder",null,delegate{Guard(delegate{Directory.CreateDirectory(engine.DataDir);Process.Start(new ProcessStartInfo(engine.DataDir){UseShellExecute=true});});}));file.DropDownItems.Add(new ToolStripMenuItem("E&xit",null,delegate{Close();}));menu.Items.Add(file);

  var pdfMenu=new ToolStripMenuItem("&PDF"){Name="PdfMenu"};
  AddPdfCommands(pdfMenu);
  menu.Items.Add(pdfMenu);
  FormClosing+=delegate(object sender,FormClosingEventArgs args)
  {
   if(preparingPdf)args.Cancel=true;
  };

  ToolStripMenuItem help=new ToolStripMenuItem("&Help");help.DropDownItems.Add(new ToolStripMenuItem("Template &publication guidance",null,delegate{ShowGuidance();}));help.DropDownItems.Add(new ToolStripMenuItem("&About",null,delegate{ShowAbout();}));menu.Items.Add(help);MainMenuStrip=menu;
  saveMenu.Click+=delegate{Guard(delegate{Save();});};exportMenu.Click+=delegate{Guard(Export);};
  TableLayoutPanel root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Padding=new Padding(18)};root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,245));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,98));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  Label brand=new Label{Text="REPORT INTERVIEW",Font=new Font("Segoe UI",17,FontStyle.Bold),ForeColor=teal,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};root.Controls.Add(brand,0,0);
  FlowLayoutPanel toolbar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,Padding=new Padding(0,8,0,0)};
  AddWorkflowButtons(toolbar);
  root.Controls.Add(toolbar,1,0);
  steps.Dock=DockStyle.Fill;steps.BorderStyle=BorderStyle.FixedSingle;steps.Font=new Font("Segoe UI",10);steps.ItemHeight=29;steps.IntegralHeight=false;steps.AccessibleName="Report sections";steps.Items.Add("1. Report details");for(int i=0;i<template.sections.Count;i++)steps.Items.Add((i+2)+". "+template.sections[i].title);steps.Items.Add("14. Review and export");steps.SelectedIndexChanged+=delegate {if(!rendering&&steps.SelectedIndex>=0)Guard(delegate{Navigate(steps.SelectedIndex);});};root.Controls.Add(steps,0,1);
  editor.Dock=DockStyle.Fill;editor.BackColor=Color.White;editor.Padding=new Padding(24,18,24,12);editor.Margin=new Padding(18,0,0,0);
  TableLayoutPanel content=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5};content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));content.RowStyles.Add(new RowStyle(SizeType.AutoSize));content.RowStyles.Add(new RowStyle(SizeType.AutoSize));content.RowStyles.Add(new RowStyle(SizeType.AutoSize));content.RowStyles.Add(new RowStyle(SizeType.Percent,100));content.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
  progress.AutoSize=true;progress.ForeColor=Color.FromArgb(75,101,95);progress.Margin=new Padding(0,0,0,10);content.Controls.Add(progress,0,0);heading.Font=titleFont;heading.AutoSize=true;heading.Margin=new Padding(0,0,0,10);content.Controls.Add(heading,0,1);prompt.AutoSize=true;prompt.Margin=new Padding(0,0,0,14);content.Controls.Add(prompt,0,2);
  fields.Dock=DockStyle.Fill;fields.AutoScroll=true;fields.FlowDirection=FlowDirection.TopDown;fields.WrapContents=false;fields.Padding=new Padding(0,0,16,8);fields.AccessibleName="Interview fields";fields.SizeChanged+=delegate{ResizeFields();};content.Controls.Add(fields,0,3);
  FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,8,0,0)};next.Text="Next section →";previous.Text="← Previous";SetupButton(next);SetupButton(previous);next.BackColor=teal;next.ForeColor=Color.White;next.Click+=delegate{Guard(delegate{Navigate(step+1);});};previous.Click+=delegate{Guard(delegate{Navigate(step-1);});};actions.Controls.Add(next);actions.Controls.Add(previous);Button save=new Button{Text="Save draft"};SetupButton(save);save.Click+=delegate{Guard(delegate{Save();});};actions.Controls.Add(save);content.Controls.Add(actions,0,4);editor.Controls.Add(content);root.Controls.Add(editor,1,1);
  StatusStrip strip=new StatusStrip();status.Spring=true;status.TextAlign=ContentAlignment.MiddleLeft;status.Text="Local authoring • No AI or cloud processing";strip.Items.Add(status);Controls.Add(root);Controls.Add(strip);Controls.Add(menu);
  autosave.Interval=1000;autosave.Tick+=delegate{autosave.Stop();Guard(delegate{Save();});};FormClosing+=delegate(object sender,FormClosingEventArgs e){try{Save();}catch(Exception ex){e.Cancel=true;ShowError(ex);}};
  Render();
 }
 void Guard(Action action){try{action();}catch(Exception ex){ShowError(ex);}}
 void ShowError(Exception ex){status.Text="Operation failed — keep this window open if you have unsaved changes.";if(testMode)throw ex;MessageBox.Show(this,ex.Message,"Report Interview",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 static bool Blank(string s){return String.IsNullOrWhiteSpace(s);}
 static string ID(){return Guid.NewGuid().ToString("N");}
 void Normalize(){if(draft.facts==null)draft.facts=new List<Fact>();foreach(Finding f in draft.findings ?? new List<Finding>())if(f.factIds==null)f.factIds=new List<string>();if(draft.answers==null)draft.answers=new Dictionary<string,string>();if(draft.findings==null)draft.findings=new List<Finding>();if(draft.recommendations==null)draft.recommendations=new List<Recommendation>();foreach(Recommendation r in draft.recommendations)if(r.findingIds==null)r.findingIds=new List<string>();}
 void Changed(){if(rendering)return;dirty=true;status.Text="Unsaved changes";autosave.Stop();autosave.Start();}
 public void NewDraft()
 {
  Save();
  draft=engine.Call("new").draft;
  Normalize();
  step=0;
  dirty=false;
  Render();
  ShowLogicMatrix();
 }
 public void Save(){autosave.Stop();if(draft==null||!dirty)return;Draft saved=engine.Call("save",draft).draft;draft.revision=saved.revision;draft.updated=saved.updated;dirty=false;status.Text="Saved locally at "+DateTime.Now.ToShortTimeString();}
 public void Navigate(int index){if(draft==null||index<0||index>13||changing)return;changing=true;int old=step;try{Save();step=index;draft.current=step;Changed();Render();}catch{rendering=true;steps.SelectedIndex=old;rendering=false;throw;}finally{changing=false;}}
 void OpenDraft(){Save();List<Draft> all=engine.Call("list").drafts??new List<Draft>();if(all.Count==0){MessageBox.Show(this,"No saved drafts yet. Choose New report, or import a JSON draft from the browser version.","Open saved draft");return;}using(Form dialog=new Form{Text="Open saved draft",Size=new Size(700,420),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){ListBox list=new ListBox{Dock=DockStyle.Fill,Font=Font,AccessibleName="Saved drafts",HorizontalScrollbar=true};foreach(Draft d in all)list.Items.Add((Blank(d.title)?"Untitled report":d.title)+" — "+d.updated);list.SelectedIndex=0;Button open=new Button{Text="Open",Dock=DockStyle.Bottom,Height=40,DialogResult=DialogResult.OK};list.DoubleClick+=delegate{dialog.DialogResult=DialogResult.OK;dialog.Close();};dialog.Controls.Add(list);dialog.Controls.Add(open);dialog.AcceptButton=open;if(dialog.ShowDialog(this)==DialogResult.OK&&list.SelectedIndex>=0)LoadDraft(all[list.SelectedIndex].id);}}
 public void LoadDraft(string id){Save();draft=engine.Call("get",id).draft;Normalize();step=Math.Max(0,Math.Min(13,draft.current));dirty=false;Render();status.Text="Resumed saved draft";}
 void ImportDraft(){Save();using(OpenFileDialog dialog=new OpenFileDialog{Title="Import a saved report draft from the browser version",Filter="Report draft JSON (*.json)|*.json|All files (*.*)|*.*",CheckFileExists=true}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;ImportContent(File.ReadAllText(dialog.FileName,Encoding.UTF8));}}
 public void ImportContent(string json){Save();draft=engine.Call("import",json).draft;Normalize();step=Math.Max(0,Math.Min(13,draft.current));dirty=false;Render();status.Text="Imported a copy of the draft; the original file was not changed.";}
 static void SetupButton(Button b){b.AutoSize=true;b.MinimumSize=new Size(95,34);b.Padding=new Padding(7,3,7,3);b.UseVisualStyleBackColor=true;}
 Button AddButton(Control parent,string text,Action action){Button b=new Button{Text=text,AccessibleName=text};SetupButton(b);b.Click+=delegate{action();};parent.Controls.Add(b);return b;}
 void ResizeFields(){int width=Math.Max(200,fields.ClientSize.Width-36);foreach(Control c in fields.Controls)c.Width=width;prompt.MaximumSize=new Size(Math.Max(200,editor.ClientSize.Width-54),0);}
 Label Note(Control parent,string text,bool bold=false){Label l=new Label{Text=text,AutoSize=true,MaximumSize=new Size(620,0),Margin=new Padding(0,9,0,7),Font=bold?new Font(Font,FontStyle.Bold):Font};parent.Controls.Add(l);return l;}
 TextBox Field(Control parent,string label,string value,Action<string> set,bool multiline=false){Note(parent,label,true);TextBox input=new TextBox{Text=value??"",Multiline=multiline,AcceptsReturn=multiline,ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None,Height=multiline?130:30,Width=600,AccessibleName=label,Margin=new Padding(0,0,0,9),BorderStyle=BorderStyle.FixedSingle};input.TextChanged+=delegate{set(input.Text);Changed();};parent.Controls.Add(input);return input;}
 FlowLayoutPanel Card(string title, Control parent){FlowLayoutPanel c=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,BorderStyle=BorderStyle.FixedSingle,BackColor=Color.FromArgb(247,250,246),Padding=new Padding(12),Margin=new Padding(0,8,0,16)};Note(c,title,true);c.SizeChanged+=delegate{foreach(Control child in c.Controls){if(child is Button)continue;child.Width=Math.Max(100,c.Width-30);Label l=child as Label;if(l!=null)l.MaximumSize=new Size(child.Width,0);}};parent.Controls.Add(c);return c;}
 void Guidance(Section s){if(s.guidance==null||s.guidance.Count==0)return;TextBox text=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Height=145,Width=600,Visible=false,Text=String.Join(Environment.NewLine+Environment.NewLine,s.guidance),AccessibleName="Original template guidance",TabStop=true,BackColor=Color.FromArgb(239,244,237)};Button toggle=AddButton(fields,"Show template guidance",delegate{text.Visible=!text.Visible;ResizeFields();});toggle.Click+=delegate{toggle.Text=text.Visible?"Hide template guidance":"Show template guidance";};fields.Controls.Add(text);}
 string Answer(string id){string value;return draft.answers.TryGetValue(id,out value)?value:"";}
 string Prompt(string id){switch(id){case "summary":return "Summarize the main issues, supported findings and proposed actions. Aim for one page.";case "glossary":return "Define terms unfamiliar to the public. Use one term and definition per paragraph.";case "background":return "Explain why the topic was selected and provide supported context.";case "methodology":return "Describe documents, site visits and interview categories in narrative form. Protect confidential identities.";case "discussion":return "Describe verified information supporting your findings. Add nested headings or visuals in Word after export.";case "findings":return "Record conclusions supported by evidence. Evidence notes stay in the draft and are not published.";case "recommendations":return "State who should do what and by when. Link each recommendation to its supporting findings.";case "required-responses":return "Enter approved recipients, deadlines and F/R references. Check the template guidance and consult your legal advisor.";case "invited-responses":return "Enter invited recipients, F/R references and requested response dates.";case "bibliography":return "List public sources with enough information to locate each one.";case "appendix":return "Enter verified supporting text. Add accessible attachments in Word after export.";case "disclaimer":return "Enter approved disclaimer language only when applicable.";default:return "";}}
 void Render(){rendering=true;SuspendLayout();fields.SuspendLayout();try{while(fields.Controls.Count>0)fields.Controls[0].Dispose();saveMenu.Enabled=draft!=null;exportMenu.Enabled=draft!=null;exportWordButton.Enabled=draft!=null;matrixMenu.Enabled=draft!=null;draftExportMenu.Enabled=draft!=null;steps.Enabled=draft!=null;previous.Enabled=draft!=null&&step>0;next.Visible=draft!=null&&step<13;if(draft==null){heading.Text="Report workflow";progress.Text="Native Windows • Local files • No AI";prompt.Text="Start or resume a draft here. If your Word report is ready, go straight to 3. Review PDF in the toolbar.";Note(fields,"The interview follows your revised accessible Word template. Only author-entered report content is exported. Required sections and evidence verification are checked before export.");Note(fields,"Drafts save automatically to your Windows user profile. Keep backups according to your organization’s policy. No browser, network connection, Go installation or Python installation is needed.");AddButton(fields,"Start a new report",delegate{Guard(NewDraft);});AddButton(fields,"Open saved draft…",delegate{Guard(OpenDraft);});AddButton(fields,"Import browser-version draft…",delegate{Guard(ImportDraft);});return;}
  steps.SelectedIndex=step;progress.Text="Interview section "+(step+1)+" of 14";Text="Report Interview "+Program.BuildVersion+" — "+(Blank(draft.title)?"Untitled report":draft.title);
  if(step==0){heading.Text="Report details";prompt.Text="Enter approved report details. Do not fill missing information with guesses.";Field(fields,"Report title",draft.title,delegate(string v){draft.title=v;});Field(fields,"County",draft.county,delegate(string v){draft.county=v;});Field(fields,"Grand jury term",draft.term,delegate(string v){draft.term=v;});Field(fields,"Approved public release date",draft.releaseDate,delegate(string v){draft.releaseDate=v;});RenderCoverImage();Note(fields,"Separate paragraphs with a blank line. Your entries are used verbatim; the application does not invent or verify facts.");}
  else if(step==13){RenderReview();}
  else{Section s=template.sections[step-1];heading.Text=s.title;progress.Text+=s.optional?" • Optional":"";prompt.Text=Prompt(s.id);Guidance(s);if(s.id=="findings"){AddButton(fields,"Open report logic matrix…",delegate{Guard(ShowLogicMatrix);});RenderFindings(fields,Render);}else if(s.id=="recommendations")RenderRecommendations(fields,Render);else{if(s.id=="discussion")AddButton(fields,"Add verified facts to Discussion…",delegate{Guard(delegate{AddFactsToDiscussion(this);});});TextBox text=Field(fields,s.optional?"Report text — leave blank to omit this section":"Report text",Answer(s.id),delegate(string v){draft.answers[s.id]=v;},true);text.Height=260;if(s.id=="required-responses"||s.id=="invited-responses")Note(fields,"F/R references in this section are entered manually. Recheck them after findings or recommendations are added or removed.");}}
 }finally{ResizeFields();fields.ResumeLayout(true);ResumeLayout(true);rendering=false;}}
 void RenderCoverImage()
 {
  Note(fields,"Cover image (optional)",true);
  Note(fields,"Choose a PNG or JPEG up to 40 MB. Large images are resized automatically.");
  CoverImage image=draft.coverImage;
  if(image==null)
  {
   AddButton(fields,"Choose cover image…",delegate{Guard(ChooseCoverImage);});
   return;
  }

  Note(fields,image.name);
  AddButton(fields,"Replace cover image…",delegate{Guard(ChooseCoverImage);});
  AddButton(fields,"Remove cover image",delegate{draft.coverImage=null;Changed();Render();FindAccessible("Choose cover image…").Focus();});
  CheckBox decorative=new CheckBox{Text="Mark cover image as decorative",Checked=image.decorative,AutoSize=true};
  fields.Controls.Add(decorative);
  TextBox alt=Field(fields,"Cover image alt text",image.alt,delegate(string value){image.alt=value;});
  alt.Enabled=!decorative.Checked;
  decorative.CheckedChanged+=delegate
  {
   image.decorative=decorative.Checked;
   alt.Enabled=!decorative.Checked;
   Changed();
  };
 }

 void ChooseCoverImage()
 {
  using(var picker=new OpenFileDialog{Title="Choose a cover image",Filter="PNG or JPEG images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",CheckFileExists=true})
  {
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   SetCoverImage(picker.FileName);
   FindAccessible("Cover image alt text").Focus();
  }
 }
 internal void SetCoverImage(string path)
 {
  byte[] bytes=CoverImageImport.Read(path);
  var image=new CoverImage{name=Path.GetFileName(path),data=Convert.ToBase64String(bytes)};
  engine.Call("check-cover-image",new Draft{coverImage=image});
  draft.coverImage=image;
  Changed();
  Render();
 }

 void RenderFindings(FlowLayoutPanel parent, Action refresh){for(int i=0;i<draft.findings.Count;i++){Finding item=draft.findings[i];FlowLayoutPanel c=Card("F"+(i+1),parent);CheckBox verified=new CheckBox{Text="I have checked this finding against its evidence.",Checked=item.verified,AutoSize=true,AccessibleName="Verify finding F"+(i+1)};Field(c,"Finding F"+(i+1),item.text,delegate(string v){item.text=v;item.verified=false;verified.Checked=false;},true);Field(c,"Evidence reference for F"+(i+1),item.evidence,delegate(string v){item.evidence=v;item.verified=false;verified.Checked=false;},true);verified.CheckedChanged+=delegate{item.verified=verified.Checked;Changed();};c.Controls.Add(verified);AddFindingFactLinks(c,item,verified);AddButton(c,"Remove F"+(i+1),delegate{Guard(delegate{if(draft.recommendations.Any(r=>r.findingIds.Contains(item.id)))throw new IOException("Unlink this finding from its recommendations before removing it.");if(!testMode&&MessageBox.Show(this,"Remove this finding? Subsequent F numbers will change.","Remove finding",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;draft.findings.Remove(item);Changed();refresh();});});}if(draft.findings.Count==0)Note(parent,"No findings entered yet.");AddButton(parent,"Add finding",delegate{AddFinding(refresh);});}
 public void AddFinding(){AddFinding(Render);}
 void AddFinding(Action refresh){draft.findings.Add(new Finding{id=ID(),text="",evidence=""});Changed();refresh();}
 void RenderRecommendations(FlowLayoutPanel parent, Action refresh){for(int i=0;i<draft.recommendations.Count;i++){Recommendation item=draft.recommendations[i];FlowLayoutPanel c=Card("R"+(i+1),parent);Field(c,"Responsible official or entity for R"+(i+1),item.owner,delegate(string v){item.owner=v;});Field(c,"Recommended action R"+(i+1),item.action,delegate(string v){item.action=v;},true);Field(c,"Deadline or timing for R"+(i+1),item.due,delegate(string v){item.due=v;});Note(c,"Supporting findings",true);for(int j=0;j<draft.findings.Count;j++){Finding find=draft.findings[j];CheckBox link=new CheckBox{Text="F"+(j+1)+": "+(Blank(find.text)?"Not entered":find.text),Checked=item.findingIds.Contains(find.id),AutoSize=false,Height=50,AccessibleName="Link R"+(i+1)+" to F"+(j+1)};link.CheckedChanged+=delegate{if(link.Checked){if(!item.findingIds.Contains(find.id))item.findingIds.Add(find.id);}else item.findingIds.Remove(find.id);Changed();};c.Controls.Add(link);}if(draft.findings.Count==0)Note(c,"Add findings before linking this recommendation.");AddButton(c,"Remove R"+(i+1),delegate{if(!testMode&&MessageBox.Show(this,"Remove this recommendation? Subsequent R numbers will change.","Remove recommendation",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;draft.recommendations.Remove(item);Changed();refresh();});}AddButton(parent,"Add recommendation",delegate{AddRecommendation(refresh);});}
 public void AddRecommendation(){AddRecommendation(Render);}
 void AddRecommendation(Action refresh){draft.recommendations.Add(new Recommendation{id=ID(),action="",owner="",due="",findingIds=new List<string>()});Changed();refresh();}
 public List<KeyValuePair<int,string>> Missing(){List<KeyValuePair<int,string>> missing=new List<KeyValuePair<int,string>>();Action<int,string> add=delegate(int n,string s){missing.Add(new KeyValuePair<int,string>(n,s));};if(draft==null){add(0,"Start or open a report.");return missing;}if(Blank(draft.title))add(0,"Report title");if(Blank(draft.county))add(0,"County");if(Blank(draft.term))add(0,"Grand jury term");if(Blank(draft.releaseDate))add(0,"Approved public release date");if(draft.coverImage!=null&&!draft.coverImage.decorative&&Blank(draft.coverImage.alt))add(0,"Cover image alt text or decorative marking");for(int i=0;i<template.sections.Count;i++){string id=template.sections[i].id;if(new[]{"summary","background","methodology","discussion","required-responses"}.Contains(id)&&Blank(Answer(id)))add(i+1,template.sections[i].title+": report text");}if(draft.findings.Count==0)add(6,"At least one finding");for(int i=0;i<draft.findings.Count;i++){Finding f=draft.findings[i];if(Blank(f.text)||(Blank(f.evidence)&&!draft.facts.Any(x=>x.verified&&!Blank(x.text)&&!Blank(x.sources)&&f.factIds.Contains(x.id)))||!f.verified)add(6,"F"+(i+1)+": text, evidence reference and author verification");}if(draft.recommendations.Count==0)add(7,"At least one recommendation");for(int i=0;i<draft.recommendations.Count;i++){Recommendation r=draft.recommendations[i];if(Blank(r.action)||Blank(r.owner)||Blank(r.due)||r.findingIds.Count==0||r.findingIds.Any(id=>!draft.findings.Any(f=>f.id==id)))add(7,"R"+(i+1)+": action, owner, timing and valid finding link");}return missing;}
 void RenderReview(){heading.Text="Review and export";prompt.Text="Check completeness, factual support and accessibility before exporting.";List<KeyValuePair<int,string>> missing=Missing();Note(fields,"Required information",true);if(missing.Count>0){Note(fields,"Missing items — double-click an item to go to its section.");ListBox list=new ListBox{Height=Math.Min(280,50+missing.Count*26),IntegralHeight=false,AccessibleName="Missing required information",HorizontalScrollbar=true};foreach(var item in missing)list.Items.Add(item.Value);list.DoubleClick+=delegate{if(list.SelectedIndex>=0)Guard(delegate{Navigate(missing[list.SelectedIndex].Key);});};fields.Controls.Add(list);}else Note(fields,"All required fields are complete. This confirms entry, not factual accuracy.");ShowLogicWarnings();Note(fields,"Finding and recommendation links",true);for(int i=0;i<draft.findings.Count;i++){Finding f=draft.findings[i];string linked=String.Join(", ",draft.recommendations.Select((r,j)=>new{r,j}).Where(x=>x.r.findingIds.Contains(f.id)).Select(x=>"R"+(x.j+1)));Note(fields,"F"+(i+1)+" → "+(linked==""?"No linked recommendation":linked)+": "+f.text);}Note(fields,"Export uses the template’s automatic F/R styles and clickable recommendation-to-finding links. Evidence notes stay in the saved draft. Manually entered F/R references in responses still need review.");Note(fields,"Add structured subheadings, accessible tables, additional figures and attachments in Word. Run Word’s Accessibility Checker and arrange review of the final public PDF.");Button export=AddButton(fields,ExportWordCommand,delegate{Guard(Export);});export.Enabled=missing.Count==0;AddButton(fields,ReviewPdfCommand,delegate{PreparePdf(false);});AddButton(fields,PublicationPdfCommand,delegate{PreparePdf(true);});AddButton(fields,"Export confidential Word draft…",delegate{Guard(ExportConfidentialDraft);});}
 void Export(){if(draft==null)return;Save();if(Missing().Count>0){Navigate(13);status.Text="Complete the missing required information before exporting.";return;}using(SaveFileDialog dialog=new SaveFileDialog{Title="Export Word report",Filter="Word document (*.docx)|*.docx",DefaultExt="docx",AddExtension=true,OverwritePrompt=true,FileName=SafeFilename(draft.title)+".docx"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;ExportTo(dialog.FileName);MessageBox.Show(this,"The Word report has been exported.\n\nReview numbering, links and layout in Word. Complete the accessibility review before publication.","Export complete",MessageBoxButtons.OK,MessageBoxIcon.Information);}}
 static string SafeFilename(string name){foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'-');name=name.Trim().TrimEnd('.');return name.Length==0?"Report":name.Substring(0,Math.Min(name.Length,120));}
 public void ExportTo(string path,bool confidential=false){Save();byte[] bytes=Convert.FromBase64String(engine.Call(confidential?"export-draft":"export",draft.id).data);string temp=path+"."+ID()+".tmp";try{File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}status.Text="Word report exported. Review in Word before publication.";}
 void ShowGuidance(){using(Form dialog=new Form{Text="Template publication guidance",Size=new Size(820,650),StartPosition=FormStartPosition.CenterParent}){TextBox text=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Font=Font,Text=String.Join(Environment.NewLine+Environment.NewLine,template.instructions),AccessibleName="Original publication guidance"};dialog.Controls.Add(text);dialog.ShowDialog(this);}}
 public Draft CurrentDraft {get{return draft;}}
 public Control FindAccessible(string name){return Descendants(this).First(c=>c.AccessibleName==name);}
 internal static IEnumerable<Control> Descendants(Control c){foreach(Control child in c.Controls){yield return child;foreach(Control nested in Descendants(child))yield return nested;}}
 public void CaptureScreenshot(string path){using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(Point.Empty,Size));image.Save(path,System.Drawing.Imaging.ImageFormat.Png);}}
}

static class Program {
 public static string BuildVersion {get {var a=(AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(Program).Assembly,typeof(AssemblyInformationalVersionAttribute));return a==null?"development":a.InformationalVersion;}}
 [STAThread] static int Main(string[] args){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);try{if(args.Length==2&&args[0]=="--self-test")return SelfTest(Path.GetFullPath(args[1]));string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ReportInterview","Drafts");bool first;using(Mutex mutex=new Mutex(true,"Local\\ReportInterviewDesktop."+Environment.UserName,out first)){if(!first){MessageBox.Show("Report Interview is already running. Use its existing window.","Report Interview");return 0;}Application.Run(new ReportForm(dir));}return 0;}catch(Exception ex){if(args.Length>0){Console.Error.WriteLine(ex.ToString());if(args.Length==2&&args[0]=="--self-test")File.WriteAllText(Path.Combine(args[1],"FAIL.txt"),ex.ToString());return 1;}MessageBox.Show(ex.Message,"Report Interview could not start",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}}
 static void TestPdfMenu(ReportForm form)
 {
  var menu=form.MainMenuStrip.Items["PdfMenu"] as ToolStripMenuItem;
  var commands=menu==null ? new ToolStripMenuItem[0] : menu.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
  if(menu==null||!menu.Visible||!menu.Enabled||commands.Length!=2||
     commands[0].Text!="Prepare PDF for &review…"||commands[1].Text!="Prepare PDF for &publication…"||
     commands.Any(command=>!command.Enabled||!command.Available))
   throw new Exception("Both PDF commands must be available before opening an interview draft.");
 }

 static void TestWorkflow(ReportForm form)
 {
  string[] actions={ReportForm.WriteReportCommand,ReportForm.ExportWordCommand,ReportForm.ReviewPdfCommand,ReportForm.PublicationPdfCommand};
  for(int i=0;i<actions.Length;i++)
  {
   var button=(Button)form.FindAccessible(actions[i]);
   if(!button.Visible||button.Enabled!=(i!=1)||button.Parent.Controls.GetChildIndex(button)!=i)
    throw new Exception("Workflow commands are missing, out of order, or incorrectly enabled");
  }
  using(Form dialog=form.CreateAboutDialog())
  {
   var instructions=ReportForm.Descendants(dialog).OfType<TextBox>().Single();
   if(!instructions.ReadOnly||!instructions.Multiline||instructions.ScrollBars!=ScrollBars.Vertical)
    throw new Exception("About instructions must be readable and scrollable");
   int previous=-1;
   foreach(string action in actions)
   {
    int position=instructions.Text.IndexOf(action,StringComparison.Ordinal);
    if(position<=previous)throw new Exception("About instructions do not follow the numbered workflow");
    previous=position;
   }
  }
 }

 static void TestCoverImage(ReportForm form,string work,Action<string,string> fill)
 {
  string path=Path.Combine(work,"synthetic-cover.png");
  using(var bitmap=new Bitmap(96,48))
   bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
  form.SetCoverImage(path);
  if(form.CurrentDraft.coverImage.data!=Convert.ToBase64String(File.ReadAllBytes(path)))
   throw new Exception("Small cover image was re-encoded");
  ((Button)form.FindAccessible("Remove cover image")).PerformClick();
  if(form.CurrentDraft.coverImage!=null)throw new Exception("Remove cover image failed");
  File.Delete(path);

  string jpegPath=Path.Combine(work,"synthetic-wide-cover.jpg");
  using(var bitmap=new Bitmap(4800,2400))
   bitmap.Save(jpegPath,System.Drawing.Imaging.ImageFormat.Jpeg);
  form.SetCoverImage(jpegPath);
  using(var stream=new MemoryStream(Convert.FromBase64String(form.CurrentDraft.coverImage.data)))
  using(var image=Image.FromStream(stream))
  {
   if(image.Width!=1800||image.Height!=900||!image.RawFormat.Equals(System.Drawing.Imaging.ImageFormat.Jpeg))
    throw new Exception("Large JPEG did not retain its proportions and format");
  }
  File.Delete(jpegPath);

  // Random pixels keep the PNG larger than the old import limit.
  using(var bitmap=new Bitmap(2400,1600,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
  {
   var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),System.Drawing.Imaging.ImageLockMode.WriteOnly,bitmap.PixelFormat);
   try
   {
    byte[] pixels=new byte[data.Stride*data.Height];
    new Random(123).NextBytes(pixels);
    for(int i=3;i<pixels.Length;i+=4)pixels[i]=128;
    System.Runtime.InteropServices.Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
   }
   finally{bitmap.UnlockBits(data);}
   bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
  }
  if(new FileInfo(path).Length<=CoverImageImport.StoredByteLimit)
   throw new Exception("Test PNG must exceed the draft image limit");
  form.SetCoverImage(path);
  using(var stream=new MemoryStream(Convert.FromBase64String(form.CurrentDraft.coverImage.data)))
  using(var image=new Bitmap(stream))
  {
   if(stream.Length>CoverImageImport.StoredByteLimit||image.Width>CoverImageImport.MaxEdge||
      Math.Abs(image.Width*2-image.Height*3)>2||image.GetPixel(image.Width/2,image.Height/2).A!=128)
    throw new Exception("Large PNG did not retain its proportions and transparency within the draft limit");
  }
  fill("Cover image alt text","Synthetic cover image");
  File.Delete(path);
 }

 static int SelfTest(string work){Directory.CreateDirectory(work);using(ReportForm f=new ReportForm(Path.Combine(work,"drafts"),true)){f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-2500,-2500);f.Show();Application.DoEvents();TestPdfMenu(f);TestWorkflow(f);f.NewDraft();f.ExportTo(Path.Combine(work,"incomplete-draft.docx"),true);if(f.Missing().Count<8)throw new Exception("Missing-section validation failed");Action<string,string> fill=delegate(string name,string value){((TextBox)f.FindAccessible(name)).Text=value;};fill("Report title","Synthetic desktop verification — café");fill("County","Test County");fill("Grand jury term","Test term");fill("Approved public release date","Test date");TestCoverImage(f,work,fill);foreach(int index in new[]{1,3,4,5,8}){f.Navigate(index);fill("Report text","Synthetic test content for section "+index+".\r\n\r\nSecond paragraph.");}f.Navigate(6);f.AddFinding();fill("Finding F1","Synthetic finding.");fill("Evidence reference for F1","Synthetic evidence note.");((CheckBox)f.FindAccessible("Verify finding F1")).Checked=true;fill("Finding F1","Revised synthetic finding.");if(f.CurrentDraft.findings[0].verified)throw new Exception("Editing finding did not reset verification");((CheckBox)f.FindAccessible("Verify finding F1")).Checked=true;f.Navigate(7);f.AddRecommendation();fill("Responsible official or entity for R1","Test owner");fill("Recommended action R1","Test action");fill("Deadline or timing for R1","Test timing");((CheckBox)f.FindAccessible("Link R1 to F1")).Checked=true;f.CurrentDraft.facts.Add(new Fact{id=Guid.NewGuid().ToString("N"),text="Synthetic private fact.",sources="Synthetic private source.",verified=true});f.CurrentDraft.findings[0].factIds.Add(f.CurrentDraft.facts[0].id);f.TestMatrixFactTransfer();f.Navigate(13);f.Save();if(f.Missing().Count!=0)throw new Exception("Complete report failed validation");string original=f.CurrentDraft.id;int revision=f.CurrentDraft.revision;f.LoadDraft(original);if(f.CurrentDraft.title!="Synthetic desktop verification — café"||f.CurrentDraft.revision!=revision)throw new Exception("Save/resume lost content");if(f.CurrentDraft.coverImage==null||f.CurrentDraft.coverImage.alt!="Synthetic cover image")throw new Exception("Cover image was lost when resuming");if(f.CurrentDraft.facts.Count!=1 || f.CurrentDraft.findings[0].factIds.Single()!=f.CurrentDraft.facts[0].id)throw new Exception("Fact links did not survive save and resume");f.ExportTo(Path.Combine(work,"native-export.docx"));f.ExportTo(Path.Combine(work,"confidential-export.docx"),true);f.CaptureScreenshot(Path.Combine(work,"desktop-review.png"));f.Navigate(6);f.CaptureScreenshot(Path.Combine(work,"desktop-findings.png"));f.ImportContent(File.ReadAllText(Path.Combine(work,"drafts",original+".json")));if(f.CurrentDraft.id==original||f.CurrentDraft.title!="Synthetic desktop verification — café")throw new Exception("Import did not preserve a separate draft");if(!File.Exists(Path.Combine(work,"drafts",original+".json")))throw new Exception("Import removed original draft");f.Save();File.WriteAllText(Path.Combine(work,"PASS.txt"),"PASS: native controls, missing sections, verification reset, F/R links, UTF-8, save/resume, export, draft import, PDF menu availability, and numbered workflow guidance. No browser or web server.");f.Close();}return 0;}
}

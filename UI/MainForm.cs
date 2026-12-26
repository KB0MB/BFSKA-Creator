using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BfskaCreator.Core;
using BfskaCreator.Interop;

namespace BfskaCreator.UI
{
    public sealed class MainForm : Form
    {
        Settings settings;
        IAnimationReader reader;
        readonly List<Clip> clips=new List<Clip>();
        readonly List<string> log=new List<string>();
        readonly DataGridView grid=new DataGridView{Dock=DockStyle.Fill,Margin=Padding.Empty};
        readonly Label fileLabel=Theme.Label("No animation loaded"),details=Theme.Label("0 animations",true),status=Theme.Label("Ready",true);
        readonly TextBox search=Theme.TextBox(),output=Theme.TextBox();
        readonly CheckBox clean=Theme.Check("Clean curves"),scale=Theme.Check("Export scale"),reverse=Theme.Check("Reverse");
        readonly CheckBox adaptive=Theme.Check("Skeleton-aware compression");
        readonly ProgressMeter progress=new ProgressMeter{Dock=DockStyle.Fill,Height=5,Style=ProgressBarStyle.Continuous,Margin=new Padding(0,6,0,6)};
        readonly Button open,options,exportSelected,exportAll,cancel,bones,translations,rename,remove,browse;
        readonly ToolTip tips=new ToolTip();
        CancellationTokenSource cancellation;
        bool busy,closeAfterCancel;
        string appliedLoopReference;
        readonly bool testMode;
        public MainForm(bool testMode=false)
        {
            this.testMode=testMode;
            settings=testMode?new Settings():Settings.Load();
            try{settings.Validate();}catch{settings=new Settings();}
            Theme.Form(this);Text="BFSKA Creator";ClientSize=new Size(1000,820);MinimumSize=new Size(900,720);Padding=new Padding(20);
            StartPosition=FormStartPosition.CenterScreen;AllowDrop=true;KeyPreview=true;
            var layout=Theme.Table(1,-100);layout.RowCount=9;layout.RowStyles.Clear();Controls.Add(layout);
            foreach(float h in new float[]{64,44,50,-100,50,50,50,56,32})
                layout.RowStyles.Add(new RowStyle(h<0?SizeType.Percent:SizeType.Absolute,Math.Abs(h)));
            var header=Theme.Table(2,-100,244);
            var title=Theme.Label("BFSKA Creator");title.Font=new Font("Segoe UI Semibold",19);
            header.Controls.Add(title,0,0);
            var actions=Theme.Flow();
            open=Theme.Button("Open",async()=>await OpenDialog(),true);options=Theme.Button("Settings",EditSettings);
            tips.SetToolTip(open,"Open one FBX or multiple Maya .anim files.");
            actions.Controls.Add(open);actions.Controls.Add(options);header.Controls.Add(actions,1,0);layout.Controls.Add(header,0,0);
            var info=Theme.Table(2,-65,-35);info.Controls.Add(fileLabel,0,0);details.TextAlign=ContentAlignment.MiddleRight;info.Controls.Add(details,1,0);layout.Controls.Add(info,0,1);
            var tools=Theme.Table(4,80,-100,128,128);
            tools.Controls.Add(Theme.Label("Search"),0,0);tools.Controls.Add(search,1,0);
            rename=Theme.Button("Rename",Rename);remove=Theme.Button("Remove",Remove);
            tools.Controls.Add(rename,2,0);tools.Controls.Add(remove,3,0);layout.Controls.Add(tools,0,2);
            Theme.Grid(grid);
            grid.ReadOnly=false;grid.AllowUserToResizeColumns=false;grid.AllowUserToOrderColumns=false;grid.AllowDrop=false;
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Name",HeaderText="Export name",FillWeight=75,ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Frames",HeaderText="Frames",FillWeight=15,MinimumWidth=80,SortMode=DataGridViewColumnSortMode.NotSortable});
            grid.Columns.Add(new DataGridViewCheckBoxColumn{Name="Loop",HeaderText="Loop",FillWeight=10,MinimumWidth=80,SortMode=DataGridViewColumnSortMode.NotSortable});
            layout.Controls.Add(grid,0,3);
            var toggles=Theme.Flow();foreach(var checkbox in new[]{clean,adaptive,scale,reverse})toggles.Controls.Add(checkbox);layout.Controls.Add(toggles,0,4);
            var filterRow=Theme.Flow();bones=Theme.Button("Excluded Bones",()=>FilterBones(false));translations=Theme.Button("Excluded Translations",()=>FilterBones(true));
            filterRow.Controls.Add(bones);filterRow.Controls.Add(translations);
            var logButton=Theme.Button("Export Log",ShowLog);filterRow.Controls.Add(logButton);layout.Controls.Add(filterRow,0,5);
            var destination=Theme.Table(3,80,-100,128);destination.Controls.Add(Theme.Label("Output"),0,0);destination.Controls.Add(output,1,0);
            browse=Theme.Button("Browse",()=>ChooseOutput());destination.Controls.Add(browse,2,0);layout.Controls.Add(destination,0,6);
            var exports=Theme.Table(2,-100,112);
            var left=Theme.Flow();exportSelected=Theme.Button("Export Selected",async()=>await Export(false),true);exportAll=Theme.Button("Export All",async()=>await Export(true));
            left.Controls.Add(exportSelected);left.Controls.Add(exportAll);exports.Controls.Add(left,0,0);
            cancel=Theme.Button("Cancel",()=>{cancellation?.Cancel();status.Text="Cancelling after the current operation...";});
            exports.Controls.Add(cancel,1,0);layout.Controls.Add(exports,0,7);
            var footer=Theme.Table(2,-75,-25);footer.Controls.Add(status,0,0);footer.Controls.Add(progress,1,0);layout.Controls.Add(footer,0,8);
            clean.Checked=settings.Clean;scale.Checked=settings.ExportScale;reverse.Checked=settings.Reverse;output.Text=settings.OutputDirectory;
            adaptive.Checked=settings.SkeletonAware;
            clean.CheckedChanged+=(s,e)=>UpdateEnabled();
            tips.SetToolTip(adaptive,"Allow up to 10x the rotation tolerance (maximum 0.03 degrees) on shorter chains. Check joint positions against normal cleanup every quarter frame.");
            tips.SetToolTip(clean,"Fit cubic curves within the error limits in Settings. Constant channels become base values.");
            tips.SetToolTip(scale,"Include animated scale channels. Leave off to use the target skeleton's scale.");
            tips.SetToolTip(reverse,"Reverse time and tangent direction for this export.");
            tips.SetToolTip(remove,"Remove selected takes from this export list only. Source files are never modified.");
            search.TextChanged+=(s,e)=>RefreshList();
            grid.SelectionChanged+=(s,e)=>UpdateEnabled();
            grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex==0)Rename();};
            grid.CurrentCellDirtyStateChanged+=(s,e)=>{
                if(grid.IsCurrentCellDirty&&grid.CurrentCell is DataGridViewCheckBoxCell)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValidating+=(s,e)=>{
                if(e.RowIndex<0||e.ColumnIndex!=grid.Columns["Frames"].Index||!grid.IsCurrentCellInEditMode)return;
                e.Cancel=!ValidateFrames(grid.Rows[e.RowIndex].Cells[e.ColumnIndex],e.FormattedValue);
            };
            grid.CellEndEdit+=(s,e)=>{
                if(e.RowIndex<0||e.ColumnIndex!=grid.Columns["Frames"].Index)return;
                var row=grid.Rows[e.RowIndex];
                if(!(row.Tag is Clip clip))return;
                var cell=row.Cells[e.ColumnIndex];
                if(cell.ErrorText.Length>0){cell.ErrorText="";status.Text="Ready";}
                if(TryFrameLimit(clip,cell.Value,out int? limit))clip.FrameLimit=limit;
                ShowFrames(row,clip);
            };
            grid.CellValueChanged+=(s,e)=>{
                if(e.RowIndex>=0&&e.ColumnIndex==grid.Columns["Loop"].Index&&grid.Rows[e.RowIndex].Tag is Clip clip)
                    clip.Loop=Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
            };
            var menu=new ContextMenuStrip();
            menu.Items.Add("Rename",null,(s,e)=>Rename());menu.Items.Add("Remove from list",null,(s,e)=>Remove());
            menu.Items.Add("Export Selected",null,async(s,e)=>await Export(false));grid.ContextMenuStrip=menu;
            grid.CellMouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right&&e.RowIndex>=0&&!grid.Rows[e.RowIndex].Selected){grid.ClearSelection();grid.Rows[e.RowIndex].Selected=true;}};
            KeyDown+=async(s,e)=>{
                if(busy)return;
                if(e.Control&&e.KeyCode==Keys.O){e.SuppressKeyPress=true;await OpenDialog();}
                else if(grid.ContainsFocus&&e.KeyCode==Keys.F2&&grid.CurrentCell?.OwningColumn.Name!="Frames"){e.SuppressKeyPress=true;Rename();}
                else if(grid.ContainsFocus&&!grid.IsCurrentCellInEditMode&&e.KeyCode==Keys.Delete){
                    e.SuppressKeyPress=true;
                    if(grid.CurrentCell?.OwningColumn.Name=="Frames"&&grid.CurrentRow.Tag is Clip clip){
                        clip.FrameLimit=null;ShowFrames(grid.CurrentRow,clip);
                    }else Remove();
                }
                else if(e.Control&&e.KeyCode==Keys.E){e.SuppressKeyPress=true;await Export(false,true);}
            };
            DragEnter+=(s,e)=>{if(!busy&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            DragDrop+=async(s,e)=>{
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(!busy&&files?.Length>0)await LoadFiles(files);
            };
            FormClosing+=OnClosing;
            UpdateFilters();UpdateEnabled();
        }
        void Snapshot()
        {
            settings.Clean=clean.Checked;settings.ExportScale=scale.Checked;settings.Reverse=reverse.Checked;
            settings.SkeletonAware=adaptive.Checked;
            settings.OutputDirectory=output.Text.Trim();
        }
        void SaveSettings()
        {
            if(testMode)return;
            try{Snapshot();settings.Save();}catch(Exception ex){Log("Settings were not saved: "+ex.Message);}
        }
        void Log(string message){log.Add(DateTime.Now.ToString("HH:mm:ss")+"  "+message);status.Text=message;}
        void Error(Exception ex){Log(ex.Message);MessageBox.Show(this,ex.Message,"BFSKA Creator",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        List<Clip> Selected(){return grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r=>r.Index).Select(r=>(Clip)r.Tag).ToList();}
        void UpdateEnabled()
        {
            bool loaded=reader!=null;int selected=grid.SelectedRows.Count;
            open.Enabled=options.Enabled=search.Enabled=output.Enabled=browse.Enabled=!busy;
            foreach(var c in new[]{clean,scale,reverse})c.Enabled=!busy;
            adaptive.Enabled=clean.Checked&&!busy&&!(reader is AnimReader);
            bones.Enabled=translations.Enabled=loaded&&!busy;
            rename.Enabled=loaded&&!busy&&selected==1;remove.Enabled=loaded&&!busy&&selected>0;
            exportAll.Enabled=loaded&&!busy&&clips.Count>0;exportSelected.Enabled=loaded&&!busy&&selected>0;
            grid.Enabled=!busy;cancel.Enabled=busy;
        }
        void SetBusy(bool value)
        {
            busy=value;progress.Style=value?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
            if(!value)progress.Value=0;UpdateEnabled();
        }
        bool ValidateFrames(DataGridViewCell cell,object value)
        {
            if(!(cell.OwningRow.Tag is Clip clip)||TryFrameLimit(clip,value,out _))return true;
            cell.ErrorText="Enter a whole frame from 0 to "+Math.Floor(clip.Frames+1e-6)+", or clear to reset.";
            status.Text=cell.ErrorText;
            return false;
        }
        internal bool CommitGridEdit()
        {
            // Ctrl+E can call EndEdit without leaving the cell, bypassing CellValidating.
            if(grid.IsCurrentCellInEditMode&&grid.CurrentCell.OwningColumn.Name=="Frames"&&
                !ValidateFrames(grid.CurrentCell,grid.CurrentCell.EditedFormattedValue))return false;
            return grid.EndEdit();
        }
        static bool TryFrameLimit(Clip clip,object value,out int? limit)
        {
            limit=null;
            string text=Convert.ToString(value).Trim();
            if(text.Length==0||text==clip.Frames.ToString("0.###"))return true;
            if(!int.TryParse(text,out int frame)||frame<0||frame>clip.Frames+1e-6)return false;
            if(frame<clip.Frames-1e-6)limit=frame;
            return true;
        }
        static void ShowFrames(DataGridViewRow row,Clip clip)
        {
            var cell=row.Cells["Frames"];
            string original=clip.Frames.ToString("0.###");
            cell.Value=clip.FrameLimit?.ToString()??original;
            cell.ToolTipText="Last frame (original: "+original+"). Clear to restore the original length.";
            cell.Style.ForeColor=clip.FrameLimit.HasValue?Color.LightSkyBlue:Theme.Text;
        }
        void RefreshList()
        {
            var selected=new HashSet<int>(Selected().Select(c=>c.Index));
            grid.Rows.Clear();
            foreach(var clip in clips.Where(c=>c.Name.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0||c.Source.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0)){
                int row=grid.Rows.Add(clip.Name,null,clip.Loop);grid.Rows[row].Tag=clip;
                ShowFrames(grid.Rows[row],clip);
            }
            grid.ClearSelection();
            foreach(DataGridViewRow row in grid.Rows)row.Selected=selected.Contains(((Clip)row.Tag).Index);
            if(grid.SelectedRows.Count==0&&grid.Rows.Count>0)grid.Rows[0].Selected=true;
            details.Text=reader==null?"0 animations":clips.Count+" animations  /  "+reader.Bones.Count+" bones  /  "+(reader.Fps>0?reader.Fps.ToString("0.###"):"Mixed")+" FPS";
            UpdateEnabled();
        }
        async Task OpenDialog()
        {
            using(var dialog=new OpenFileDialog{Title="Open Animations",Filter="Animations|*.fbx;*.anim|FBX animation|*.fbx|Maya animation|*.anim",Multiselect=true,CheckFileExists=true})
                if(dialog.ShowDialog(this)==DialogResult.OK)await LoadFiles(dialog.FileNames);
        }
        public Task LoadFile(string path) { return LoadFiles(new[]{path}); }
        internal async Task LoadFiles(string[] paths)
        {
            if(busy||paths.Length==0)return;
            string label=paths.Length==1?Path.GetFileName(paths[0]):paths.Length+" animation files";
            SetBusy(true);cancellation=new CancellationTokenSource();Log("Loading "+label+"...");
            IAnimationReader candidate=null;
            try{
                if(!string.IsNullOrWhiteSpace(settings.ReferencePath))await Task.Run(()=>ReferenceBfres.Load(settings.ReferencePath));
                candidate=await Task.Run(()=>AnimReader.Open(paths,cancellation.Token));
                cancellation.Token.ThrowIfCancellationRequested();
                var old=reader;reader=candidate;candidate=null;
                old?.Dispose();
                clips.Clear();clips.AddRange(reader.Clips);
                ApplyLoopDefaults();
                search.Clear();fileLabel.Text=label;tips.SetToolTip(fileLabel,paths[0]);
                if(string.IsNullOrWhiteSpace(output.Text))output.Text=Path.Combine(Path.GetDirectoryName(paths[0]),"BFSKA");
                RefreshList();UpdateFilters();
                Log("Loaded "+clips.Count+" animation(s)."+(reader is AnimReader?" No rig in .anim; skeleton-aware compression is off.":""));
            }catch(OperationCanceledException){Log("Loading cancelled.");}
            catch(Exception ex){Error(ex);}
            finally{candidate?.Dispose();cancellation.Dispose();cancellation=null;SetBusy(false);if(closeAfterCancel)Close();}
        }
        void Rename()
        {
            if(busy||Selected().Count!=1)return;var clip=Selected()[0];
            using(var dialog=new Form{Text="Rename Animation",ClientSize=new Size(470,132),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Padding=new Padding(16)}){
                Theme.Form(dialog);var layout=Theme.Table(1,-100);layout.RowCount=2;layout.RowStyles.Clear();layout.RowStyles.Add(new RowStyle(SizeType.Absolute,46));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                var name=Theme.TextBox(clip.Name);layout.Controls.Add(name,0,0);
                var actions=Theme.Flow();var save=Theme.Button("Rename",()=>{
                    try{BfskaWriter.ValidateName(name.Text.Trim());if(clips.Any(c=>c!=clip&&string.Equals(c.Name,name.Text.Trim(),StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("An animation already has this export name.");dialog.DialogResult=DialogResult.OK;}
                    catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Rename",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                },true);
                actions.Controls.Add(save);actions.Controls.Add(Theme.Button("Cancel",()=>dialog.DialogResult=DialogResult.Cancel));layout.Controls.Add(actions,0,1);dialog.Controls.Add(layout);dialog.AcceptButton=save;
                dialog.Shown+=(s,e)=>{name.Focus();name.SelectAll();};
                if(dialog.ShowDialog(this)==DialogResult.OK){clip.Name=name.Text.Trim();RefreshList();}
            }
        }
        void Remove(){if(busy)return;var selection=Selected();foreach(var c in selection)clips.Remove(c);RefreshList();Log(selection.Count+" animations removed from the export list.");}
        void EditSettings()
        {
            Snapshot();using(var dialog=new OptionsDialog(settings))if(dialog.ShowDialog(this)==DialogResult.OK){
                string identity=string.IsNullOrWhiteSpace(dialog.Value.ReferencePath)?null:ReferenceBfres.Load(dialog.Value.ReferencePath).Identity;
                bool applyLoops=dialog.Value.AutoSetLoopFlags&&(!settings.AutoSetLoopFlags||settings.LoopFlagGame!=dialog.Value.LoopFlagGame||identity!=appliedLoopReference);
                settings=dialog.Value;
                if(applyLoops){int matched=ApplyLoopDefaults();RefreshList();Log("Applied loop defaults to "+matched+" matching animations.");}
                SaveSettings();Log("Export settings saved.");
            }
        }
        int ApplyLoopDefaults()
        {
            int matched=ReferenceBfres.ApplyLoops(clips,settings);
            appliedLoopReference=string.IsNullOrWhiteSpace(settings.ReferencePath)?null:ReferenceBfres.Load(settings.ReferencePath).Identity;
            return matched;
        }
        void FilterBones(bool locationOnly)
        {
            if(reader==null||busy)return;
            using(var dialog=new BoneFilterDialog(reader.Bones,locationOnly?settings.ExcludedTranslations:settings.ExcludedBones,locationOnly,
                locationOnly?settings.TranslationPresets:settings.BonePresets,SaveSettings,settings.ExcludedBones))
                if(dialog.ShowDialog(this)==DialogResult.OK){if(locationOnly)settings.ExcludedTranslations=dialog.Excluded;else settings.ExcludedBones=dialog.Excluded;UpdateFilters();SaveSettings();}
        }
        void UpdateFilters()
        {
            bones.Text="Excluded Bones ("+(reader?.Bones.Count(b=>settings.ExcludedBones.Contains(b.Name))??0)+")";
            translations.Text="Excluded Translations ("+(reader?.Bones.Count(b=>!settings.ExcludedBones.Contains(b.Name)&&settings.ExcludedTranslations.Contains(b.Name))??0)+")";
        }
        bool ChooseOutput()
        {
            try{
                string folder=ExplorerDialogs.PickFolder(this,output.Text);
                if(folder==null)return false;
                output.Text=folder;SaveSettings();return true;
            }catch(Exception ex){Error(ex);return false;}
        }
        async Task Export(bool all,bool chooseDestination=false)
        {
            if(busy||reader==null)return;
            var targets=all?clips.ToList():Selected();if(targets.Count==0)return;
            if(!CommitGridEdit())return;
            Snapshot();var exportSettings=settings.Copy();string directory=output.Text.Trim(),singleExportName=null;
            HashSet<string> overwrite;
            try{
                exportSettings.Validate();
                if(chooseDestination&&targets.Count==1){
                    using(var dialog=new SaveFileDialog{Title="Export BFSKA",Filter="BFRES skeletal animation|*.bfska",
                        DefaultExt="bfska",AddExtension=true,OverwritePrompt=false,AutoUpgradeEnabled=true,FileName=targets[0].Name+".bfska",
                        InitialDirectory=Directory.Exists(directory)?directory:""}){
                        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                        directory=Path.GetDirectoryName(dialog.FileName);singleExportName=Path.GetFileNameWithoutExtension(dialog.FileName);
                        output.Text=directory;
                    }
                }else if(chooseDestination||string.IsNullOrWhiteSpace(directory)){
                    if(!ChooseOutput())return;directory=output.Text.Trim();
                }
                directory=Path.GetFullPath(directory);
                foreach(var c in targets)BfskaWriter.ValidateName(singleExportName??c.Name);
                if(targets.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=targets.Count)throw new InvalidDataException("Duplicate export names. Rename the duplicate takes before exporting.");
                overwrite=new HashSet<string>(targets.Select(c=>Path.Combine(directory,(singleExportName??c.Name)+".bfska")).Where(File.Exists),StringComparer.OrdinalIgnoreCase);
                if(overwrite.Count>0&&MessageBox.Show(this,"Replace "+overwrite.Count+" existing BFSKA file(s)?","Confirm Export",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            }catch(Exception ex){Error(ex);return;}
            SaveSettings();SetBusy(true);progress.Style=ProgressBarStyle.Continuous;progress.Maximum=targets.Count;progress.Value=0;
            cancellation=new CancellationTokenSource();var token=cancellation.Token;
            var pending=new List<BfskaWriter.PendingExport>();
            int failed=0;
            try{
                foreach(var clip in targets){
                    token.ThrowIfCancellationRequested();Log("Exporting "+clip.Name+" ("+(pending.Count+failed+1)+"/"+targets.Count+")...");
                    try{
                        var clipSettings=exportSettings.Copy();clipSettings.Loop=clip.Loop;clipSettings.KeepManualLoop=true;
                        var staged=await Task.Run(()=>{
                            var graph=reader.Read(clip,clipSettings,token);
                            if(singleExportName!=null)graph.Name=singleExportName;
                            return BfskaWriter.Prepare(graph,clipSettings,directory,token);
                        });
                        pending.Add(staged);
                        var result=staged.Result;
                        Log(clip.Name+": "+result.SourceKeys+" -> "+result.ExportKeys+" keys, "+(result.Bytes/1024d).ToString("0.0")+" KB");
                    }catch(OperationCanceledException){throw;}
                    catch(Exception ex){Log(clip.Name+": "+ex.Message);failed++;}
                    progress.Value=pending.Count+failed;RefreshList();
                }
                token.ThrowIfCancellationRequested();
                cancel.Enabled=false;
                foreach(var file in pending){
                    try{file.Publish(overwrite.Contains(file.Result.Path));}
                    catch(Exception ex){Log(Path.GetFileName(file.Result.Path)+": "+ex.Message);failed++;}
                }
                Log("Exported "+(targets.Count-failed)+" animation(s)"+(failed>0?"; "+failed+" failed. See Export Log.":"."));
                if(failed>0)MessageBox.Show(this,failed+" animation(s) could not be exported. See Export Log for details. Existing files for failed exports were left unchanged.","Export Results",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }catch(OperationCanceledException){Log("Cancelled. No animations were saved.");}
            finally{
                foreach(var file in pending){
                    try{file.Dispose();}
                    catch(Exception ex){Log("Temporary file cleanup failed: "+ex.Message);}
                }
                cancellation.Dispose();cancellation=null;SetBusy(false);if(closeAfterCancel)Close();
            }
        }
        void ShowLog()
        {
            using(var dialog=new Form{Text="Export Log",ClientSize=new Size(820,480),MinimumSize=new Size(500,300),Padding=new Padding(12)}){
                Theme.Form(dialog);var text=Theme.TextBox(string.Join(Environment.NewLine,log));text.Multiline=true;text.ReadOnly=true;text.ScrollBars=ScrollBars.Both;text.WordWrap=false;dialog.Controls.Add(text);dialog.ShowDialog(this);
            }
        }
        void OnClosing(object sender,FormClosingEventArgs e)
        {
            if(busy){e.Cancel=true;closeAfterCancel=true;cancellation?.Cancel();status.Text="Finishing the current operation before closing...";return;}
            reader?.Dispose();reader=null;
            SaveSettings();
        }
        public void PopulatePreview()
        {
            fileLabel.Text="W.fbx";details.Text="42 animations  /  134 bones  /  30 FPS";
            foreach(var name in new[]{"Take_LR","Wait","Walk","WalkBack","WalkSlow","WeaponDraw","WeaponPutAway","WindReact"})
                clips.Add(new Clip{Index=clips.Count,Name=name,Source="Zelda|"+name,Frames=name=="Wait"?120:48});
            RefreshList();details.Text="42 animations  /  134 bones  /  30 FPS";output.Text=@"C:\Animations\BFSKA";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using BfskaCreator.Core;

namespace BfskaCreator.UI
{
    public sealed class BoneFilterDialog : Form
    {
        readonly List<Bone> bones;
        readonly TreeView tree=new TreeView{Dock=DockStyle.Fill,CheckBoxes=true,BorderStyle=BorderStyle.None,HideSelection=false,
            BackColor=Theme.Surface,ForeColor=Theme.Text,ItemHeight=25};
        readonly TextBox search=Theme.TextBox();
        readonly CheckBox hideExcluded=Theme.Check("Hide excluded bones",true);
        readonly Label count=Theme.Label("",true);
        readonly ComboBox preset=Theme.Combo();
        readonly Dictionary<string,List<string>> presets;
        readonly Action presetsChanged;
        readonly bool locationOnly;
        readonly HashSet<string> excludedBones;
        readonly ImageList checkImages;
        readonly TableLayoutPanel layout;
        readonly TableLayoutPanel presetPanel;
        readonly Button load,update,delete;
        bool updating,expanding;
        public HashSet<string> Excluded { get; }
        public BoneFilterDialog(List<Bone> bones,HashSet<string> excluded,bool locationOnly,
            Dictionary<string,List<string>> presets=null,Action presetsChanged=null,HashSet<string> excludedBones=null)
        {
            this.bones=bones;this.locationOnly=locationOnly;
            this.excludedBones=new HashSet<string>(excludedBones??new HashSet<string>(),StringComparer.Ordinal);
            if(locationOnly){tree.CheckBoxes=false;checkImages=CreateCheckImages();tree.StateImageList=checkImages;}
            this.presets=presets??new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            this.presetsChanged=presetsChanged;
            Excluded=new HashSet<string>(excluded,StringComparer.Ordinal);
            Theme.Form(this);Text=locationOnly?"Exclude Bone Translations":"Exclude Bones";
            ClientSize=new Size(740,660);MinimumSize=new Size(740,520);Padding=new Padding(16);
            layout=Theme.Table(1,-100);layout.RowCount=6;layout.RowStyles.Clear();
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,locationOnly?36:0));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
            Controls.Add(layout);
            var find=Theme.Table(2,80,-100);find.Controls.Add(Theme.Label("Search"),0,0);find.Controls.Add(search,1,0);
            layout.Controls.Add(find,0,0);
            hideExcluded.Margin=new Padding(0,4,8,4);hideExcluded.Visible=locationOnly;layout.Controls.Add(hideExcluded,0,1);
            layout.Controls.Add(tree,0,2);layout.Controls.Add(count,0,3);
            presetPanel=Theme.Table(1,-100);presetPanel.RowCount=2;presetPanel.RowStyles.Clear();
            presetPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,48));presetPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
            var presetRow=Theme.Table(2,80,-100);presetRow.Controls.Add(Theme.Label("Preset"),0,0);presetRow.Controls.Add(preset,1,0);
            presetPanel.Controls.Add(presetRow,0,0);
            var presetActions=Theme.Flow();
            load=Theme.Button("Load",()=>{if(preset.SelectedItem!=null)LoadPreset((string)preset.SelectedItem);});
            update=Theme.Button("Update",()=>{if(preset.SelectedItem!=null)SavePreset((string)preset.SelectedItem);});
            delete=Theme.Button("Delete",()=>{
                if(preset.SelectedItem!=null&&MessageBox.Show(this,"Delete preset '"+preset.SelectedItem+"'?","Delete Preset",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                    DeletePreset((string)preset.SelectedItem);
            });
            presetActions.Controls.Add(load);presetActions.Controls.Add(Theme.Button("Save As",SaveAs));
            presetActions.Controls.Add(update);presetActions.Controls.Add(delete);presetActions.Controls.Add(Theme.Button("Import",ImportPresets));
            presetPanel.Controls.Add(presetActions,0,1);presetPanel.Visible=false;layout.Controls.Add(presetPanel,0,4);
            var buttons=Theme.Flow();
            buttons.Controls.Add(Theme.Button("Presets",()=>ShowPresets(!presetPanel.Visible)));
            buttons.Controls.Add(Theme.Button("Exclude All",()=>{for(int i=0;i<bones.Count;i++)Set(i,true);SyncChecks();}));
            buttons.Controls.Add(Theme.Button("Clear",()=>{ClearEditable();SyncChecks();}));
            buttons.Controls.Add(Theme.Button("Invert",()=>{for(int i=0;i<bones.Count;i++)Set(i,!Excluded.Contains(bones[i].Name));SyncChecks();}));
            buttons.Controls.Add(Theme.Button("Apply",()=>DialogResult=DialogResult.OK,true));
            buttons.Controls.Add(Theme.Button("Cancel",()=>DialogResult=DialogResult.Cancel));
            layout.Controls.Add(buttons,0,5);
            search.TextChanged+=(s,e)=>Rebuild();
            hideExcluded.CheckedChanged+=(s,e)=>Rebuild();
            tree.BeforeCheck+=(s,e)=>{if(!updating&&!CanEdit((int)e.Node.Tag))e.Cancel=true;};
            tree.AfterCheck+=(s,e)=>{if(!updating)SetChecked((int)e.Node.Tag,e.Node.Checked,(ModifierKeys&Keys.Shift)!=0);};
            tree.NodeMouseClick+=(s,e)=>{
                var targets=TreeViewHitTestLocations.Label|(locationOnly?TreeViewHitTestLocations.StateImage:0);
                if(e.Button==MouseButtons.Left&&(tree.HitTest(e.Location).Location&targets)!=0&&CanEdit((int)e.Node.Tag))
                    e.Node.Checked=!e.Node.Checked;
            };
            tree.KeyDown+=(s,e)=>{
                if(locationOnly&&e.KeyCode==Keys.Space){
                    e.Handled=true;e.SuppressKeyPress=true;
                    if(tree.SelectedNode!=null&&CanEdit((int)tree.SelectedNode.Tag))tree.SelectedNode.Checked=!tree.SelectedNode.Checked;
                }
            };
            tree.AfterExpand+=(s,e)=>{
                if(!expanding&&(ModifierKeys&Keys.Control)!=0){expanding=true;e.Node.ExpandAll();expanding=false;}
            };
            tree.AfterCollapse+=(s,e)=>{
                if(!expanding){expanding=true;foreach(TreeNode child in e.Node.Nodes)child.Collapse(false);expanding=false;}
            };
            RefreshPresets();Rebuild();
        }
        internal void ShowPresets(bool visible){presetPanel.Visible=visible;layout.RowStyles[4].Height=visible?102:0;}
        internal void SetChecked(int index,bool value,bool descendants)
        {
            if(!CanEdit(index))return;
            Set(index,value);
            if(descendants)for(int i=0;i<bones.Count;i++){
                int p=bones[i].Parent;while(p>=0&&p!=index)p=bones[p].Parent;if(p==index)Set(i,value);
            }
            SyncChecks();
        }
        bool CanEdit(int index){return !locationOnly||!hideExcluded.Checked||!excludedBones.Contains(bones[index].Name);}
        void Set(int i,bool value){if(!CanEdit(i))return;if(value)Excluded.Add(bones[i].Name);else Excluded.Remove(bones[i].Name);}
        void ClearEditable()
        {
            if(!locationOnly)Excluded.Clear();else for(int i=0;i<bones.Count;i++)Set(i,false);
        }
        static ImageList CreateCheckImages()
        {
            var images=new ImageList{ImageSize=new Size(20,20),ColorDepth=ColorDepth.Depth32Bit};
            foreach(var state in new[]{CheckBoxState.UncheckedNormal,CheckBoxState.CheckedNormal,CheckBoxState.CheckedDisabled})
                using(var bitmap=new Bitmap(20,20)){
                    using(var graphics=Graphics.FromImage(bitmap)){
                        graphics.Clear(Theme.Surface);var size=CheckBoxRenderer.GetGlyphSize(graphics,state);
                        CheckBoxRenderer.DrawCheckBox(graphics,new Point((20-size.Width)/2,(20-size.Height)/2),state);
                    }
                    images.Images.Add(bitmap);
                    // Materialize the native copy before disposing the source bitmap.
                    var handle=images.Handle;
                }
            return images;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){tree.StateImageList=null;checkImages?.Dispose();}
            base.Dispose(disposing);
        }
        IEnumerable<TreeNode> Walk(TreeNodeCollection nodes){foreach(TreeNode n in nodes){yield return n;foreach(var child in Walk(n.Nodes))yield return child;}}
        void SyncChecks()
        {
            updating=true;
            foreach(var n in Walk(tree.Nodes)){
                bool editable=CanEdit((int)n.Tag);
                n.Checked=editable&&Excluded.Contains(bones[(int)n.Tag].Name);
                if(locationOnly)n.StateImageIndex=editable?(n.Checked?1:0):2;
            }
            updating=false;
            var available=bones.Where((b,i)=>CanEdit(i)).ToList();
            count.Text=available.Count(b=>Excluded.Contains(b.Name))+" of "+available.Count+" bones excluded";
        }
        internal void LoadPreset(string name)
        {
            var names=new HashSet<string>(presets[name],StringComparer.Ordinal);
            ClearEditable();for(int i=0;i<bones.Count;i++)if(names.Contains(bones[i].Name))Set(i,true);
            SyncChecks();
        }
        internal void SavePreset(string name)
        {
            presets[name]=bones.Where((b,i)=>CanEdit(i)&&Excluded.Contains(b.Name)).Select(b=>b.Name).ToList();
            RefreshPresets(name);presetsChanged?.Invoke();
        }
        internal void DeletePreset(string name){presets.Remove(name);RefreshPresets();presetsChanged?.Invoke();}
        void RefreshPresets(string selected=null)
        {
            selected=selected??preset.SelectedItem as string;
            preset.Items.Clear();preset.Items.AddRange(presets.Keys.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            if(selected!=null&&preset.Items.Contains(selected))preset.SelectedItem=selected;else if(preset.Items.Count>0)preset.SelectedIndex=0;
            preset.Enabled=load.Enabled=update.Enabled=delete.Enabled=preset.Items.Count>0;
        }
        void SaveAs()
        {
            using(var dialog=new Form{Text="Save Preset",ClientSize=new Size(420,132),FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false,Padding=new Padding(16)}){
                Theme.Form(dialog);var table=Theme.Table(1,-100);table.RowCount=2;table.RowStyles.Clear();
                table.RowStyles.Add(new RowStyle(SizeType.Absolute,46));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                var name=Theme.TextBox();table.Controls.Add(name,0,0);var buttons=Theme.Flow();
                var save=Theme.Button("Save",()=>{
                    string text=name.Text.Trim();if(text.Length==0)return;
                    if(presets.ContainsKey(text)&&MessageBox.Show(dialog,"Overwrite preset '"+text+"'?","Save Preset",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                    SavePreset(text);dialog.DialogResult=DialogResult.OK;
                },true);
                buttons.Controls.Add(save);buttons.Controls.Add(Theme.Button("Cancel",()=>dialog.DialogResult=DialogResult.Cancel));
                table.Controls.Add(buttons,0,1);dialog.Controls.Add(table);dialog.AcceptButton=save;
                dialog.Shown+=(s,e)=>name.Focus();dialog.ShowDialog(this);
            }
        }
        void ImportPresets()
        {
            using(var dialog=new OpenFileDialog{Title="Import Anim Creator Presets",Filter="Creator settings / presets|*.json",AutoUpgradeEnabled=true})
                if(dialog.ShowDialog(this)==DialogResult.OK)try{
                    var imported=BonePresets.Read(dialog.FileName,locationOnly);
                    if(imported.Keys.Any(presets.ContainsKey)&&MessageBox.Show(this,"Replace presets with matching names?","Import Presets",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                    foreach(var entry in imported)presets[entry.Key]=entry.Value;
                    RefreshPresets();presetsChanged?.Invoke();
                }catch(Exception ex){MessageBox.Show(this,ex.Message,"Import Presets",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        }
        void Rebuild()
        {
            var expanded=new HashSet<int>(Walk(tree.Nodes).Where(n=>n.IsExpanded).Select(n=>(int)n.Tag));
            updating=true;tree.BeginUpdate();tree.Nodes.Clear();
            var nodes=new Dictionary<int,TreeNode>();string query=search.Text.Trim();
            var visible=new HashSet<int>();
            for(int i=0;i<bones.Count;i++)if(CanEdit(i)&&bones[i].Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0){int p=i;while(p>=0){visible.Add(p);p=bones[p].Parent;}}
            for(int i=0;i<bones.Count;i++)if(visible.Contains(i)){
                var n=new TreeNode(bones[i].Name){Tag=i,Checked=CanEdit(i)&&Excluded.Contains(bones[i].Name),ForeColor=CanEdit(i)?Theme.Text:Theme.Muted};nodes.Add(i,n);
            }
            for(int i=0;i<bones.Count;i++)if(nodes.TryGetValue(i,out var n)){
                if(bones[i].Parent>=0&&nodes.ContainsKey(bones[i].Parent))nodes[bones[i].Parent].Nodes.Add(n);else tree.Nodes.Add(n);
            }
            expanding=true;
            if(query.Length>0)tree.ExpandAll();else foreach(var pair in nodes)if(expanded.Contains(pair.Key))pair.Value.Expand();
            expanding=false;tree.EndUpdate();updating=false;SyncChecks();
        }
    }
}

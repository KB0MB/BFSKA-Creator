using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using BfskaCreator.Core;

namespace BfskaCreator.UI
{
    public sealed class OptionsDialog : Form
    {
        internal const string ReferenceFilter="BFRES - Switch / BOTW Wii U (including Zstandard)|*.bfres;*.sbfres;*.zs;*.zstd;*.zst";
        public Settings Value { get; private set; }
        readonly ComboBox version=Theme.Combo();
        readonly int[] versions={10,9,8,5,4};
        readonly TextBox reference=Theme.TextBox();
        readonly CheckBox autoLoops=Theme.Check("Auto-set existing loop flags");
        readonly CheckBox deduplicate=Theme.Check("Deduplicate frame tables (TOTK)");
        uint? referenceVersion;
        readonly CheckBox autoUserData=Theme.Check("Auto-assign existing User Data (BOTW)");
        readonly NumericUpDown rotation=Number(.003m),translation=Number(.0001m),scale=Number(.00001m),unit=Number(1);
        static NumericUpDown Number(decimal value)
        {
            return new NumericUpDown{DecimalPlaces=6,Minimum=.000001m,Maximum=100000,Increment=.001m,Value=value,
                BackColor=Theme.Field,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,Dock=DockStyle.Fill,Margin=new Padding(0,8,8,8)};
        }
        public OptionsDialog(Settings settings)
        {
            Value=settings.Copy();Theme.Form(this);Text="Export Settings";ClientSize=new Size(800,556);MinimumSize=new Size(780,596);
            MaximizeBox=false;MinimizeBox=false;Padding=new Padding(20);
            var layout=Theme.Table(2,250,-100);layout.RowCount=11;layout.RowStyles.Clear();
            for(int i=0;i<10;i++)layout.RowStyles.Add(new RowStyle(SizeType.Absolute,i<6?48:36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(layout);
            version.Items.AddRange(new object[]{"Switch v10 (TOTK)","Switch v9","Switch v8","Switch v5.0.3 (BOTW)","Wii U v4.5.0.3 (BOTW)"});version.SelectedIndex=Array.IndexOf(versions,settings.Version);
            reference.Text=settings.ReferencePath;
            reference.ReadOnly=true;
            reference.TextChanged+=(s,e)=>UpdateVersion();
            UpdateVersion();
            var refRow=Theme.Table(3,-100,110,110);
            refRow.Controls.Add(reference,0,0);
            refRow.Controls.Add(Theme.Button("Browse",()=>{
                using(var dialog=new OpenFileDialog{Title="Select Reference BFRES",Filter=ReferenceFilter,CheckFileExists=true})if(dialog.ShowDialog(this)==DialogResult.OK){
                    try{ReferenceBfres.Load(dialog.FileName);reference.Text=dialog.FileName;autoLoops.Checked=true;autoUserData.Checked=true;}
                    catch(Exception ex){MessageBox.Show(this,ex.Message,"Reference BFRES",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                }
            }),1,0);
            var clear=Theme.Button("Clear",()=>reference.Clear());clear.MinimumSize=new Size(60,34);refRow.Controls.Add(clear,2,0);
            rotation.Value=(decimal)settings.RotationTolerance;translation.Value=(decimal)settings.TranslationTolerance;scale.Value=(decimal)settings.ScaleTolerance;unit.Value=(decimal)settings.TranslationScale;
            string[] labels={"BFSKA version","Reference BFRES (optional)","Rotation error (degrees)","Translation error (units)","Scale error","Translation multiplier"};
            Control[] controls={version,refRow,rotation,translation,scale,unit};
            for(int i=0;i<labels.Length;i++){layout.Controls.Add(Theme.Label(labels[i]),0,i);layout.Controls.Add(controls[i],1,i);}
            var hint=Theme.Label("Reference metadata matches export names. Loop checkboxes remain editable.",true);
            layout.Controls.Add(hint,0,6);layout.SetColumnSpan(hint,2);
            foreach(var option in new[]{autoLoops,autoUserData,deduplicate}){
                option.Margin=Padding.Empty;
                option.Anchor=AnchorStyles.Left;
            }
            autoLoops.Checked=settings.AutoSetLoopFlags;
            version.SelectedIndexChanged+=(s,e)=>UpdateLoopLabel();
            UpdateLoopLabel();
            layout.Controls.Add(autoLoops,0,7);layout.SetColumnSpan(autoLoops,2);
            autoUserData.Checked=settings.AutoAssignUserData;
            layout.Controls.Add(autoUserData,0,8);layout.SetColumnSpan(autoUserData,2);
            deduplicate.Checked=settings.DeduplicateTotkFrames;
            layout.Controls.Add(deduplicate,0,9);layout.SetColumnSpan(deduplicate,2);
            var actions=Theme.Flow();actions.FlowDirection=FlowDirection.RightToLeft;
            actions.Controls.Add(Theme.Button("Save",Save,true));
            actions.Controls.Add(Theme.Button("Cancel",()=>DialogResult=DialogResult.Cancel));
            layout.Controls.Add(actions,0,10);layout.SetColumnSpan(actions,2);
        }
        void UpdateLoopLabel()
        {
            int selected=version.SelectedIndex<0?0:versions[version.SelectedIndex];
            deduplicate.Enabled=referenceVersion.HasValue?referenceVersion.Value==BfskaWriter.TotkVersion:selected==10;
            if(!string.IsNullOrWhiteSpace(reference.Text)){
                autoLoops.Enabled=true;autoLoops.Text="Auto-set existing loop flags (reference BFRES)";
                autoUserData.Text="Auto-assign existing User Data (reference BFRES)";return;
            }
            autoUserData.Text="Auto-assign existing User Data (BOTW)";
            autoLoops.Enabled=selected==4||selected==5||selected==10;
            autoLoops.Text=selected==4||selected==5?"Auto-set existing loop flags (BOTW)":
                selected==10?"Auto-set existing loop flags (TOTK)":"Auto-set existing loop flags (no catalogue for this version)";
        }
        void UpdateVersion()
        {
            version.Enabled=string.IsNullOrWhiteSpace(reference.Text);
            referenceVersion=null;
            if(!version.Enabled){
                try{
                    var loaded=ReferenceBfres.Load(reference.Text.Trim());
                    referenceVersion=loaded.Version;
                    version.SelectedIndex=Array.IndexOf(versions,loaded.Profile);
                }
                catch{ /* Save reports an invalid reference without interrupting path entry. */ }
            }
            UpdateLoopLabel();
        }
        void Save()
        {
            try {
                if(!string.IsNullOrWhiteSpace(reference.Text)){
                    var loaded=ReferenceBfres.Load(reference.Text.Trim());
                    version.SelectedIndex=Array.IndexOf(versions,loaded.Profile);
                }
                Value.Version=versions[version.SelectedIndex];Value.ReferencePath=reference.Text.Trim();
                Value.RotationTolerance=(double)rotation.Value;Value.TranslationTolerance=(double)translation.Value;
                Value.ScaleTolerance=(double)scale.Value;Value.TranslationScale=(double)unit.Value;
                Value.AutoSetLoopFlags=autoLoops.Checked;
                Value.AutoAssignUserData=autoUserData.Checked;
                Value.DeduplicateTotkFrames=deduplicate.Checked;
                Value.Validate();DialogResult=DialogResult.OK;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Settings",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
    }
}

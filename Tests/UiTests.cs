using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BfskaCreator.Core;
using BfskaCreator.UI;

namespace BfskaCreator.Tests
{
    public static class UiTests
    {
        static void Capture(Form form,string path)
        {
            form.Show();form.PerformLayout();Application.DoEvents();
            using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(path);}
            foreach(var control in Descendants(form)){
                if(control is Button && control.Visible && control.Parent is FlowLayoutPanel &&
                    control.Right>control.Parent.ClientSize.Width+1)
                    throw new Exception("Clipped button: "+control.Text);
                if(control.Visible&&control.Dock==DockStyle.Fill&&control.Bottom>control.Parent.ClientSize.Height+1)
                    throw new Exception("Clipped docked control: "+control.GetType().Name+" "+control.Text);
                if(control.Visible&&(control is Button||control is CheckBox)&&control.Bottom>control.Parent.ClientSize.Height+1)
                    throw new Exception("Clipped interactive control: "+control.Text);
                if(form is OptionsDialog&&control.Visible&&control is CheckBox&&control.Height<control.PreferredSize.Height)
                    throw new Exception("Clipped export option label: "+control.Text);
            }
        }
        static IEnumerable<Control> Descendants(Control parent)
        {
            foreach(Control child in parent.Controls){yield return child;foreach(var nested in Descendants(child))yield return nested;}
        }
        public static int Run(string directory,string fbx)
        {
            Directory.CreateDirectory(directory);
            int result=0;
            using(var main=new MainForm(true)){
                main.Shown+=async(s,e)=>{
                    try{
                        if(fbx!=null){
                            var preferences=(Settings)typeof(MainForm).GetField("settings",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(main);
                            preferences.AutoSetLoopFlags=true;
                            await main.LoadFile(fbx);
                        }else main.PopulatePreview();
                        ExplorerDialogs.ValidateFolderDialog();
                        var clean=Descendants(main).OfType<CheckBox>().Single(c=>c.Text=="Clean curves");
                        var adaptive=Descendants(main).OfType<CheckBox>().Single(c=>c.Text=="Skeleton-aware compression");
                        if(!adaptive.Checked||!adaptive.Enabled)throw new Exception("Skeleton-aware mode should be on by default.");
                        clean.Checked=false;
                        if(adaptive.Enabled)throw new Exception("Skeleton-aware mode requires cleaning.");
                        clean.Checked=true;
                        if(!adaptive.Enabled)throw new Exception("Skeleton-aware mode did not re-enable.");
                        var grid=Descendants(main).OfType<DataGridView>().Single();
                        if(grid.Columns.Count!=3||grid.Columns.Contains("Source")||grid.Columns.Contains("Status")||grid.AllowUserToResizeColumns||grid.AllowUserToOrderColumns)
                            throw new Exception("Animation table must contain only fixed name/frame/loop columns.");
                        if(fbx!=null){
                            var loaded=grid.Rows.Cast<DataGridViewRow>().Select(r=>(Clip)r.Tag).ToList();
                            if(!loaded.Any(c=>c.Loop)||loaded.Any(c=>c.Loop!=PlayerLoopFlags.Contains(c.Name)))
                                throw new Exception("FBX load did not apply native loop flags.");
                        }
                        bool manualLoop=!((Clip)grid.Rows[0].Tag).Loop;
                        bool secondLoop=((Clip)grid.Rows[1].Tag).Loop;
                        grid.Rows[0].Cells["Loop"].Value=manualLoop;
                        if(((Clip)grid.Rows[0].Tag).Loop!=manualLoop)throw new Exception("Loop checkbox did not update its animation.");
                        var mainSearch=Descendants(main).OfType<TextBox>().First();
                        if(fbx==null){
                            var first=(Clip)grid.Rows[0].Tag;
                            grid.Focus();
                            grid.CurrentCell=grid.Rows[0].Cells["Frames"];
                            grid.BeginEdit(true);
                            var input=(TextBox)grid.EditingControl;
                            foreach(string invalid in new[]{"-1","49","1.5","invalid"}){
                                input.Text=invalid;
                                if(main.CommitGridEdit()||first.FrameLimit.HasValue)throw new Exception("Invalid frame limit accepted: "+invalid);
                            }
                            input.Text="47";
                            if(!main.CommitGridEdit()||first.FrameLimit!=47)throw new Exception("Frame edit was not committed.");
                            mainSearch.Text="Wait";mainSearch.Clear();
                            if(Convert.ToString(grid.Rows[0].Cells["Frames"].Value)!="47"||((Clip)grid.Rows[1].Tag).FrameLimit.HasValue)
                                throw new Exception("Frame limits must persist per clip through filtering.");
                            grid.CurrentCell=grid.Rows[0].Cells["Frames"];
                            grid.BeginEdit(true);
                            grid.EditingControl.Text="12";grid.CancelEdit();
                            if(first.FrameLimit!=47)throw new Exception("Cancelled frame edit changed the limit.");
                            grid.BeginEdit(true);
                            grid.EditingControl.Text="0";
                            grid.CurrentCell=grid.Rows[1].Cells["Name"];
                            if(first.FrameLimit!=0)throw new Exception("Leaving a frame cell did not commit the edit.");
                            grid.CurrentCell=grid.Rows[0].Cells["Frames"];
                            grid.BeginEdit(true);
                            grid.EditingControl.Text="";
                            if(!grid.EndEdit()||first.FrameLimit.HasValue||Convert.ToString(grid.CurrentCell.Value)!="48")
                                throw new Exception("Clearing the frame limit did not restore the take.");
                        }
                        mainSearch.Text=((Clip)grid.Rows[0].Tag).Name;mainSearch.Clear();
                        if(((Clip)grid.Rows[0].Tag).Loop!=manualLoop||Convert.ToBoolean(grid.Rows[1].Cells["Loop"].Value)!=secondLoop)
                            throw new Exception("Loop must persist per animation across filtering.");
                        Capture(main,Path.Combine(directory,"main.png"));
                        main.Size=main.MinimumSize;
                        Capture(main,Path.Combine(directory,"main-small.png"));
                        using(var settings=new OptionsDialog(new Settings())){
                            Capture(settings,Path.Combine(directory,"settings.png"));
                            var autoLoop=Descendants(settings).OfType<CheckBox>().Single(c=>c.Text=="Auto-set existing loop flags (TOTK)");
                            if(autoLoop.Checked)throw new Exception("Auto-loop must be opt-in.");
                            autoLoop.Checked=true;
                            var autoUserData=Descendants(settings).OfType<CheckBox>().Single(c=>c.Text=="Auto-assign existing User Data (BOTW)");
                            if(autoUserData.Checked)throw new Exception("User Data assignment must be opt-in.");
                            autoUserData.Checked=true;
                            var version=Descendants(settings).OfType<ComboBox>().Single();
                            var sharing=Descendants(settings).OfType<CheckBox>().Single(c=>c.Text=="Deduplicate frame tables (TOTK)");
                            if(!sharing.Checked||!sharing.Enabled)throw new Exception("TOTK frame sharing must default on.");
                            version.SelectedIndex=3;
                            if(sharing.Enabled)throw new Exception("BOTW must not enable frame sharing.");
                            if(autoLoop.Text!="Auto-set existing loop flags (BOTW)"||!autoLoop.Enabled)throw new Exception("BOTW loop label/profile mismatch.");
                            version.SelectedIndex=4;
                            if(!version.Text.Contains("Wii U")||!autoLoop.Enabled||autoLoop.Text!="Auto-set existing loop flags (BOTW)")throw new Exception("Wii U profile is missing BOTW loop defaults.");
                            Capture(settings,Path.Combine(directory,"settings-wiiu.png"));
                            version.SelectedIndex=1;
                            if(autoLoop.Enabled)throw new Exception("Unknown version must not guess a loop catalogue.");
                            version.SelectedIndex=0;
                            if(!sharing.Enabled||!sharing.Checked)throw new Exception("Lost TOTK frame sharing preference.");
                            sharing.Checked=false;
                            if(autoLoop.Text!="Auto-set existing loop flags (TOTK)"||!autoLoop.Enabled)throw new Exception("TOTK loop label/profile mismatch.");
                            typeof(OptionsDialog).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
                            if(settings.DialogResult!=DialogResult.OK||!settings.Value.AutoSetLoopFlags)throw new Exception("Auto-loop setting did not save.");
                            if(!settings.Value.AutoAssignUserData)throw new Exception("User Data assignment did not save.");
                            if(settings.Value.DeduplicateTotkFrames)throw new Exception("Frame sharing opt-out did not save.");
                            settings.Close();
                        }
                        string reference=ReferenceTests.Create(directory,8);
                        if(!OptionsDialog.ReferenceFilter.Contains("*.zs"))throw new Exception("Compressed references are hidden from the picker.");
                        File.WriteAllBytes(reference+".zs",ZstandardTests.Compress(File.ReadAllBytes(reference)));
                        reference+=".zs";
                        using(var settings=new OptionsDialog(new Settings{ReferencePath=reference,AutoSetLoopFlags=true,AutoAssignUserData=true})){
                            Capture(settings,Path.Combine(directory,"settings-reference.png"));
                            var version=Descendants(settings).OfType<ComboBox>().Single();
                            var loop=Descendants(settings).OfType<CheckBox>().Single(c=>c.Text=="Auto-set existing loop flags (reference BFRES)");
                            var user=Descendants(settings).OfType<CheckBox>().Single(c=>c.Text=="Auto-assign existing User Data (reference BFRES)");
                            if(version.Enabled||version.SelectedIndex!=2||!loop.Enabled||!loop.Checked||!user.Checked)throw new Exception("Reference BFRES controls did not override the catalogue source.");
                            typeof(OptionsDialog).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
                            if(settings.Value.ReferencePath!=reference||settings.Value.Version!=8)throw new Exception("Reference BFRES settings did not save.");
                            settings.Close();
                        }
                        using(var settings=new OptionsDialog(new Settings{Version=4})){
                            typeof(OptionsDialog).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
                            if(settings.Value.Version!=4)throw new Exception("Wii U output profile did not persist.");
                        }
                        string wiiuReference=WiiUTests.CreateReference(directory);
                        using(var settings=new OptionsDialog(new Settings{ReferencePath=wiiuReference,AutoAssignUserData=true,AutoSetLoopFlags=true})){
                            Capture(settings,Path.Combine(directory,"settings-wiiu-reference.png"));
                            var version=Descendants(settings).OfType<ComboBox>().Single();
                            if(version.Enabled||version.SelectedIndex!=4)throw new Exception("Wii U reference must select native output.");
                            typeof(OptionsDialog).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(settings,null);
                            if(settings.Value.Version!=4)throw new Exception("Wii U reference profile did not save.");
                        }
                        var referenceSettings=(Settings)typeof(MainForm).GetField("settings",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(main);
                        referenceSettings.ReferencePath=reference;referenceSettings.AutoSetLoopFlags=true;
                        ((Clip)grid.Rows[0].Tag).Name="Loop";((Clip)grid.Rows[0].Tag).Loop=false;
                        ((Clip)grid.Rows[1].Tag).Name="Stop";((Clip)grid.Rows[1].Tag).Loop=true;
                        typeof(MainForm).GetMethod("ApplyLoopDefaults",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(main,null);
                        if(!((Clip)grid.Rows[0].Tag).Loop||((Clip)grid.Rows[1].Tag).Loop)throw new Exception("Reference BFRES loop defaults were not applied to the list.");
                        var bones=new List<Bone>{new Bone{Name="Root",Parent=-1},new Bone{Name="Spine",Parent=0},new Bone{Name="Head",Parent=1},new Bone{Name="Hair",Parent=2}};
                        var presets=new Dictionary<string,List<string>>();int presetChanges=0;
                        using(var filter=new BoneFilterDialog(bones,new HashSet<string>(),false,presets,()=>presetChanges++)){
                            Capture(filter,Path.Combine(directory,"bones.png"));
                            var tree=Descendants(filter).OfType<TreeView>().Single();
                            tree.Nodes[0].Nodes[0].Checked=true;
                            if(!filter.Excluded.SetEquals(new[]{"Spine"}))throw new Exception("Normal click changed child bones.");
                            filter.SetChecked(1,true,true);
                            if(!filter.Excluded.SetEquals(new[]{"Spine","Head","Hair"}))throw new Exception("Shift-click descendant selection failed.");
                            filter.SavePreset("Upper body");
                            filter.SetChecked(1,false,true);
                            if(filter.Excluded.Count!=0)throw new Exception("Shift-click did not clear child bones.");
                            filter.LoadPreset("Upper body");
                            if(!filter.Excluded.SetEquals(new[]{"Spine","Head","Hair"}))throw new Exception("Loading a preset failed.");
                            filter.ShowPresets(true);Capture(filter,Path.Combine(directory,"presets.png"));
                            filter.DeletePreset("Upper body");
                            if(presets.Count!=0||presetChanges!=2)throw new Exception("Preset save/delete persistence callback failed.");
                            var search=Descendants(filter).OfType<TextBox>().Single();search.Text="Hair";
                            if(tree.GetNodeCount(true)!=4)throw new Exception("Search must retain bone ancestors.");
                            filter.Close();
                        }
                        BoneFilterUiTests.Run(directory,Capture);
                        referenceSettings.ReferencePath="";
                        var batch=Directory.CreateDirectory(Path.Combine(directory,Guid.NewGuid().ToString("N"))).FullName;
                        var fields=BindingFlags.Instance|BindingFlags.NonPublic;
                        var destination=(TextBox)typeof(MainForm).GetField("output",fields).GetValue(main);
                        destination.Text=batch;
                        await main.LoadFiles(AnimTests.Fixtures(batch));
                        if(grid.Rows.Count!=2||adaptive.Enabled)throw new Exception("Incorrect .anim import UI.");
                        var status=(Label)typeof(MainForm).GetField("status",fields).GetValue(main);
                        var cancel=Descendants(main).OfType<Button>().Single(b=>b.Text=="Cancel");
                        var export=typeof(MainForm).GetMethod("Export",fields);
                        foreach(string at in new[]{"Baked:","Graph:"}){
                            EventHandler cancelAfter=(sender,args)=>{if(status.Text.StartsWith(at))cancel.PerformClick();};
                            status.TextChanged+=cancelAfter;
                            await (System.Threading.Tasks.Task)export.Invoke(main,new object[]{true,false});
                            status.TextChanged-=cancelAfter;
                            if(!status.Text.StartsWith("Cancelled.")||Directory.GetFiles(batch).Length!=2)
                                throw new Exception("Cancelled batch left files behind: "+status.Text);
                        }
                        await (System.Threading.Tasks.Task)export.Invoke(main,new object[]{true,false});
                        if(Directory.GetFiles(batch,"*.bfska").Length!=2)throw new Exception("Retry after cancellation failed.");
                        File.WriteAllText(Path.Combine(directory,"ui-test.log"),"PASS: standard folder-dialog COM options, fixed animation columns, per-animation loop persistence, normal/Shift bone selection, presets, search, settings, minimum-size layouts and exclusion-aware translation trees (disabled ancestors, mouse/keyboard, bulk/preset actions, empty trees and restored selections).");
                    }catch(Exception ex){File.WriteAllText(Path.Combine(directory,"ui-test.log"),ex.ToString());result=1;}
                    finally{main.Close();}
                };
                Application.Run(main);
            }
            return result;
        }
    }
}

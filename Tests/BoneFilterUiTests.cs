using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BfskaCreator.Core;
using BfskaCreator.UI;

namespace BfskaCreator.Tests
{
    internal static class BoneFilterUiTests
    {
        static IEnumerable<Control> Controls(Control parent)
        {
            foreach(Control c in parent.Controls){yield return c;foreach(var child in Controls(c))yield return child;}
        }
        static IEnumerable<TreeNode> Nodes(TreeNodeCollection nodes)
        {
            foreach(TreeNode n in nodes){yield return n;foreach(var child in Nodes(n.Nodes))yield return child;}
        }
        static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
        static void Button(Form form,string text){Controls(form).OfType<Button>().Single(b=>b.Text==text).PerformClick();}
        internal static void Run(string directory,Action<Form,string> capture)
        {
            var bones=new List<Bone>{new Bone{Name="Root",Parent=-1},new Bone{Name="Spine",Parent=0},
                new Bone{Name="Head",Parent=1},new Bone{Name="Hair",Parent=2},new Bone{Name="Assist",Parent=0},
                new Bone{Name="AssistTip",Parent=4},new Bone{Name="Hand",Parent=0}};
            var excluded=new HashSet<string>{"Spine","Hair","Assist","AssistTip"};
            var translations=new HashSet<string>{"Head","Hair"};
            var presets=new Dictionary<string,List<string>>{{"All",bones.Select(b=>b.Name).ToList()}};
            using(var dialog=new BoneFilterDialog(bones,translations,true,presets,null,excluded)){
                dialog.Show();Application.DoEvents();var tree=Controls(dialog).OfType<TreeView>().Single();
                var hide=Controls(dialog).OfType<CheckBox>().Single(c=>c.Text=="Hide excluded bones");
                Check(hide.Checked,"Hide excluded bones must default to checked.");
                tree.ExpandAll();Application.DoEvents();
                var nodes=Nodes(tree.Nodes).ToDictionary(n=>n.Text);
                Check(nodes.Keys.OrderBy(x=>x).SequenceEqual(new[]{"Root","Spine","Head","Hand"}.OrderBy(x=>x)),"Fully excluded branches must be hidden, ancestors of available bones retained.");
                Check(nodes["Head"].Parent==nodes["Spine"]&&nodes["Spine"].Parent==nodes["Root"],"Filtered translation tree lost its hierarchy.");
                Check(nodes["Spine"].StateImageIndex==2&&nodes["Spine"].ForeColor==Theme.Muted,"Excluded ancestor needs a disabled checkbox and muted label.");
                Check(nodes["Head"].StateImageIndex==1&&nodes["Hand"].StateImageIndex==0,"Available child checkboxes must reflect translation settings.");
                capture(dialog,Path.Combine(directory,"location-bones.png"));
                nodes["Spine"].Checked=true;dialog.SetChecked(1,true,true);
                Check(dialog.Excluded.SetEquals(new[]{"Head","Hair"}),"Disabled ancestor changed translation exclusions.");
                tree.SelectedNode=nodes["Spine"];
                typeof(TreeView).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(tree,new object[]{new KeyEventArgs(Keys.Space)});
                Check(dialog.Excluded.SetEquals(new[]{"Head","Hair"}),"Space toggled an unavailable ancestor.");
                tree.SelectedNode=nodes["Head"];
                typeof(TreeView).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(tree,new object[]{new KeyEventArgs(Keys.Space)});
                Check(!dialog.Excluded.Contains("Head")&&nodes["Head"].StateImageIndex==0,"Space did not toggle an available translation bone.");
                Application.DoEvents();
                var point=new System.Drawing.Point(nodes["Head"].Bounds.Left-10,nodes["Head"].Bounds.Top+nodes["Head"].Bounds.Height/2);
                Check((tree.HitTest(point).Location&TreeViewHitTestLocations.StateImage)!=0,"Checkbox click target is misplaced.");
                typeof(TreeView).GetMethod("OnNodeMouseClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(tree,new object[]{new TreeNodeMouseClickEventArgs(nodes["Head"],MouseButtons.Left,1,point.X,point.Y)});
                Check(dialog.Excluded.Contains("Head")&&nodes["Head"].StateImageIndex==1,"Translation checkbox click did not update its value.");
                nodes["Spine"].Collapse();nodes["Spine"].Expand();
                Check(nodes["Spine"].IsExpanded,"Disabled ancestor must remain expandable.");
                dialog.SetChecked(0,true,true);
                Check(dialog.Excluded.SetEquals(new[]{"Root","Head","Hand","Hair"}),"Shift selection must skip excluded parents but reach available descendants.");
                Button(dialog,"Clear");Check(dialog.Excluded.SetEquals(new[]{"Hair"}),"Clear altered hidden translation preferences.");
                Button(dialog,"Exclude All");Check(dialog.Excluded.SetEquals(new[]{"Root","Head","Hand","Hair"}),"Exclude All included unavailable bones.");
                Button(dialog,"Invert");Check(dialog.Excluded.SetEquals(new[]{"Hair"}),"Invert changed unavailable bones.");
                dialog.LoadPreset("All");Check(dialog.Excluded.SetEquals(new[]{"Root","Head","Hand","Hair"}),"Preset load included unavailable bones.");
                dialog.SavePreset("Available");Check(presets["Available"].ToHashSet().SetEquals(new[]{"Root","Head","Hand"}),"Translation preset stored unavailable ancestors.");
                var search=Controls(dialog).OfType<TextBox>().Single();search.Text="Head";
                Check(tree.GetNodeCount(true)==3&&Nodes(tree.Nodes).Single(n=>n.Text=="Spine").StateImageIndex==2,"Search lost the disabled ancestor or eligible child.");
                search.Text="Assist";Check(tree.GetNodeCount(true)==0,"Search revealed an excluded branch.");
                search.Clear();Check(tree.GetNodeCount(true)==4,"Clearing search did not restore eligible bones.");
                Check(Controls(dialog).OfType<Label>().Any(l=>l.Text=="3 of 3 bones excluded"),"Count included hierarchy-only bones.");
                Check(translations.SetEquals(new[]{"Head","Hair"})&&excluded.SetEquals(new[]{"Spine","Hair","Assist","AssistTip"}),"Dialog mutated input preferences before Apply.");
                hide.Checked=false;
                Check(tree.GetNodeCount(true)==bones.Count&&Nodes(tree.Nodes).All(n=>n.StateImageIndex!=2),"Disabling the filter must restore all editable bones.");
                var spine=Nodes(tree.Nodes).Single(n=>n.Text=="Spine");spine.Checked=true;
                Check(dialog.Excluded.Contains("Spine"),"An unfiltered bone could not be edited.");
                hide.Checked=true;
                Check(tree.GetNodeCount(true)==4&&Nodes(tree.Nodes).Single(n=>n.Text=="Spine").StateImageIndex==2,"Re-enabling the filter must restore disabled ancestors.");
                hide.Checked=false;
                Check(Nodes(tree.Nodes).Single(n=>n.Text=="Spine").Checked,"Changing visibility lost the translation selection.");
                hide.Checked=true;
                dialog.ShowPresets(true);capture(dialog,Path.Combine(directory,"location-presets.png"));
                dialog.Close();
            }
            using(var all=new BoneFilterDialog(bones,new HashSet<string>(),true,null,null,new HashSet<string>(bones.Select(b=>b.Name)))){
                all.Show();Application.DoEvents();Check(Controls(all).OfType<TreeView>().Single().GetNodeCount(true)==0,"All-excluded skeleton must produce an empty translation tree.");
                Button(all,"Exclude All");Check(all.Excluded.Count==0,"Empty translation tree added hidden data.");all.Close();
            }
            using(var restored=new BoneFilterDialog(bones,translations,true,null,null,new HashSet<string>())){
                restored.Show();Application.DoEvents();var tree=Controls(restored).OfType<TreeView>().Single();
                Check(tree.GetNodeCount(true)==bones.Count&&Nodes(tree.Nodes).Single(n=>n.Text=="Hair").Checked,"Re-enabling a bone must restore its prior translation selection.");restored.Close();
            }
        }
    }
}

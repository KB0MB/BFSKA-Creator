using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using BfskaCreator.UI;

namespace BfskaCreator
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length==1&&args[0]=="--fbx-worker")return Interop.FbxWorker.Run();
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{
                if(args.Length>0&&args[0]=="--self-test")return Tests.SelfTests.Run(args.Length>1?args[1]:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests.log"));
                if(args.Length>0&&args[0]=="--export")return Tests.CommandLine.Export(args);
                if(args.Length>1&&args[0]=="--ui-test")return Tests.UiTests.Run(args[1],args.Length>2?args[2]:null);
                if(args.Length>2&&args[0]=="--option-test")return Tests.OptionTests.Run(args[1],args[2]);
                if(args.Length>0&&args[0]=="--render"){
                    using(var form=new MainForm(true)){
                        form.PopulatePreview();form.Show();Application.DoEvents();
                        using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(args[1]);}
                        File.WriteAllLines(args[1]+".layout.txt",Tests.CommandLine.Layout(form));
                        form.Close();
                    }return 0;
                }
                Application.ThreadException+=(s,e)=>MessageBox.Show(e.Exception.Message,"BFSKA Creator",MessageBoxButtons.OK,MessageBoxIcon.Error);
                var main=new MainForm();
                if(args.Length>0&&Array.TrueForAll(args,File.Exists))main.Shown+=async(s,e)=>await main.LoadFiles(args);
                Application.Run(main);return 0;
            }catch(Exception ex){
                string log=Path.Combine(Path.GetTempPath(),"BfskaCreator-error.log");
                File.WriteAllText(log,ex.ToString());
                if(args.Length>0){Console.Error.WriteLine(ex);return 1;}
                MessageBox.Show(ex.Message+Environment.NewLine+Environment.NewLine+"Details: "+log,"BFSKA Creator",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;
            }
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace BfskaCreator.UI
{
    public static class Theme
    {
        public static readonly Color Background=Color.FromArgb(35,35,38),Surface=Color.FromArgb(45,45,49),
            Field=Color.FromArgb(54,54,59),Text=Color.FromArgb(235,235,240),Muted=Color.FromArgb(168,170,180),
            Accent=Color.FromArgb(42,123,180),Border=Color.FromArgb(74,74,81);
        public static void Form(Form form)
        {
            form.Font=new Font("Segoe UI",10);
            form.BackColor=Background;form.ForeColor=Text;
            form.StartPosition=FormStartPosition.CenterParent;
            form.AutoScaleMode=AutoScaleMode.Dpi;
            form.AutoScaleDimensions=new SizeF(96,96);
            form.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        public static Label Label(string text,bool muted=false)
        {
            return new Label{Text=text,ForeColor=muted?Muted:Text,AutoSize=false,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        }
        public static Button Button(string text,Action action=null,bool primary=false)
        {
            var b=new ThemedButton{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(96,34),
                Padding=new Padding(12,2,12,2),FlatStyle=FlatStyle.Flat,BackColor=primary?Accent:Surface,ForeColor=Text,Cursor=Cursors.Hand,Margin=new Padding(0,4,8,4)};
            b.FlatAppearance.BorderColor=primary?Accent:Border;
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(62,87,107);
            if(action!=null)b.Click+=(s,e)=>action();
            return b;
        }
        public static TextBox TextBox(string text="")
        {
            return new TextBox{Text=text,BackColor=Field,ForeColor=Text,BorderStyle=BorderStyle.FixedSingle,Dock=DockStyle.Fill,Margin=new Padding(0,7,8,6)};
        }
        public static ComboBox Combo()
        {
            var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
                BackColor=Field,ForeColor=Text,Dock=DockStyle.Fill,Margin=new Padding(0,7,8,6),DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=26};
            box.DrawItem+=(s,e)=>{
                if(e.Bounds.Width<=0)return;
                using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?Accent:Field))e.Graphics.FillRectangle(brush,e.Bounds);
                string text=e.Index>=0?box.GetItemText(box.Items[e.Index]):box.Text;
                TextRenderer.DrawText(e.Graphics,text,box.Font,new Rectangle(e.Bounds.X+4,e.Bounds.Y,e.Bounds.Width-8,e.Bounds.Height),
                    Text,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            };
            return box;
        }
        public static CheckBox Check(string text,bool value=false)
        {
            return new CheckBox{Text=text,Checked=value,AutoSize=true,ForeColor=Text,Margin=new Padding(0,12,24,6)};
        }
        public static FlowLayoutPanel Flow()
        {
            return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty};
        }
        public static TableLayoutPanel Table(int columns,params float[] widths)
        {
            var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=columns,Margin=Padding.Empty,Padding=Padding.Empty};
            table.RowCount=1;
            table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            foreach(float width in widths) table.ColumnStyles.Add(new ColumnStyle(width<0?SizeType.Percent:SizeType.Absolute,Math.Abs(width)));
            return table;
        }
        sealed class ThemedButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if(Enabled){base.OnPaint(e);return;}
                e.Graphics.Clear(Surface);
                ControlPaint.DrawBorder(e.Graphics,ClientRectangle,Border,ButtonBorderStyle.Solid);
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
        public static void Grid(DataGridView grid)
        {
            grid.BackgroundColor=Surface;grid.BorderStyle=BorderStyle.None;grid.GridColor=Border;
            grid.EnableHeadersVisualStyles=false;grid.RowHeadersVisible=false;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;
            grid.AllowUserToResizeRows=false;grid.AutoGenerateColumns=false;grid.ReadOnly=true;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=true;
            grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=Surface,ForeColor=Text,SelectionBackColor=Color.FromArgb(48,88,119),SelectionForeColor=Color.White,Padding=new Padding(10,0,4,0)};
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(41,41,45);
            grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Background,ForeColor=Muted,SelectionBackColor=Background,Padding=new Padding(10,0,4,0)};
            grid.ColumnHeadersHeight=36;grid.RowTemplate.Height=32;
        }
    }
}

// 冒烟测试用的目标窗口:标题/位置/大小由命令行指定,行为完全确定
using System;
using System.Drawing;
using System.Windows.Forms;

static class T
{
    [STAThread]
    static void Main(string[] a)
    {
        Form f = new Form();
        f.Text = a.Length > 0 ? a[0] : "WN_TestTarget";
        f.StartPosition = FormStartPosition.Manual;
        int x = a.Length > 2 ? int.Parse(a[1]) : 100;
        int y = a.Length > 2 ? int.Parse(a[2]) : 100;
        int w = a.Length > 4 ? int.Parse(a[3]) : 640;
        int h = a.Length > 4 ? int.Parse(a[4]) : 400;
        f.Location = new Point(x, y);
        f.Size = new Size(w, h);
        Application.Run(f);
    }
}

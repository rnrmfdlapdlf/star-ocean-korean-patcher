using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SO4KoreanPatcher
{
    // 패처 화면의 배경 그림(src\Resources\background.png, win-*.png)을 미리 만드는 도구.
    // 패처는 이 그림을 불러와 쓰기만 한다. 화면 배치나 창 크기를 바꿨을 때만 다시 실행한다.
    //   csc /main:SO4KoreanPatcher.UiBackgroundRenderer ... src\*.cs src\Generated\*.cs tools\RenderUiBackgrounds.cs
    //   RenderUiBackgrounds.exe <src\Resources 폴더>
    // 모양은 배포 페이지 CSS(body 배경, .win 창)를 옮긴 것이다.
    internal static class UiBackgroundRenderer
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string output = Path.GetFullPath(args[0]);
            Application.EnableVisualStyles();
            using (var form = new MainForm())
            {
                form.ShowInTaskbar = false; form.Opacity = 0; form.Show(); form.PerformLayout(); Application.DoEvents();
                using (Bitmap space = new Bitmap(form.ClientSize.Width, form.ClientSize.Height, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(space)) PaintSpace(g, form.ClientSize);
                    Save(space, Path.Combine(output, "background.png"));
                    var done = new HashSet<string>();
                    foreach (WinPanel panel in Panels(form))
                    {
                        if (!done.Add(panel.FaceName)) continue;
                        Point offset = form.PointToClient(panel.PointToScreen(Point.Empty));
                        using (var face = new Bitmap(panel.Width, panel.Height, PixelFormat.Format24bppRgb))
                        {
                            using (var g = Graphics.FromImage(face))
                            {
                                g.DrawImage(space, new Rectangle(Point.Empty, panel.Size), new Rectangle(offset, panel.Size), GraphicsUnit.Pixel);
                                PaintWindow(g, panel.Size, panel.CaptionHeight);
                            }
                            Save(face, Path.Combine(output, panel.FaceName));
                        }
                        Console.WriteLine(panel.FaceName + " " + panel.Width + "x" + panel.Height + " at " + offset);
                    }
                }
                Console.WriteLine("background.png " + form.ClientSize.Width + "x" + form.ClientSize.Height);
                form.Close();
            }
            return 0;
        }

        private static void Save(Bitmap image, string path) { image.Save(path, ImageFormat.Png); }

        private static IEnumerable<WinPanel> Panels(Control root)
        {
            foreach (Control child in root.Controls)
            {
                var panel = child as WinPanel;
                if (panel != null) yield return panel;
                foreach (var inner in Panels(child)) yield return inner;
            }
        }

        // 페이지 body 배경: 짙은 우주색 + 340px 간격으로 반복되는 별 + 왼쪽 위·오른쪽의 푸른 빛
        private static readonly float[][] Stars = {
            new[] { .12F, .18F, 1F, 204 }, new[] { .37F, .72F, 1F, 170 }, new[] { .64F, .33F, 1.5F, 204 }, new[] { .82F, .81F, 1F, 153 },
            new[] { .91F, .09F, 1F, 187 }, new[] { .23F, .51F, 1.5F, 136 }, new[] { .52F, .94F, 1F, 170 } };

        private static void PaintSpace(Graphics g, Size size)
        {
            g.Clear(UiTheme.Space);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Glow(g, new RectangleF(-size.Width * .35F, -size.Height * .55F, size.Width * 1.1F, size.Height * 1.1F), Color.FromArgb(102, 13, 47, 122));
            Glow(g, new RectangleF(size.Width * .4F, size.Height * .1F, size.Width, size.Height), Color.FromArgb(85, 18, 53, 112));
            const int tile = 340;
            for (int y = 0; y < size.Height; y += tile)
                for (int x = 0; x < size.Width; x += tile)
                    foreach (var s in Stars)
                        using (var brush = new SolidBrush(Color.FromArgb((int)s[3], s[0] > .6F && s[1] < .4F ? Color.FromArgb(191, 232, 255) : Color.White)))
                            g.FillEllipse(brush, x + tile * s[0], y + tile * s[1], s[2] * 1.6F, s[2] * 1.6F);
        }

        private static void Glow(Graphics g, RectangleF bounds, Color color)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(bounds);
                using (var brush = new PathGradientBrush(path) { CenterColor = color, SurroundColors = new[] { Color.FromArgb(0, color) } })
                    g.FillPath(brush, path);
            }
        }

        // 게임 창(.win): 밝은 테두리가 왼쪽(두껍게)과 위쪽(얇게)에 있고, 왼쪽 위·오른쪽 아래가 깎였다.
        // 오른쪽 아래로 짙은 그림자가 깔린다. 위의 이름표 글자는 패처가 실행 중에 쓴다.
        private static void PaintWindow(Graphics g, Size size, int captionHeight)
        {
            const int shadowDepth = WinPanel.ShadowDepth, side = WinPanel.Side, top = WinPanel.TopEdge;
            UiTheme.PrepareGraphics(g);
            var window = new RectangleF(0F, captionHeight, size.Width - shadowDepth, size.Height - captionHeight - shadowDepth);
            const float cut = 16F, cutBottom = 10F, cutInner = 14F;
            using (var outer = UiTheme.CutCorners(window, cut, cutBottom))
            {
                using (var shadow = (GraphicsPath)outer.Clone())
                using (var matrix = new Matrix())
                using (var brush = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                {
                    matrix.Translate(shadowDepth, shadowDepth); shadow.Transform(matrix); g.FillPath(brush, shadow);
                }
                using (var frame = new LinearGradientBrush(window, Color.FromArgb(69, 182, 242), UiTheme.Frame, LinearGradientMode.Vertical)) g.FillPath(frame, outer);
                Scanlines(g, outer, window, 20);
                var clip = g.Save();
                g.SetClip(outer, CombineMode.Intersect);
                var light = new RectangleF(window.Left + side, window.Top + top, window.Width - side, window.Height - top);
                using (var inner = UiTheme.CutCorners(light, cutInner, 0F))
                using (var brush = new SolidBrush(Color.FromArgb(127, 205, 246))) g.FillPath(brush, inner);
                var face = new RectangleF(light.Left + 1F, light.Top + 1F, light.Width - 1F, light.Height - 1F);
                using (var inner = UiTheme.CutCorners(face, cutInner, 0F))
                using (var brush = new LinearGradientBrush(face, Color.FromArgb(27, 131, 224), UiTheme.FillDark, 75F))
                {
                    brush.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(27, 131, 224), UiTheme.Fill, UiTheme.FillDark }, Positions = new[] { 0F, .45F, 1F } };
                    g.FillPath(brush, inner);
                    Scanlines(g, inner, face, 18);
                }
                g.Restore(clip);
                using (var hi = new Pen(UiTheme.FrameHi, 1F))
                {
                    g.DrawLine(hi, window.Left + cut + .5F, window.Top + .5F, window.Right, window.Top + .5F);
                    g.DrawLine(hi, window.Left + .5F, window.Top + cut, window.Left + .5F, window.Bottom);
                    g.DrawLine(hi, window.Left + .5F, window.Top + cut, window.Left + cut, window.Top + .5F);
                }
            }
        }

        // 화면 전체에 깔린 가는 가로줄(repeating-linear-gradient 1px / 4px)
        private static void Scanlines(Graphics g, GraphicsPath area, RectangleF bounds, int alpha)
        {
            var state = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.None;
            using (var pen = new Pen(Color.FromArgb(alpha, 255, 255, 255), 1F))
                for (float y = bounds.Top; y < bounds.Bottom; y += 4F) g.DrawLine(pen, bounds.Left, y, bounds.Right, y);
            g.Restore(state);
        }
    }
}

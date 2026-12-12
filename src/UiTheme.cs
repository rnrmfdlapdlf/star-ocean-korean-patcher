using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace SO4KoreanPatcher
{
    // 배포 페이지(star-ocean-korean-patcher 소개 페이지)와 같은 모양을 내기 위한 색·글꼴·그림.
    // 배치는 imas 패처와 같고, 모양은 페이지의 CSS(우주 배경, 게임 창 .win, 메뉴 막대 .mbtn, 소제목 h3,
    // 체크 상자 .dot, 상단 바 .topbar)를 그대로 옮겼다. 그림은 페이지 assets와 같은 파일을 실행 파일에 넣었다.
    internal static class UiTheme
    {
        public static readonly Color Space = Color.FromArgb(4, 6, 13);
        public static readonly Color PageBackground = Space;
        public static readonly Color TopBar = Color.FromArgb(5, 10, 24);
        public static readonly Color Frame = Color.FromArgb(47, 159, 230);
        public static readonly Color FrameHi = Color.FromArgb(159, 220, 255);
        public static readonly Color Fill = Color.FromArgb(21, 116, 214);
        public static readonly Color FillDark = Color.FromArgb(12, 91, 189);
        public static readonly Color Cyan = Color.FromArgb(63, 227, 255);
        public static readonly Color Yellow = Color.FromArgb(255, 230, 0);
        public static readonly Color Text = Color.White;
        public static readonly Color Muted = Color.FromArgb(169, 190, 212);
        public static readonly Color LogBackground = Color.FromArgb(16, 98, 201);

        private static PrivateFontCollection medium, bold;
        private static readonly Dictionary<string, Image> images = new Dictionary<string, Image>();

        // 페이지 글꼴(Noto Sans KR)과 같은 Assets\Fonts\title_Medium.ttf, title_Bold.ttf를 쓴다.
        public static void LoadFonts(string folder)
        {
            medium = Load(Path.Combine(folder, "title_Medium.ttf"));
            bold = Load(Path.Combine(folder, "title_Bold.ttf")) ?? medium;
        }

        private static PrivateFontCollection Load(string path)
        {
            if (!File.Exists(path)) return null;
            try { var fonts = new PrivateFontCollection(); fonts.AddFontFile(path); return fonts.Families.Length > 0 ? fonts : null; }
            catch { return null; }
        }

        public static Font Font(float size, bool isBold)
        {
            var fonts = isBold ? bold : medium;
            if (fonts != null) return new Font(fonts.Families[0], size, FontStyle.Regular, GraphicsUnit.Point);
            return new Font("Malgun Gothic", size, isBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Image Picture(string name)
        {
            Image image;
            if (images.TryGetValue(name, out image)) return image;
            using (Stream stream = typeof(UiTheme).Assembly.GetManifestResourceStream("SO4KoreanPatcher." + name))
                image = stream == null ? null : new Bitmap(Image.FromStream(stream));
            images[name] = image;
            return image;
        }

        public static void PrepareGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            float d = Math.Min(radius * 2F, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            if (d <= 0F) { path.AddRectangle(bounds); return path; }
            path.AddArc(bounds.Left, bounds.Top, d, d, 180F, 90F);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270F, 90F);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0F, 90F);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90F, 90F);
            path.CloseFigure();
            return path;
        }

        // 왼쪽 위와 오른쪽 아래 모서리를 비스듬히 깎은 모양 (게임 창 clip-path)
        public static GraphicsPath CutCorners(RectangleF r, float topLeft, float bottomRight)
        {
            var path = new GraphicsPath();
            path.AddPolygon(new[] {
                new PointF(r.Left, r.Top + topLeft), new PointF(r.Left + topLeft, r.Top), new PointF(r.Right, r.Top),
                new PointF(r.Right, r.Bottom - bottomRight), new PointF(r.Right - bottomRight, r.Bottom), new PointF(r.Left, r.Bottom) });
            return path;
        }

        // 페이지의 text-shadow(검은 외곽 + 아래 그림자)를 흉내 낸 글자
        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF bounds, StringFormat format)
        {
            using (var shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            using (var soft = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            using (var brush = new SolidBrush(color))
            {
                RectangleF b = bounds; b.Offset(0F, 2F); g.DrawString(text, font, soft, b, format);
                b = bounds; b.Offset(1F, 1F); g.DrawString(text, font, shadow, b, format);
                g.DrawString(text, font, brush, bounds, format);
            }
        }

        public static StringFormat Format(StringAlignment horizontal)
        {
            return new StringFormat { Alignment = horizontal, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        }

        // 창 전체의 우주 배경은 미리 만든 그림(background.png, tools\RenderUiBackgrounds.cs)을 불러와
        // 컨트롤마다 자기 자리만 잘라 붙인다. 창 크기는 고정이다.
        public static void PaintSpaceFor(Control control, Graphics g)
        {
            Form form = control.FindForm();
            if (form == null || !form.IsHandleCreated || !control.IsHandleCreated) { g.Clear(Space); return; }
            Point offset = form.PointToClient(control.PointToScreen(Point.Empty));
            Blit(g, Picture("background.png"), new Rectangle(offset, control.Size));
        }

        // 미리 그린 그림에서 컨트롤 자리(source)만 잘라 (0,0)에 그대로 붙인다.
        public static void Blit(Graphics g, Image image, Rectangle source)
        {
            if (image == null) { g.Clear(Space); return; }
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(image, new Rectangle(Point.Empty, source.Size), source, GraphicsUnit.Pixel);
            g.Restore(state);
        }

        // 투명하게 겹친 컨트롤의 배경: 바깥 게임 창(WinPanel)이 있으면 그 창 면을, 없으면 우주 배경을
        // 자기 자리에 맞춰 직접 그린다. WinForms의 투명 배경은 실제 창에서 다시 그려지지 않아 글자가 겹친다.
        public static void PaintBackdrop(Control control, Graphics g)
        {
            Control parent = control.Parent;
            while (parent != null && !(parent is WinPanel)) parent = parent.Parent;
            var window = parent as WinPanel;
            if (window == null || !window.IsHandleCreated || !control.IsHandleCreated) { PaintSpaceFor(control, g); return; }
            Point offset = window.PointToClient(control.PointToScreen(Point.Empty));
            Blit(g, window.Face(), new Rectangle(offset, control.Size));
        }

        // 메뉴 막대(menu-bar.png)를 CSS border-image처럼 왼쪽 70px·오른쪽 34px은 그대로, 가운데만 늘려 그린다.
        public static void DrawMenuBar(Graphics g, RectangleF bar, Image icon, string text, Font font, Color textColor, bool underline, float opacity)
        {
            Image image = Picture("menu-bar.png");
            using (var attributes = Dim(opacity))
            {
                if (image != null)
                {
                    float scale = bar.Height / image.Height, left = 70F * scale, right = 34F * scale;
                    Slice(g, image, new RectangleF(0, 0, 70, image.Height), new RectangleF(bar.Left, bar.Top, left, bar.Height), attributes);
                    Slice(g, image, new RectangleF(70, 0, image.Width - 104, image.Height), new RectangleF(bar.Left + left, bar.Top, bar.Width - left - right, bar.Height), attributes);
                    Slice(g, image, new RectangleF(image.Width - 34, 0, 34, image.Height), new RectangleF(bar.Right - right, bar.Top, right, bar.Height), attributes);
                }
                float k = bar.Height / 60F, content = bar.Left + 58F * k;
                if (icon != null)
                {
                    var iconBounds = new RectangleF(content - 54F * k, bar.Top - 6F * k, 50F * k, 50F * k);
                    using (var shadow = Dim(opacity * .65F, true))
                    {
                        var s = iconBounds; s.Offset(2F * k, 3F * k);
                        Slice(g, icon, new RectangleF(0, 0, icon.Width, icon.Height), s, shadow);
                    }
                    Slice(g, icon, new RectangleF(0, 0, icon.Width, icon.Height), iconBounds, attributes);
                }
                var textBounds = new RectangleF(content + 8F * k, bar.Top + 3F * k, bar.Right - content - 30F * k, 34F * k);
                using (var format = Format(StringAlignment.Near))
                    DrawText(g, text, font, Color.FromArgb((int)(255 * Math.Max(.55F, opacity)), textColor), textBounds, format);
                if (underline)
                {
                    SizeF size = g.MeasureString(text, font);
                    using (var pen = new Pen(Yellow, 3F))
                        g.DrawLine(pen, textBounds.Left + 2F, textBounds.Bottom, textBounds.Left + Math.Min(size.Width, textBounds.Width) - 4F, textBounds.Bottom);
                }
            }
        }

        private static void Slice(Graphics g, Image image, RectangleF source, RectangleF target, ImageAttributes attributes)
        {
            if (target.Width <= 0 || target.Height <= 0) return;
            var points = new[] { target.Location, new PointF(target.Right, target.Top), new PointF(target.Left, target.Bottom) };
            g.DrawImage(image, points, source, GraphicsUnit.Pixel, attributes);
        }

        public static ImageAttributes Dim(float opacity, bool black = false)
        {
            float c = black ? 0F : 1F;
            var matrix = new ColorMatrix(new[] {
                new[] { c, 0, 0, 0, 0 }, new[] { 0, c, 0, 0, 0 }, new[] { 0, 0, c, 0, 0 },
                new[] { 0, 0, 0, Math.Max(0F, Math.Min(1F, opacity)), 0 }, new[] { 0F, 0, 0, 0, 1 } });
            var attributes = new ImageAttributes();
            attributes.SetColorMatrix(matrix);
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            return attributes;
        }
    }

    // 창 전체와 이어지는 우주 배경을 가진 표 배치 / 탭 페이지
    internal sealed class SpaceTableLayout : TableLayoutPanel
    {
        public SpaceTableLayout() { DoubleBuffered = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }
    }

    internal sealed class SpaceTabPage : TabPage
    {
        public SpaceTabPage(string text) : base(text) { DoubleBuffered = true; UseVisualStyleBackColor = false; }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintSpaceFor(this, e.Graphics); }
    }

    // 상단 바(.topbar): 반투명 남색 + 청록 고리 + "스타오션 4 한글패치" + 아래 줄무늬 띠
    internal sealed class TopBar : Control
    {
        private readonly string version;
        private readonly Font titleFont, versionFont;

        public TopBar(string version)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this.version = version; Dock = DockStyle.Top; Height = 64; BackColor = UiTheme.TopBar;
            titleFont = UiTheme.Font(13.5F, true); versionFont = UiTheme.Font(9.5F, false);
        }

        protected override void Dispose(bool disposing) { if (disposing) { titleFont.Dispose(); versionFont.Dispose(); } base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(UiTheme.TopBar); UiTheme.PrepareGraphics(g);
            const int barHeight = 60;
            using (var line = new SolidBrush(Color.FromArgb(85, 30, 90, 168))) g.FillRectangle(line, 0, barHeight - 1, Width, 1);
            Image stripe = UiTheme.Picture("stripe.png");
            if (stripe != null) g.DrawImage(stripe, new Rectangle(0, barHeight, Width, Height - barHeight), new Rectangle(0, 0, stripe.Width, stripe.Height), GraphicsUnit.Pixel);
            Image ring = UiTheme.Picture("ring.png");
            float x = 22F;
            if (ring != null) { g.DrawImage(ring, new RectangleF(x, (barHeight - 30F) / 2F, 30F, 30F)); x += 40F; }
            const string title = "스타오션 4 한글패치";
            SizeF size = g.MeasureString(title, titleFont);
            float top = (barHeight - size.Height) / 2F;
            using (var format = new StringFormat(StringFormat.GenericDefault))
            {
                UiTheme.DrawText(g, title, titleFont, UiTheme.Text, new RectangleF(x, top, size.Width + 4F, size.Height), format);
                if (!string.IsNullOrEmpty(version))
                {
                    SizeF v = g.MeasureString(version, versionFont);
                    UiTheme.DrawText(g, version, versionFont, UiTheme.Cyan, new RectangleF(x + size.Width + 2F, top + size.Height - v.Height - 4F, v.Width + 4F, v.Height), format);
                }
            }
        }
    }

    // 상단 바 오른쪽의 「(B) 다른 게임 보기」와 같은 글자 버튼
    internal sealed class BadgeLink : Control
    {
        private readonly string badge;
        private bool hovering;

        public BadgeLink(string text, string badge)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Text = text; this.badge = badge; Font = UiTheme.Font(11F, true); Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.Link; AccessibleName = text;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(UiTheme.TopBar); UiTheme.PrepareGraphics(g);
            float lift = hovering ? -2F : 0F;
            Image image = UiTheme.Picture(badge);
            if (image != null) g.DrawImage(image, new RectangleF(2F, (Height - 32F) / 2F + lift, 32F, 32F));
            using (var format = UiTheme.Format(StringAlignment.Near))
                UiTheme.DrawText(g, Text, Font, hovering ? UiTheme.Yellow : UiTheme.Text, new RectangleF(42F, lift, Width - 42F, Height), format);
            if (Focused) using (var pen = new Pen(UiTheme.Cyan, 2F)) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        }
    }

    // 게임 창(.win): 밝은 테두리가 왼쪽(두껍게)과 위쪽(얇게)에 있고, 왼쪽 위·오른쪽 아래가 깎였다.
    // 위에는 「소개」 같은 이름표를 달고, 오른쪽 아래로 짙은 그림자가 깔린다.
    internal sealed class WinPanel : Panel
    {
        public const int ShadowDepth = 9, Side = 18, TopEdge = 8;
        private readonly Font captionFont;
        private readonly int captionHeight;
        private readonly string faceName;

        // face: 미리 만든 창 그림 이름(win-*.png). 이름표 글자는 실행 중에 쓴다.
        public WinPanel(string caption, string face)
        {
            faceName = face;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Text = caption; captionHeight = string.IsNullOrEmpty(caption) ? 0 : 30;
            captionFont = UiTheme.Font(11.5F, true);
            BackColor = Color.Transparent;
            Padding = new Padding(Side + 14, captionHeight + TopEdge + 12, ShadowDepth + 16, ShadowDepth + 14);
        }

        protected override void Dispose(bool disposing) { if (disposing) captionFont.Dispose(); base.Dispose(disposing); }

        internal string FaceName { get { return faceName; } }
        internal int CaptionHeight { get { return captionHeight; } }
        internal Image Face() { return UiTheme.Picture(faceName); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            UiTheme.Blit(g, Face(), ClientRectangle);
            if (captionHeight == 0) return;
            UiTheme.PrepareGraphics(g);
            using (var format = UiTheme.Format(StringAlignment.Near))
                UiTheme.DrawText(g, Text, captionFont, UiTheme.Text, new RectangleF(6F, 0F, Width - 6F, captionHeight - 4F), format);
        }
    }

    // 창 안 소제목(h3): 노란 동그라미 + 노란 글자 + 청록 밑줄
    internal sealed class SectionHeading : Control
    {
        private readonly int space;
        public SectionHeading(string text, int topSpace)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Text = text; space = topSpace; Font = UiTheme.Font(11.5F, true); BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            float top = space, height = Height - space - 4F;
            using (var shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillEllipse(shadow, 1F, top + (height - 16F) / 2F + 1F, 16F, 16F);
            using (var dot = new SolidBrush(UiTheme.Yellow)) g.FillEllipse(dot, 0F, top + (height - 16F) / 2F, 16F, 16F);
            using (var format = UiTheme.Format(StringAlignment.Near))
                UiTheme.DrawText(g, Text, Font, UiTheme.Yellow, new RectangleF(24F, top, Width - 24F, height), format);
            using (var pen = new Pen(UiTheme.Cyan, 2F)) g.DrawLine(pen, 0F, Height - 2F, Width, Height - 2F);
        }
    }

    // 체크 상자: 페이지의 선택 칸(.dot) — 기울어진 둥근 칸, 켜지면 밝은 하늘색
    internal sealed class GameCheckBox : CheckBox
    {
        public GameCheckBox(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Text = text; AccessibleName = text; AutoSize = false; BackColor = Color.Transparent; Font = UiTheme.Font(10.5F, false); Cursor = Cursors.Hand;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PaintBackdrop(this, g); UiTheme.PrepareGraphics(g);
            var box = new RectangleF(8F, (Height - 17F) / 2F, 22F, 17F);
            var state = g.Save();
            using (var shear = new Matrix())
            {
                shear.Translate(box.Left + box.Width / 2F, box.Top + box.Height / 2F);
                shear.Shear(-(float)Math.Tan(24 * Math.PI / 180), 0F);
                shear.Translate(-(box.Left + box.Width / 2F), -(box.Top + box.Height / 2F));
                g.MultiplyTransform(shear);
                var shadow = box; shadow.Offset(3F, 3F);
                using (var path = UiTheme.RoundedRectangle(shadow, 5F)) using (var brush = new SolidBrush(Color.FromArgb(187, 0, 0, 0))) g.FillPath(brush, path);
                using (var path = UiTheme.RoundedRectangle(box, 5F))
                {
                    using (var brush = new LinearGradientBrush(box, Color.Black, Color.Black, LinearGradientMode.Vertical))
                    {
                        brush.InterpolationColors = Checked
                            ? new ColorBlend { Colors = new[] { Color.FromArgb(226, 244, 255), Color.FromArgb(157, 211, 244), Color.FromArgb(124, 192, 236) }, Positions = new[] { 0F, .55F, 1F } }
                            : new ColorBlend { Colors = new[] { Color.FromArgb(52, 83, 111), Color.FromArgb(34, 57, 79) }, Positions = new[] { 0F, 1F } };
                        g.FillPath(brush, path);
                    }
                    using (var pen = new Pen(Checked ? Color.FromArgb(43, 111, 168) : Color.FromArgb(112, 0, 0, 0), 1F)) g.DrawPath(pen, path);
                }
            }
            g.Restore(state);
            using (var format = UiTheme.Format(StringAlignment.Near))
                UiTheme.DrawText(g, Text, Font, Enabled ? UiTheme.Text : UiTheme.Muted, new RectangleF(40F, 0F, Width - 40F, Height), format);
            if (Focused && ShowFocusCues) using (var pen = new Pen(UiTheme.Cyan, 1F) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, 36, 2, Math.Min(Width - 38, (int)g.MeasureString(Text, Font).Width + 8), Height - 5);
        }
    }

    // 한글 패치·원본 복구 버튼: 페이지의 메뉴 막대 버튼(.mbtn) + 게임의 A·B 버튼 그림
    internal sealed class MenuBarButton : Control
    {
        private readonly string icon;
        private bool hovering, pressing;

        public MenuBarButton(string text, string icon, float fontSize)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Text = text; AccessibleName = text; AccessibleRole = AccessibleRole.PushButton; this.icon = icon;
            Font = UiTheme.Font(fontSize, true); BackColor = Color.Transparent; Cursor = Cursors.Hand; TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = pressing = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressing = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressing = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) OnClick(EventArgs.Empty); base.OnKeyUp(e); }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            bool active = Enabled && (hovering || Focused);
            float shift = active ? 3F : 0F, press = pressing && Enabled ? 1F : 0F;
            var bar = new RectangleF(shift, 8F + press, Width - 10F, Height - 12F);
            UiTheme.DrawMenuBar(g, bar, UiTheme.Picture(icon), Text, Font, active ? UiTheme.Yellow : UiTheme.Text, active, Enabled ? 1F : .45F);
        }
    }

    // 판(PC/Xbox) 탭: 페이지 「패치 방법」의 스팀·XBOX 360 메뉴 막대. 막대 사이와 아래에 여백을 둔다.
    internal sealed class MenuBarTabControl : TabControl
    {
        public const int Gap = 22;
        private readonly string[] icons;

        public MenuBarTabControl(params string[] icons)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            this.icons = icons; SizeMode = TabSizeMode.Fixed; ItemSize = new Size(270, 58); Font = UiTheme.Font(12.5F, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintSpaceFor(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle r = GetTabRect(i); bool selected = i == SelectedIndex;
                var bar = new RectangleF(r.Left + 4F, r.Top + 8F, r.Width - Gap, r.Height - 12F);
                Image image = i < icons.Length ? UiTheme.Picture(icons[i]) : null;
                UiTheme.DrawMenuBar(g, bar, image, TabPages[i].Text, Font, selected ? UiTheme.Yellow : UiTheme.Text, false, selected ? 1F : (Enabled ? .5F : .35F));
            }
        }
    }

    // 진행 막대: 창 테두리와 같은 하늘색 틀 안에 청록 → 파랑으로 차오른다.
    internal sealed class ThemedProgressBar : Control
    {
        private int minimum, maximum = 100, value;

        public ThemedProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            AccessibleRole = AccessibleRole.ProgressBar; AccessibleName = "패치 진행률";
        }

        public int Minimum { get { return minimum; } set { minimum = value; Invalidate(); } }
        public int Maximum { get { return maximum; } set { maximum = value; Invalidate(); } }
        public int Value { get { return value; } set { this.value = Math.Max(minimum, Math.Min(maximum, value)); Invalidate(); } }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintSpaceFor(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            var track = new RectangleF(1F, 5F, Width - 6F, Height - 11F);
            using (var shadow = UiTheme.CutCorners(new RectangleF(track.X + 4F, track.Y + 4F, track.Width, track.Height), 8F, 6F))
            using (var brush = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillPath(brush, shadow);
            using (var path = UiTheme.CutCorners(track, 8F, 6F))
            {
                using (var brush = new SolidBrush(Color.FromArgb(8, 26, 64))) g.FillPath(brush, path);
                float ratio = (value - minimum) / (float)Math.Max(1, maximum - minimum);
                if (ratio > 0F)
                {
                    var state = g.Save(); g.SetClip(path, CombineMode.Intersect);
                    var fill = new RectangleF(track.X, track.Y, track.Width * ratio, track.Height);
                    using (var brush = new LinearGradientBrush(new RectangleF(track.X, track.Y, track.Width, track.Height), UiTheme.Cyan, UiTheme.Fill, LinearGradientMode.Horizontal)) g.FillRectangle(brush, fill);
                    using (var pen = new Pen(Color.FromArgb(28, 255, 255, 255)))
                        for (float y = track.Top; y < track.Bottom; y += 4F) g.DrawLine(pen, fill.Left, y, fill.Right, y);
                    g.Restore(state);
                }
                using (var pen = new Pen(UiTheme.Frame, 2F)) g.DrawPath(pen, path);
            }
        }
    }

    // 파일을 끌어다 놓는 점선 영역(창 안)
    internal sealed class DropZone : Control
    {
        private readonly Font hintFont;

        public DropZone(string title, string hint)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Text = title; Hint = hint; Font = UiTheme.Font(13F, true); hintFont = UiTheme.Font(9.5F, false); BackColor = Color.Transparent; Cursor = Cursors.Hand;
        }

        public string Hint { get; private set; }
        protected override void Dispose(bool disposing) { if (disposing) hintFont.Dispose(); base.Dispose(disposing); }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            var zone = new RectangleF(1F, 1F, Width - 3F, Height - 3F);
            using (var path = UiTheme.CutCorners(zone, 12F, 8F))
            using (var fill = new SolidBrush(Color.FromArgb(70, 4, 20, 60)))
            using (var border = new Pen(UiTheme.Cyan, 2F) { DashStyle = DashStyle.Dash })
            { g.FillPath(fill, path); g.DrawPath(border, path); }
            float width = zone.Width - 24F;
            float titleHeight = g.MeasureString(Text, Font).Height, hintHeight = g.MeasureString(Hint, hintFont, (int)width).Height;
            float top = zone.Top + (zone.Height - titleHeight - 8F - hintHeight) / 2F;
            using (var format = UiTheme.Format(StringAlignment.Center))
            using (var wrap = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                UiTheme.DrawText(g, Text, Font, UiTheme.Text, new RectangleF(zone.Left + 12F, top, width, titleHeight), format);
                UiTheme.DrawText(g, Hint, hintFont, Color.FromArgb(215, 236, 255), new RectangleF(zone.Left + 12F, top + titleHeight + 8F, width, hintHeight + 2F), wrap);
            }
        }
    }

    internal enum StatusState { None, Busy, Ready, Missing }

    // 파일 상태 줄: 앞의 표시는 직접 그리고(✔ 청록 / 필수 노랑), 글자는 한 줄로 두고 끝을 줄인다.
    internal sealed class StatusLabel : Control
    {
        private StatusState state;

        public StatusLabel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Font = UiTheme.Font(10F, true);
        }

        public StatusState State { get { return state; } set { state = value; Invalidate(); } }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            float cy = Height / 2F, x = 2F;
            if (state == StatusState.Ready)
            {
                using (var brush = new SolidBrush(UiTheme.Cyan)) g.FillEllipse(brush, x, cy - 8F, 16F, 16F);
                using (var pen = new Pen(Color.FromArgb(8, 40, 90), 2.4F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(x + 4F, cy), new PointF(x + 7F, cy + 3.5F), new PointF(x + 12F, cy - 3.5F) });
            }
            else if (state == StatusState.Missing)
                using (var pen = new Pen(UiTheme.Yellow, 3F)) g.DrawEllipse(pen, x + 1.5F, cy - 6.5F, 13F, 13F);
            else if (state == StatusState.Busy)
                using (var brush = new SolidBrush(UiTheme.Muted)) for (int i = 0; i < 3; i++) g.FillEllipse(brush, x + i * 6F, cy - 2F, 4F, 4F);
            Color color = state == StatusState.Missing ? UiTheme.Yellow : state == StatusState.Ready ? UiTheme.Text : Color.FromArgb(215, 236, 255);
            using (var format = UiTheme.Format(StringAlignment.Near))
                UiTheme.DrawText(g, Text, Font, color, new RectangleF(x + 24F, 0F, Width - x - 24F, Height), format);
        }
    }
}

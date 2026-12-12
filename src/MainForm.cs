﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SO4KoreanPatcher
{
    public sealed class MainForm : Form
    {
        private const string HomePageUrl = "https://rnrmfdlapdlf.github.io/star-ocean-korean-patcher/";
        private const string SteamFolder = @"SteamLibrary\steamapps\common\STAR OCEAN - THE LAST HOPE - 4K & Full HD Remaster";
        private static readonly string AssetsRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");

        private readonly MenuBarTabControl tabs = new MenuBarTabControl("steam.png", "xbox.png");
        private readonly ThemedProgressBar progress = new ThemedProgressBar();
        private readonly TextBox log = new TextBox();
        private BadgeLink homePage;

        // PC (Steam) 탭
        private StatusLabel pcFolderLabel, pcRecordLabel;
        private CheckBox pcMovement, pcRecovery, pcSaveAnywhere;
        private MenuBarButton pcPatch, pcRestore;
        private string pcFolder;
        private bool pcSearching = true;

        // Xbox 360 탭
        private readonly StatusLabel[] xboxDiscLabels = new StatusLabel[3];
        private CheckBox xboxMovement, xboxRecovery, xboxSaveAnywhere, outputIso, outputGod, outputXex;
        private MenuBarButton xboxPatch;
        private readonly XboxSource[] xboxDiscs = new XboxSource[3];

        private bool working;

        public MainForm()
        {
            UiTheme.LoadFonts(Path.Combine(AssetsRoot, "Fonts"));
            Text = "스타오션4 한글 패치";
            Font = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = UiTheme.PageBackground; ForeColor = UiTheme.Text;
            Size = new Size(1100, 740);
            // 창 크기는 고정한다 (배경을 한 번만 그려 두고 쓰기 위해).
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;

            SpaceTableLayout root = new SpaceTableLayout { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 12) };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));

            tabs.Dock = DockStyle.Fill; tabs.Margin = new Padding(0);
            tabs.TabPages.Add(BuildPage("PC (Steam)", BuildPcDropPanel(), BuildPcOptionsPanel(), BuildButtonPanel(pcPatch = CreatePatchButton(), pcRestore = CreateRestoreButton())));
            tabs.TabPages.Add(BuildPage("Xbox 360", BuildXboxDropPanel(), BuildXboxOptionsPanel(), BuildButtonPanel(xboxPatch = CreatePatchButton(), null)));
            tabs.Selecting += delegate(object sender, TabControlCancelEventArgs e) { if (working) e.Cancel = true; };
            tabs.SelectedIndexChanged += delegate { AppendStatus(TabGuide()); };
            root.Controls.Add(tabs, 0, 0);

            progress.Dock = DockStyle.Fill; progress.Margin = new Padding(0, 0, 0, 2); progress.Minimum = 0; progress.Maximum = 10000;
            root.Controls.Add(progress, 0, 1);

            WinPanel logCard = new WinPanel(null, "win-log.png") { Dock = DockStyle.Fill, Margin = new Padding(0) };
            log.Dock = DockStyle.Fill; log.BorderStyle = BorderStyle.None; log.BackColor = UiTheme.Fill; log.ForeColor = UiTheme.Text;
            log.ReadOnly = true; log.Multiline = true; log.ScrollBars = ScrollBars.Vertical; log.WordWrap = false; log.ShortcutsEnabled = true; log.TabStop = true;
            log.AccessibleName = "로그";
            logCard.Controls.Add(log);
            root.Controls.Add(logCard, 0, 2);

            // Dock 순서: 위쪽 막대를 먼저 붙이고, 본문(Fill)은 맨 앞으로 가져와 남은 공간을 채운다.
            Controls.Add(BuildTopBar());
            Controls.Add(root);
            root.BringToFront();

            pcPatch.Click += async delegate { if (pcPatch.Enabled) await InstallPc(); };
            pcRestore.Click += async delegate { if (pcRestore.Enabled) await RestorePc(); };
            xboxPatch.Click += async delegate { if (xboxPatch.Enabled) await InstallXbox(); };
            foreach (var output in new[] { outputIso, outputGod, outputXex }) output.CheckedChanged += delegate { RefreshState(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) e.Cancel = true; };
            Shown += async delegate { await SearchSteam(); };

            SetStatus(TabGuide());
            RefreshState();
        }

        // 창 전체를 한 번에 그려 화면에 내보낸다 (컨트롤이 하나씩 나타나지 않게).
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
        }

        // ---------- 화면 구성 (imas 패처와 같은 배치, 모양은 배포 페이지와 같게) ----------

        private Control BuildTopBar()
        {
            TopBar bar = new TopBar(BuildInfo.Version);
            homePage = new BadgeLink("배포 사이트", "btn-b.png") { Size = new Size(150, 40), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            homePage.Click += delegate
            {
                try { Process.Start(HomePageUrl); }
                catch (Exception ex) { AppendStatus("배포 사이트를 열 수 없습니다: " + HomePageUrl + Environment.NewLine + ex.Message); }
            };
            bar.Controls.Add(homePage);
            bar.Resize += delegate { homePage.Location = new Point(bar.ClientSize.Width - 20 - homePage.Width, (60 - homePage.Height) / 2); };
            return bar;
        }

        private TabPage BuildPage(string title, Control left, Control middle, Control right)
        {
            TabPage page = new SpaceTabPage(title) { ForeColor = UiTheme.Text, Padding = new Padding(0, 10, 0, 0) };
            SpaceTableLayout body = new SpaceTableLayout { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            body.Controls.Add(left, 0, 0); body.Controls.Add(middle, 1, 0); body.Controls.Add(right, 2, 0);
            page.Controls.Add(body);
            return page;
        }

        private static TableLayoutPanel InnerLayout()
        {
            return new SpaceTableLayout { ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
        }

        private WinPanel BuildDropCard(string caption, DropZone zone, StatusLabel[] statusLabels, Action click, DragEventHandler enter, DragEventHandler drop)
        {
            WinPanel panel = new WinPanel(caption, "win-left.png") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 8), Cursor = Cursors.Hand };
            TableLayoutPanel inner = InnerLayout();
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 14F));
            foreach (var label in statusLabels) inner.RowStyles.Add(new RowStyle(SizeType.Absolute, statusLabels.Length > 2 ? 32F : 36F));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            inner.RowCount = inner.RowStyles.Count;
            panel.Controls.Add(inner);
            zone.Dock = DockStyle.Fill; zone.Margin = new Padding(0);
            inner.Controls.Add(zone, 0, 0);
            for (int i = 0; i < statusLabels.Length; i++) inner.Controls.Add(statusLabels[i], 0, 2 + i);
            AttachDropHandlers(panel, click, enter, drop);
            return panel;
        }

        private void AttachDropHandlers(Control control, Action click, DragEventHandler enter, DragEventHandler drop)
        {
            control.AllowDrop = true;
            control.Click += delegate { if (!working) click(); };
            control.DragEnter += enter; control.DragDrop += drop;
            foreach (Control child in control.Controls) AttachDropHandlers(child, click, enter, drop);
        }

        private static StatusLabel CreateStatusLabel(string name)
        {
            return new StatusLabel { Dock = DockStyle.Fill, Margin = new Padding(0), AccessibleName = name };
        }

        private Control BuildPcDropPanel()
        {
            pcFolderLabel = CreateStatusLabel("게임 폴더 상태"); pcRecordLabel = CreateStatusLabel("패치 기록 상태");
            return BuildDropCard("게임 폴더", new DropZone("게임 폴더를 여기에 드래그 & 드롭", "Steam 설치 폴더는 자동으로 찾습니다\n(클릭해서 폴더 선택)"),
                new[] { pcFolderLabel, pcRecordLabel }, ChoosePcFolder,
                delegate(object sender, DragEventArgs e) { e.Effect = !working && DroppedFolder(e.Data) != null ? DragDropEffects.Copy : DragDropEffects.None; },
                delegate(object sender, DragEventArgs e) { if (!working) SelectPcFolder(DroppedFolder(e.Data)); });
        }

        private Control BuildXboxDropPanel()
        {
            for (int i = 0; i < 3; i++) xboxDiscLabels[i] = CreateStatusLabel("Disc " + (i + 1) + " 상태");
            return BuildDropCard("원본 파일", new DropZone("원본 게임 3장을 여기에 드래그 & 드롭", "ISO 파일 · XEX 폴더 · GOD 폴더 지원\n(클릭해서 파일 선택)"),
                xboxDiscLabels, ChooseXboxFiles,
                delegate(object sender, DragEventArgs e) { e.Effect = !working && DroppedPaths(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; },
                delegate(object sender, DragEventArgs e) { if (!working) SelectXboxPaths(DroppedPaths(e.Data)); });
        }

        private WinPanel BuildOptionsCard(int optionRows, bool withOutput, out TableLayoutPanel layout)
        {
            WinPanel panel = new WinPanel("패치 옵션", "win-middle.png") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 8) };
            layout = InnerLayout();
            const float sectionHeight = 34F, optionHeight = 30F, sectionSpace = 14F;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, sectionHeight));
            for (int i = 0; i < optionRows; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            if (withOutput)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, sectionHeight + sectionSpace));
                for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, optionHeight));
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowCount = layout.RowStyles.Count;
            panel.Controls.Add(layout);
            layout.Controls.Add(new SectionHeading("치트", 0) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) }, 0, 0);
            if (withOutput) layout.Controls.Add(new SectionHeading("출력 형식", (int)sectionSpace) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) }, 0, 1 + optionRows);
            return panel;
        }

        private Control BuildPcOptionsPanel()
        {
            TableLayoutPanel layout;
            WinPanel panel = BuildOptionsCard(3, false, out layout);
            layout.Controls.Add(pcMovement = CreateOption("이동속도 2배"), 0, 1);
            layout.Controls.Add(pcRecovery = CreateOption("전투 종료 후 자동 회복"), 0, 2);
            layout.Controls.Add(pcSaveAnywhere = CreateOption("세이브 제한 해제"), 0, 3);
            return panel;
        }

        private Control BuildXboxOptionsPanel()
        {
            TableLayoutPanel layout;
            WinPanel panel = BuildOptionsCard(3, true, out layout);
            layout.Controls.Add(xboxMovement = CreateOption("이동속도 2배"), 0, 1);
            layout.Controls.Add(xboxRecovery = CreateOption("전투 종료 후 자동 회복"), 0, 2);
            layout.Controls.Add(xboxSaveAnywhere = CreateOption("세이브 제한 해제"), 0, 3);
            // 출력 형식은 여러 개를 함께 고를 수 있다.
            layout.Controls.Add(outputIso = CreateOption("ISO"), 0, 5); outputIso.Checked = true;
            layout.Controls.Add(outputGod = CreateOption("GOD (Games on Demand)"), 0, 6);
            layout.Controls.Add(outputXex = CreateOption("XEX (폴더 추출형)"), 0, 7);
            return panel;
        }

        private static CheckBox CreateOption(string text)
        {
            return new GameCheckBox(text) { Dock = DockStyle.Fill, Margin = new Padding(0) };
        }

        private static MenuBarButton CreatePatchButton()
        { return new MenuBarButton("한글 패치", "btn-a.png", 14F) { Anchor = AnchorStyles.None, Size = new Size(230, 66), Enabled = false }; }

        private static MenuBarButton CreateRestoreButton()
        { return new MenuBarButton("원본 복구", "btn-b.png", 14F) { Anchor = AnchorStyles.None, Size = new Size(230, 66), Enabled = false }; }

        private Control BuildButtonPanel(MenuBarButton patch, MenuBarButton restore)
        {
            TableLayoutPanel layout = InnerLayout();
            layout.Padding = new Padding(12, 0, 0, 0); layout.Margin = new Padding(0, 0, 0, 8);
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            if (restore != null) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowCount = layout.RowStyles.Count;
            layout.Controls.Add(patch, 0, 1);
            if (restore != null) layout.Controls.Add(restore, 0, 2);
            return layout;
        }

        // ---------- 상태 표시 ----------

        private bool IsXboxTab { get { return tabs.SelectedIndex == 1; } }

        private string TabGuide()
        {
            if (IsXboxTab) return "원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더) 3장을 넣고 [한글 패치] 버튼을 눌러 주세요.";
            if (pcSearching) return "Steam 설치 폴더를 찾고 있습니다.";
            return pcFolder != null ? "게임 폴더: " + pcFolder + "  [한글 패치] 버튼을 눌러 주세요." : "게임 폴더를 드래그하거나 클릭해서 선택해 주세요.";
        }

        private static void SetLabel(StatusLabel label, string text, StatusState state) { label.Text = text; label.State = state; }

        private void RefreshState()
        {
            bool idle = !working;
            tabs.Enabled = true;
            foreach (var option in new[] { pcMovement, pcRecovery, pcSaveAnywhere, xboxMovement, xboxRecovery, xboxSaveAnywhere, outputIso, outputGod, outputXex }) option.Enabled = idle;
            homePage.Enabled = true;

            if (pcSearching) SetLabel(pcFolderLabel, "Steam 설치 폴더 찾는 중", StatusState.Busy);
            else if (pcFolder == null) SetLabel(pcFolderLabel, "(필수) 스타오션4 Steam 설치 폴더", StatusState.Missing);
            bool canRestore = pcFolder != null && PatchEngine.CanRestore(pcFolder);
            if (pcFolder == null) SetLabel(pcRecordLabel, "", StatusState.None);
            else if (canRestore) SetLabel(pcRecordLabel, "원본 백업 있음 (원본 복구 가능)", StatusState.Ready);
            else SetLabel(pcRecordLabel, "패치 기록 없음", StatusState.None);
            pcPatch.Enabled = idle && pcFolder != null;
            pcRestore.Enabled = idle && canRestore;

            for (int i = 0; i < 3; i++)
            {
                var disc = xboxDiscs[i];
                if (disc != null && disc.Exists()) SetLabel(xboxDiscLabels[i], "Disc " + (i + 1) + " (" + disc.KindLabel + ")  —  " + disc.DisplayName, StatusState.Ready);
                else SetLabel(xboxDiscLabels[i], "(필수) 일본판 원본 Disc " + (i + 1), StatusState.Missing);
            }
            xboxPatch.Enabled = idle && xboxDiscs.All(d => d != null && d.Exists()) && (outputIso.Checked || outputGod.Checked || outputXex.Checked);
        }

        private void SetStatus(string message)
        {
            log.Text = message; log.SelectionStart = log.TextLength; log.SelectionLength = 0; log.ScrollToCaret();
        }

        private void AppendStatus(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string[] lines = log.Lines;
            if (lines.Length > 0 && string.Equals(lines[lines.Length - 1], message, StringComparison.Ordinal)) return;
            if (log.TextLength > 0) log.AppendText(Environment.NewLine);
            log.AppendText(message); log.SelectionStart = log.TextLength; log.SelectionLength = 0; log.ScrollToCaret();
        }

        // ---------- PC (Steam) ----------

        // 게임 폴더 경로는 정해져 있고 이용자가 바꿀 수 있는 것은 드라이브뿐이라, 드라이브 문자만 바꿔 가며 찾는다.
        internal static List<string> FindSteamFolders()
        {
            var found = new List<string>();
            foreach (var drive in DriveInfo.GetDrives().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    char letter = char.ToUpperInvariant(drive.Name[0]);
                    if (letter < 'C' || letter > 'Z' || !drive.IsReady) continue;
                    string folder = Path.Combine(drive.Name, SteamFolder);
                    if (PatchEngine.IsGameFolder(folder)) found.Add(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return found;
        }

        private async Task SearchSteam()
        {
            pcSearching = true; RefreshState();
            List<string> found;
            try { found = await Task.Run(() => FindSteamFolders()); }
            catch (Exception e) { Program.Log(e); found = new List<string>(); }
            pcSearching = false;
            if (pcFolder == null && found.Count > 0)
            {
                pcFolder = found[0];
                SetLabel(pcFolderLabel, pcFolder, StatusState.Ready);
                AppendStatus("게임 폴더를 찾았습니다: " + pcFolder + "  [한글 패치] 버튼을 눌러 주세요.");
            }
            else if (pcFolder == null) AppendStatus("Steam 설치 폴더를 찾지 못했습니다. 게임 폴더를 드래그하거나 클릭해서 선택해 주세요.");
            RefreshState();
        }

        private void ChoosePcFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "스타오션4 게임 폴더 선택", ShowNewFolderButton = false })
            {
                if (pcFolder != null) dialog.SelectedPath = pcFolder;
                if (dialog.ShowDialog(this) == DialogResult.OK) SelectPcFolder(dialog.SelectedPath);
            }
        }

        private void SelectPcFolder(string path)
        {
            if (path == null) return;
            if (!PatchEngine.IsGameFolder(path)) { AppendStatus("게임 설치 폴더가 아닙니다: " + path + "  (0000.bin, 0001.bin, StarOceanTheLastHope.exe가 있는 폴더를 선택해 주세요.)"); return; }
            pcFolder = Path.GetFullPath(path).TrimEnd('\\');
            SetLabel(pcFolderLabel, "선택한 폴더: " + pcFolder, StatusState.Ready);
            RefreshState();
            AppendStatus(pcRestore.Enabled ? "패치 기록과 원본 백업이 있습니다. 한글 패치 또는 원본 복구를 선택해 주세요." : "게임 폴더를 선택했습니다: " + pcFolder + "  [한글 패치] 버튼을 눌러 주세요.");
        }

        private static string DroppedFolder(IDataObject data)
        {
            string[] paths = DroppedPaths(data);
            return paths.Length == 1 && Directory.Exists(paths[0]) ? paths[0] : null;
        }

        private static string[] DroppedPaths(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
            return (data.GetData(DataFormats.FileDrop) as string[]) ?? new string[0];
        }

        private SteamCheatOptions Cheats(CheckBox movement, CheckBox recovery, CheckBox saveAnywhere)
        {
            return (movement.Checked ? SteamCheatOptions.MovementSpeed2x : SteamCheatOptions.None) |
                (recovery.Checked ? SteamCheatOptions.BattleRecovery : SteamCheatOptions.None) |
                (saveAnywhere.Checked ? SteamCheatOptions.SaveAnywhere : SteamCheatOptions.None);
        }

        private async Task RunWork(string start, Func<Action<int>, Action<string>, string[]> work, Func<string[], string> done, string failed)
        {
            working = true; progress.Value = 0; RefreshState();
            AppendStatus(start);
            var report = new Progress<int>(value => { if (value > progress.Value) progress.Value = value; });
            var messages = new Progress<string>(AppendStatus);
            try
            {
                string[] result = await Task.Run(() => work(v => ((IProgress<int>)report).Report(v), m => ((IProgress<string>)messages).Report(m)));
                progress.Value = 10000;
                string text = done(result);
                AppendStatus(text);
                MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                Program.Log(e);
                AppendStatus(failed + " " + e.Message.Replace("\n", Environment.NewLine));
                MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { working = false; RefreshState(); }
        }

        private Task InstallPc()
        {
            string folder = pcFolder; var cheats = Cheats(pcMovement, pcRecovery, pcSaveAnywhere);
            return RunWork("한글 패치를 시작합니다: " + folder,
                (report, message) => { new PatchEngine(report).Run(folder, Path.Combine(AssetsRoot, "SO4KoreanPatch.data"), BuildInfo.DataHash, false, null, cheats); return null; },
                result => "패치가 완료되었습니다.", "패치를 완료하지 못했습니다.");
        }

        private Task RestorePc()
        {
            string folder = pcFolder;
            return RunWork("패치 기록과 백업을 검사하고 원본을 복구하고 있습니다.",
                (report, message) => { new PatchEngine(report).RestoreOriginal(folder); return null; },
                result => "원본 복구가 완료되었습니다. 한글 패치를 다시 적용할 수 있습니다.", "원본 복구를 완료하지 못했습니다.");
        }

        // ---------- Xbox 360 ----------

        private void ChooseXboxFiles()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "원본 게임 선택 (XEX는 default.xex, GOD는 헤더 파일 선택)";
                dialog.Filter = "지원 파일 (*.iso; default.xex; GOD 헤더)|*.iso;default.xex;*.|ISO files (*.iso)|*.iso|XEX (default.xex)|default.xex|All files (*.*)|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) == DialogResult.OK) SelectXboxPaths(dialog.FileNames);
            }
        }

        private void SelectXboxPaths(string[] paths)
        {
            var sources = paths.SelectMany(XboxSource.Detect).ToList();
            if (sources.Count == 0) { AppendStatus("지원하는 원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣어 주세요."); return; }
            XboxManifest plan;
            try { plan = XboxPatchEngine.LoadManifest(Path.Combine(AssetsRoot, "Xbox360")); }
            catch (Exception e) { AppendStatus(e.Message); return; }
            foreach (var source in sources)
            {
                XboxDisc disc = null;
                try { using (var input = XboxPatchEngine.Open(source)) disc = XboxPatchEngine.Match(input, plan); }
                catch (IOException e) { AppendStatus(e.Message); continue; }
                catch (InvalidDataException e) { AppendStatus(e.Message); continue; }
                catch (UnauthorizedAccessException e) { AppendStatus(e.Message); continue; }
                if (disc == null) { AppendStatus("스타오션4 일본판 원본이 아닙니다: [" + source.KindLabel + "] " + source.DisplayName); continue; }
                xboxDiscs[disc.disc - 1] = source;
                var left = Enumerable.Range(1, 3).Where(n => xboxDiscs[n - 1] == null).Select(n => "Disc " + n).ToArray();
                AppendStatus("Disc " + disc.disc + " (" + source.KindLabel + ")를 선택했습니다." + (left.Length > 0 ? " 남은 디스크: " + string.Join(", ", left) : ""));
            }
            RefreshState();
        }

        private Task InstallXbox()
        {
            var sources = xboxDiscs.ToArray(); var cheats = Cheats(xboxMovement, xboxRecovery, xboxSaveAnywhere);
            var outputs = new XboxPatchEngine.Outputs { Iso = outputIso.Checked, God = outputGod.Checked, Xex = outputXex.Checked };
            if (!outputs.Any) { AppendStatus("출력 형식을 하나 이상 선택해 주세요."); return Task.FromResult(0); }
            return RunWork("한글 패치를 시작합니다. 원본은 바꾸지 않고 원본 옆에 결과를 만듭니다.",
                (report, message) => new XboxPatchEngine(report, message).Run(sources, Path.Combine(AssetsRoot, "Xbox360"), cheats, outputs),
                result => "패치가 완료되었습니다." + Environment.NewLine + string.Join(Environment.NewLine, result.Select(r => "결과: " + r)),
                "패치를 완료하지 못했습니다.");
        }

        // ---------- 미리보기 ----------

        public void RenderPreview(string path)
        {
            ShowInTaskbar = false; Opacity = 0; Show(); PerformLayout(); Application.DoEvents();
            using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(0, 0, Width, Height)); image.Save(path); }
            Close();
        }

        public void SelectXboxPreview() { tabs.SelectedIndex = 1; }
    }
}

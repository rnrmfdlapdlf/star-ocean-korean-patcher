using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using SO4KoreanPatcher;

internal static class XboxTests
{
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    static void Reject(Action action, string name) { bool failed = false; try { action(); } catch (InvalidDataException) { failed = true; } Check(failed, name); }
    static T Field<T>(MainForm form, string name) { return (T)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string project = args[0], work = Path.Combine(project, "obj", "xbox-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work);
            string[] paths = Enumerable.Range(1, 3).Select(n => Path.Combine(work, "disc" + n + ".iso")).ToArray();
            foreach (string p in paths) File.WriteAllBytes(p, new byte[] { 0 });
            Check(XboxPatchEngine.OutputPath(paths[0]) == Path.Combine(work, "disc1_repacked.iso"), "Output is beside original with repacked suffix");
            Check(XboxPatchEngine.AvailableFile(paths[0]) == Path.Combine(work, "disc1_2.iso"), "Existing result gets _2 instead of replacing");
            Directory.CreateDirectory(Path.Combine(work, "out_GOD"));
            Check(XboxPatchEngine.AvailableDirectory(Path.Combine(work, "out_GOD")) == Path.Combine(work, "out_GOD_2"), "Existing folder gets _2");
            Check(XboxSource.Detect(paths[0]).Single().Kind == XboxSourceKind.Iso, "Detect ISO input");
            string xexFolder = Path.Combine(work, "game_XEX"); Directory.CreateDirectory(xexFolder); File.WriteAllBytes(Path.Combine(xexFolder, "default.xex"), new byte[] { 0 });
            var xex = XboxSource.Detect(Path.Combine(xexFolder, "default.xex")).Single();
            Check(xex.Kind == XboxSourceKind.Xex && xex.BaseName == "game" && XboxSource.Detect(xexFolder).Single().Path == xexFolder, "Detect XEX folder or default.xex");
            string godTitle = Path.Combine(work, "SO4 GOD", "535107DD", "00007000");
            foreach (string header in new[] { "AAAA0001", "AAAA0002", "AAAA0003" }) { Directory.CreateDirectory(Path.Combine(godTitle, header + ".data")); File.WriteAllBytes(Path.Combine(godTitle, header), new byte[] { 0 }); File.WriteAllBytes(Path.Combine(godTitle, header + ".data", "Data0000"), new byte[] { 0 }); }
            var gods = XboxSource.Detect(Path.Combine(work, "SO4 GOD"));
            Check(gods.Count == 3 && gods.All(g => g.Kind == XboxSourceKind.God) && gods[0].BaseName == "SO4 GOD_AAAA0001", "Detect all GOD headers in a title folder");
            Check(XboxSource.Detect(Path.Combine(work, "nothing")).Count == 0 && XboxSource.Detect(xexFolder + "\\..\\fixture.txt").Count == 0, "Ignore unsupported input");
            using (var form = new MainForm())
            {
                var tabs = Field<TabControl>(form, "tabs");
                var pcOptions = new[] { Field<CheckBox>(form, "pcMovement"), Field<CheckBox>(form, "pcRecovery"), Field<CheckBox>(form, "pcSaveAnywhere") };
                var xboxOptions = new[] { Field<CheckBox>(form, "xboxMovement"), Field<CheckBox>(form, "xboxRecovery"), Field<CheckBox>(form, "xboxSaveAnywhere") };
                var outputs = new[] { Field<CheckBox>(form, "outputIso"), Field<CheckBox>(form, "outputGod"), Field<CheckBox>(form, "outputXex") };
                var cheats = typeof(MainForm).GetMethod("Cheats", BindingFlags.NonPublic | BindingFlags.Instance);
                var refresh = typeof(MainForm).GetMethod("RefreshState", BindingFlags.NonPublic | BindingFlags.Instance);
                Check(tabs.TabCount == 2 && tabs.TabPages[0].Text == "PC (Steam)" && tabs.TabPages[1].Text == "Xbox 360", "Two version tabs");
                Check(pcOptions.Concat(xboxOptions).All(c => c.Enabled && !c.Checked), "No cheats selected by default");
                Check(outputs[0].Checked && !outputs[1].Checked && !outputs[2].Checked, "ISO output selected by default");
                Check(!Field<MenuBarButton>(form, "xboxPatch").Enabled && !Field<MenuBarButton>(form, "pcRestore").Enabled, "Buttons disabled without input");
                for (int mask = 0; mask < 8; mask++)
                {
                    for (int bit = 0; bit < 3; bit++) xboxOptions[bit].Checked = (mask & (1 << bit)) != 0;
                    Check((int)(SteamCheatOptions)cheats.Invoke(form, new object[] { xboxOptions[0], xboxOptions[1], xboxOptions[2] }) == mask, "Xbox UI captures combination " + mask);
                }
                Check(pcOptions.All(c => !c.Checked), "Tabs keep separate options");
                typeof(MainForm).GetField("working", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, true); refresh.Invoke(form, null);
                Check(pcOptions.Concat(xboxOptions).Concat(outputs).All(c => !c.Enabled), "Options disabled during patch operation");
                typeof(MainForm).GetField("working", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, false); refresh.Invoke(form, null);
                Check(pcOptions.Concat(xboxOptions).Concat(outputs).All(c => c.Enabled), "Options reenabled after patch operation");
            }
            Reject(() => XboxPatchEngine.SafePath(work, "../escape"), "Reject traversal");
            Reject(() => XboxPatchEngine.SafePath(work, "C:\\escape"), "Reject absolute path");
            var plan = Storage.Json<XboxManifest>(File.ReadAllText(Path.Combine(project, "Assets/Xbox360/manifest.json")));
            XboxPatchEngine.ValidateManifest(plan); checks++;
            foreach (var disc in plan.discs)
            {
                var original = disc.files.Single(f => f.path == "default.xex");
                string baseline = original.target_sha256;
                for (int mask = 0; mask < 8; mask++)
                {
                    var files = XboxPatchEngine.SelectFiles(disc, (SteamCheatOptions)mask);
                    var executable = files.Single(f => f.path == "default.xex");
                    var variant = disc.cheats.Single(v => v.mask == mask);
                    Check(executable.target_sha256 == variant.target_sha256 && executable.target_size == variant.target_size && executable.delta == original.delta && executable.delta_sha256 == original.delta_sha256, "Disc " + disc.disc + " retains common base delta and selects result " + mask);
                    Check(variant.source_sha256 == baseline && variant.source_size == original.target_size, "Every additional delta uses the cheat-free Korean base");
                    Check(executable.sha256 == original.sha256 && executable.offset == original.offset && executable.size == original.size && files.Where(f => f.path != "default.xex").SequenceEqual(disc.files.Where(f => f.path != "default.xex")), "Variant preserves source identity and resource files");
                    Check(original.target_sha256 == baseline && disc.files.Single(f => f.path == "default.xex") == original, "Selection leaves baseline manifest intact");
                }
            }
            Reject(() => XboxPatchEngine.SelectFiles(plan.discs[0], (SteamCheatOptions)8), "Reject unknown cheat bit");
            Reject(() => new XboxPatchEngine(null, null).Run(paths.Select(x => XboxSource.Detect(x).Single()).ToList(), "missing-package", (SteamCheatOptions)(-1), new XboxPatchEngine.Outputs { Iso = true }), "Reject invalid options before opening ISO or writing output");
            Reject(() => new XboxPatchEngine(null, null).Run(paths.Select(x => XboxSource.Detect(x).Single()).ToList(), "missing-package", SteamCheatOptions.None, new XboxPatchEngine.Outputs()), "Reject when no output format is selected");
            var variants = plan.discs[0].cheats;
            variants[7].mask = 6; Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject duplicate or missing combination"); variants[7].mask = 7;
            string deltaPath = variants[1].delta; variants[1].delta = "../escape.xdelta";
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject cheat delta traversal"); variants[1].delta = deltaPath;
            string deltaHash = variants[1].delta_sha256; variants[1].delta_sha256 = "invalid";
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject malformed cheat delta hash"); variants[1].delta_sha256 = deltaHash;
            long targetSize = variants[1].target_size; variants[1].target_size = 0;
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject invalid variant size"); variants[1].target_size = targetSize;
            string baselineHash = variants[0].target_sha256; variants[0].target_sha256 = new string('f', 64);
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject mismatched no-cheat baseline"); variants[0].target_sha256 = baselineHash;
            string sourceHash = variants[1].source_sha256; variants[1].source_sha256 = new string('f', 64);
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject option delta based on a different executable"); variants[1].source_sha256 = sourceHash;
            long sourceSize = variants[1].source_size; variants[1].source_size++;
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject option delta source size mismatch"); variants[1].source_size = sourceSize;
            variants[0].delta = plan.discs[0].files.Single(f => f.path == "default.xex").delta;
            Reject(() => XboxPatchEngine.ValidateManifest(plan), "No-cheat mode has no additional delta"); variants[0].delta = null;
            plan.discs[2].disc = 1; Reject(() => XboxPatchEngine.ValidateManifest(plan), "Reject repeated disc in manifest"); plan.discs[2].disc = 3;
            var target = new XboxFile { path = "sample.bin", target_size = 3, target_sha256 = Storage.Hash(new byte[] { 1, 2, 3 }) };
            byte[] fixture = new byte[0x12000]; Array.Copy(System.Text.Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA"), 0, fixture, 0x10000, 20);
            Array.Copy(BitConverter.GetBytes((uint)33), 0, fixture, 0x10014, 4); Array.Copy(BitConverter.GetBytes((uint)2048), 0, fixture, 0x10018, 4);
            Array.Copy(BitConverter.GetBytes((uint)34), 0, fixture, 33 * 2048 + 4, 4); Array.Copy(BitConverter.GetBytes((uint)3), 0, fixture, 33 * 2048 + 8, 4);
            fixture[33 * 2048 + 13] = 10; Array.Copy(System.Text.Encoding.ASCII.GetBytes("sample.bin"), 0, fixture, 33 * 2048 + 14, 10); Array.Copy(new byte[] { 1, 2, 3 }, 0, fixture, 34 * 2048, 3);
            string iso = Path.Combine(work, "fixture.iso"); File.WriteAllBytes(iso, fixture); XboxPatchEngine.VerifyIso(iso, new[] { target }); checks++;
            fixture[34 * 2048] ^= 1; File.WriteAllBytes(iso, fixture); Reject(() => XboxPatchEngine.VerifyIso(iso, new[] { target }), "Detect ISO content corruption");
            fixture[33 * 2048 + 2] = 1; File.WriteAllBytes(iso, fixture); Reject(() => XboxPatchEngine.VerifyIso(iso, new[] { target }), "Reject broken directory tree");
            if (args.Length > 1)
                foreach (var disc in plan.discs)
                {
                    string basis = Path.Combine(args[1], "disc" + disc.disc, "variant-0.xex"), targetPath = Path.Combine(work, "option-test.xex");
                    foreach (var variant in disc.cheats.OrderBy(v => v.mask))
                    {
                        File.Copy(basis, targetPath, true);
                        new XboxPatchEngine(null, null, Path.Combine(project, "Assets/Xbox360/tools")).ApplyCheat(targetPath, variant, Path.Combine(project, "Assets/Xbox360"), work);
                        Check(new FileInfo(targetPath).Length == variant.target_size && Storage.HashFile(targetPath) == variant.target_sha256, "Actual additional delta roundtrip Disc " + disc.disc + " mask " + variant.mask);
                        Check(!File.Exists(Path.Combine(work, "selected_default.xex")), "Verified option replaces the temporary base atomically");
                    }
                    File.Copy(basis, targetPath, true);
                    byte[] corrupt = File.ReadAllBytes(targetPath); corrupt[0] ^= 1; File.WriteAllBytes(targetPath, corrupt);
                    string corruptHash = Storage.Hash(corrupt);
                    Reject(() => new XboxPatchEngine(null, null, Path.Combine(project, "Assets/Xbox360/tools")).ApplyCheat(targetPath, disc.cheats[1], Path.Combine(project, "Assets/Xbox360"), work), "Reject corrupt baseline before option decode");
                    Check(Storage.HashFile(targetPath) == corruptHash && !File.Exists(Path.Combine(work, "selected_default.xex")), "Corrupt baseline is not overwritten");
                    File.Copy(basis, targetPath, true);
                    var option = disc.cheats.Single(v => v.mask == 1);
                    string expectedDeltaHash = option.delta_sha256; option.delta_sha256 = new string('f', 64);
                    Reject(() => new XboxPatchEngine(null, null, Path.Combine(project, "Assets/Xbox360/tools")).ApplyCheat(targetPath, option, Path.Combine(project, "Assets/Xbox360"), work), "Reject corrupt option delta before replacement"); option.delta_sha256 = expectedDeltaHash;
                    Check(Storage.HashFile(targetPath) == option.source_sha256, "Failed option preserves verified base");
                    Console.WriteLine("Disc " + disc.disc + " all 8 additional option combinations verified");
                }
            string workPrefix = Path.GetFullPath(Path.Combine(project, "obj")).TrimEnd('\\') + "\\";
            Check(Path.GetFullPath(work).StartsWith(workPrefix, StringComparison.OrdinalIgnoreCase), "Test cleanup stays inside project obj folder");
            Directory.Delete(work, true);
            Storage.AtomicJson(Path.Combine(project, "obj/xbox-checks.json"), new { passed = true, assertions = checks, gameLaunched = false });
            Console.WriteLine("Passed " + checks + " checks; no game execution"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

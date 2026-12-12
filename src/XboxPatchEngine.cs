using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SO4KoreanPatcher
{
    public sealed class XboxFile
    {
        public string path, sha256, target_sha256, delta, delta_sha256;
        public long offset, size, target_size;
    }
    public sealed class XboxDisc
    {
        public int disc;
        public string iso_sha256;
        public long iso_size;
        public XboxFile[] files;
        public XboxCheatVariant[] cheats;
    }
    public sealed class XboxCheatVariant
    {
        public int mask;
        public string delta, delta_sha256, source_sha256, target_sha256;
        public long source_size, target_size;
    }
    public sealed class XboxTool { public string path, sha256; }
    public sealed class XboxManifest
    {
        public int schema;
        public XboxDisc[] discs;
        public XboxTool[] tools;
    }
    public sealed class XboxPatchEngine
    {
        private readonly MonotonicProgress progress;
        private readonly Action<string> message;
        private readonly string toolRoot;
        private Dictionary<string, string> releasedToolHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // 배포본에 넣은 검증된 도구의 해시. 변환이 실패했을 때만 비교해서 참고 사항으로 알린다.
        internal const string Iso2GodHash = "1459fcf8ff5a89e039b02c68c06b006b7a036f3b1ca237c2d7e03d61bd211d47", XexToolHash = "d93c1b814ad6ff124834f4235bf8aac9f09dba8d69c335ebecc8d6efe8d5a062";
        internal const string TitleId = "535107DD";
        public XboxPatchEngine(Action<int> report, Action<string> message, string toolRoot = null)
        { progress = new MonotonicProgress(report); this.message = message ?? delegate { }; this.toolRoot = toolRoot; }

        internal static string SafePath(string root, string name)
        {
            Storage.Require(!string.IsNullOrWhiteSpace(name) && !Path.IsPathRooted(name) && !name.Contains(":"), "패치 목록의 경로가 잘못되었습니다.");
            string prefix = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(prefix, name));
            Storage.Require(path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "패치 목록의 경로가 폴더를 벗어났습니다.");
            return path;
        }
        internal static void ValidateManifest(XboxManifest plan)
        {
            Storage.Require(plan != null && plan.schema == 3 && plan.discs != null && plan.discs.Length == 3 && plan.discs.All(d => d != null) && plan.discs.Select(d => d.disc).OrderBy(d => d).SequenceEqual(new[] { 1, 2, 3 }), "Xbox 360 패치 목록이 잘못되었습니다.");
            foreach (var disc in plan.discs)
            {
                Storage.Require(disc.iso_size > 0 && Hash(disc.iso_sha256) && disc.files != null && disc.files.Length == 4 && disc.files.All(f => f != null), "디스크 파일 목록이 잘못되었습니다.");
                Storage.Require(disc.files.Select(f => f.path).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "$SystemUpdate/su20076000_00000000", "default.xex", "soz0.bin", "soz1.bin" }), "지원하지 않는 디스크 파일 구성입니다.");
                foreach (var f in disc.files)
                {
                    Storage.Require(f.offset >= 0 && f.size > 0 && f.offset <= disc.iso_size - f.size && f.target_size > 0 && f.target_size < 0x100000000L, "디스크 파일 범위가 잘못되었습니다.");
                    Storage.Require(Hash(f.sha256) && Hash(f.target_sha256), "디스크 파일 해시가 잘못되었습니다.");
                    if (f.path == "$SystemUpdate/su20076000_00000000")
                        Storage.Require(f.delta == null && f.delta_sha256 == null && f.size == f.target_size && f.sha256 == f.target_sha256, "시스템 업데이트 파일 정보가 잘못되었습니다.");
                    else
                        Storage.Require(f.delta == "disc" + disc.disc + "_" + Path.GetFileNameWithoutExtension(f.path) + ".xdelta" && Hash(f.delta_sha256), "디스크 차분 정보가 잘못되었습니다.");
                }
                Storage.Require(disc.cheats != null && disc.cheats.Length == 8 && disc.cheats.All(v => v != null) && disc.cheats.Select(v => v.mask).OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 8)) && disc.cheats.Select(v => v.target_sha256).Distinct().Count() == 8, "Xbox 360 치트 조합 목록이 잘못되었습니다.");
                var baseline = disc.files.Single(f => f.path == "default.xex");
                foreach (var v in disc.cheats)
                {
                    Storage.Require(v.source_sha256 == baseline.target_sha256 && v.source_size == baseline.target_size && Hash(v.target_sha256) && v.target_size > 0 && v.target_size <= 128 * 1024 * 1024, "Xbox 360 치트 기준본 정보가 잘못되었습니다.");
                    if (v.mask == 0)
                        Storage.Require(v.delta == null && v.delta_sha256 == null && v.target_sha256 == baseline.target_sha256 && v.target_size == baseline.target_size, "Xbox 360 치트 미선택 기준본이 잘못되었습니다.");
                    else
                        Storage.Require(v.delta == "cheats/disc" + disc.disc + "-" + v.mask + ".xdelta" && Hash(v.delta_sha256), "Xbox 360 치트 차분 정보가 잘못되었습니다.");
                }
            }
            Storage.Require(plan.tools != null && plan.tools.Length == 2 && plan.tools.All(t => t != null && Hash(t.sha256)) && plan.tools.Select(t => t.path).OrderBy(n => n).SequenceEqual(new[] { "tools/exiso.exe", "tools/xdelta3.exe" }), "Xbox 360 도구 목록이 잘못되었습니다.");
        }
        private static bool Hash(string value)
        { return Regex.IsMatch(value ?? "", "^[a-f0-9]{64}$"); }
        internal static XboxFile[] SelectFiles(XboxDisc disc, SteamCheatOptions options)
        {
            SteamCheats.ValidateOptions(options);
            var selected = disc.cheats.Single(v => v.mask == (int)options);
            return disc.files.Select(f => f.path != "default.xex" ? f : new XboxFile {
                path = f.path, offset = f.offset, size = f.size, sha256 = f.sha256,
                delta = f.delta, delta_sha256 = f.delta_sha256,
                target_size = selected.target_size, target_sha256 = selected.target_sha256
            }).ToArray();
        }

        public sealed class Outputs { public bool Iso, God, Xex; public bool Any { get { return Iso || God || Xex; } } }

        // 디스크 1장의 원본: ISO·GOD는 디스크 이미지 안의 파일, XEX는 폴더 안의 파일을 읽는다.
        internal sealed class DiscInput : IDisposable
        {
            public XboxSource Source;
            public Stream Image;
            public Dictionary<string, Tuple<long, long>> Entries;
            public XboxDisc Disc;
            public long Size(string path)
            {
                if (Image == null)
                {
                    string file = SafePath(Source.Path, path);
                    return File.Exists(file) ? new FileInfo(file).Length : -1;
                }
                Tuple<long, long> entry; return Entries.TryGetValue(path, out entry) ? entry.Item2 : -1;
            }
            public void CopyTo(string path, Stream target, Action<long> copied)
            {
                if (Image == null) using (var file = new FileStream(SafePath(Source.Path, path), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) Copy(file, 0, file.Length, target, copied);
                else Copy(Image, Entries[path].Item1, Entries[path].Item2, target, copied);
            }
            private static void Copy(Stream source, long offset, long length, Stream target, Action<long> copied)
            {
                byte[] buffer = new byte[1 << 20]; source.Position = offset; long done = 0;
                while (done < length)
                {
                    int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, length - done));
                    Storage.Require(read > 0, "원본 파일을 끝까지 읽지 못했습니다.");
                    target.Write(buffer, 0, read); done += read; if (copied != null) copied(done);
                }
            }
            public void Dispose() { if (Image != null) Image.Dispose(); Image = null; }
        }

        internal static DiscInput Open(XboxSource source)
        {
            var input = new DiscInput { Source = source };
            if (source.Kind == XboxSourceKind.Xex) return input;
            input.Image = source.Kind == XboxSourceKind.Iso ? (Stream)new FileStream(source.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20) : new GodImageStream(source.GodDataDirectory);
            try { input.Entries = XdvdfsReader.ReadFiles(input.Image); }
            catch (InvalidDataException) { input.Dispose(); throw new InvalidDataException("Xbox 360 디스크 이미지가 아닙니다: " + source.DisplayName); }
            catch { input.Dispose(); throw; }
            return input;
        }

        // 파일 크기로 디스크 번호를 찾는다. 원본인지는 패치할 때 파일 해시로 확정한다.
        internal static XboxDisc Match(DiscInput input, XboxManifest plan)
        { return plan.discs.FirstOrDefault(d => d.files.Where(f => !IsSystemUpdate(f)).All(f => input.Size(f.path) == f.size)); }

        internal static XboxManifest LoadManifest(string package)
        {
            string manifest = Path.Combine(package, "manifest.json");
            Storage.Require(File.Exists(manifest), "Xbox360 패치 자료가 없습니다. 배포 압축 파일 전체를 해제해 주세요.");
            byte[] bytes = File.ReadAllBytes(manifest);
            Storage.Require(Storage.Hash(bytes) == XboxBuildInfo.ManifestHash, "Xbox 360 패치 목록이 손상되었거나 실행 파일과 버전이 다릅니다.");
            var plan = Storage.Json<XboxManifest>(Storage.Utf8.GetString(bytes)); ValidateManifest(plan);
            return plan;
        }

        internal string[] Run(IList<XboxSource> sources, string package, SteamCheatOptions options, Outputs outputs)
        {
            SteamCheats.ValidateOptions(options);
            Storage.Require(outputs != null && outputs.Any, "출력 형식을 하나 이상 선택해 주세요.");
            Storage.Require(sources != null && sources.Count == 3 && sources.All(x => x != null && x.Exists()) && sources.Select(x => Path.GetFullPath(x.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3, "서로 다른 원본 디스크 3장을 선택해 주세요.");
            var plan = LoadManifest(package);
            foreach (var file in plan.discs.SelectMany(d => d.files).Where(f => f.delta != null)) RequireHash(SafePath(package, file.delta), file.delta_sha256);
            foreach (var variant in plan.discs.SelectMany(d => d.cheats).Where(v => v.mask != 0)) RequireHash(SafePath(package, variant.delta), variant.delta_sha256);
            releasedToolHashes = plan.tools.ToDictionary(t => Path.GetFileName(t.path), t => t.sha256, StringComparer.OrdinalIgnoreCase);
            // 도구는 파일이 있는지만 본다. 해시·버전은 미리 검사하지 않는다.
            foreach (string tool in new[] { "xdelta3.exe", outputs.Iso || outputs.God ? "exiso.exe" : null, outputs.God ? "iso2god.exe" : null }.Where(t => t != null))
                Storage.Require(File.Exists(ToolPath(tool)), tool + "를 찾을 수 없습니다. 배포 압축 파일 전체를 해제해 주세요.");

            var inputs = new List<DiscInput>();
            var results = new List<string>();
            string godRoot = null; bool godCreated = false;
            try
            {
                for (int i = 0; i < sources.Count; i++)
                {
                    var source = sources[i];
                    message("원본 확인 중 (" + (i + 1) + "/3): [" + source.KindLabel + "] " + source.DisplayName);
                    var input = Open(source); inputs.Add(input);
                    input.Disc = Match(input, plan);
                    Storage.Require(input.Disc != null, "지원하는 스타오션4 일본판 원본이 아닙니다: " + source.DisplayName + "\n변경되지 않은 Disc 1·2·3 원본을 사용해 주세요.");
                    Storage.Require(inputs.Count(x => x.Disc == input.Disc) == 1, "Disc " + input.Disc.disc + "이 중복되었습니다. 서로 다른 디스크 3장을 선택해 주세요.");
                    progress.Set(50 * (i + 1));
                }
                inputs = inputs.OrderBy(x => x.Disc.disc).ToList();
                if (outputs.God)
                {
                    var first = inputs[0].Source;
                    godRoot = AvailableDirectory(Path.Combine(first.OutputDirectory, first.BaseName + "_GOD"));
                }
                foreach (var input in inputs)
                {
                    results.AddRange(PatchDisc(input, plan, package, options, outputs, godRoot, ref godCreated));
                }
                if (godRoot != null) results.Add(godRoot);
                progress.Set(10000); return results.ToArray();
            }
            catch
            {
                // GOD 폴더는 3장이 모두 들어가야 쓸 수 있으므로, 이번 실행에서 만든 것이면 덜 만들어진 채로 남기지 않는다.
                if (godCreated) TryDelete(godRoot);
                throw;
            }
            finally { foreach (var input in inputs) input.Dispose(); }
        }

        private static bool IsSystemUpdate(XboxFile f) { return f.path == "$SystemUpdate/su20076000_00000000"; }

        private IEnumerable<string> PatchDisc(DiscInput input, XboxManifest plan, string package, SteamCheatOptions options, Outputs outputs, string godRoot, ref bool godCreated)
        {
            var disc = input.Disc; var source = input.Source;
            // XEX 폴더에는 시스템 업데이트 폴더가 없을 수 있다. 게임 실행에는 필요 없으므로 있는 파일만 넣는다.
            var files = SelectFiles(disc, options).Where(f => input.Size(f.path) >= 0).ToArray();
            if (files.Length < disc.files.Length) message("Disc " + disc.disc + "/3 · 원본에 시스템 업데이트 폴더가 없어 제외합니다.");
            int start = 200 + (disc.disc - 1) * 3266;
            string parent = source.OutputDirectory;
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(parent)));
            long targets = files.Sum(f => f.target_size);
            long required = files.Sum(f => f.size + f.target_size) + (outputs.Iso || outputs.God ? targets : 0) + (outputs.God ? targets : 0) + 1024L * 1024 * 1024;
            if (outputs.Iso || outputs.God) Storage.Require(!string.Equals(drive.DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase), "결과 ISO는 4 GB를 넘습니다. NTFS 또는 exFAT 위치에서 실행해 주세요.");
            Storage.Require(drive.AvailableFreeSpace >= required, "원본 위치(" + drive.Name + ")에 약 " + (required / (1024 * 1024 * 1024) + 1) + " GB의 여유 공간이 필요합니다.");
            var created = new List<string>();
            string work = Path.Combine(parent, ".so4-work-" + Guid.NewGuid().ToString("N")), extracted = Path.Combine(work, "extracted");
            Directory.CreateDirectory(extracted);
            try
            {
                long total = files.Sum(f => f.size), copied = 0;
                foreach (var f in files)
                {
                    string target = SafePath(extracted, f.path);
                    string sourceFile = f.delta == null ? target : SafePath(work, "source_" + f.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(sourceFile)); Directory.CreateDirectory(Path.GetDirectoryName(target));
                    message("Disc " + disc.disc + "/3 · 원본 파일 꺼내는 중: " + f.path);
                    long before = copied;
                    using (var dst = new FileStream(sourceFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                        input.CopyTo(f.path, dst, n => progress.Set(start + (int)(1300L * (before + n) / total)));
                    copied += f.size;
                    if (f.path == "default.xex" && source.Kind != XboxSourceKind.Iso) CheckTitle(sourceFile, disc.disc, work);
                    Storage.Require(Storage.HashFile(sourceFile) == f.sha256, "지원하는 스타오션4 일본판 원본이 아닙니다(Disc " + disc.disc + ", " + f.path + "): " + source.DisplayName + "\n변경되지 않은 원본을 사용해 주세요.");
                    if (f.delta != null)
                    {
                        message("Disc " + disc.disc + "/3 · 한글 패치 적용 중: " + f.path);
                        RunTool("xdelta3.exe", "-d -D -R -s " + DeltaTool.Q(sourceFile) + " " + DeltaTool.Q(SafePath(package, f.delta)) + " " + DeltaTool.Q(target), Path.Combine(work, "disc" + disc.disc + "_" + Path.GetFileName(f.path) + ".log"));
                        File.Delete(sourceFile);
                    }
                    if (f.path == "default.xex")
                    {
                        var baseline = disc.files.Single(x => x.path == f.path);
                        Storage.Require(new FileInfo(target).Length == baseline.target_size, "패치된 파일 크기가 다릅니다: " + f.path);
                        RequireHash(target, baseline.target_sha256);
                        if (options != SteamCheatOptions.None) message("Disc " + disc.disc + "/3 · 선택한 치트 적용 중");
                        ApplyCheat(target, disc.cheats.Single(v => v.mask == (int)options), package, work);
                    }
                    else
                    {
                        Storage.Require(new FileInfo(target).Length == f.target_size, "패치된 파일 크기가 다릅니다: " + f.path);
                        RequireHash(target, f.target_sha256);
                    }
                }
                progress.Set(start + 1700);
                string iso = null;
                if (outputs.Iso || outputs.God)
                {
                    message("Disc " + disc.disc + "/3 · ISO 만드는 중");
                    string partial = Path.Combine(work, "result.iso.partial");
                    RunTool("exiso.exe", "-q -m -c " + DeltaTool.Q(extracted) + " " + DeltaTool.Q(partial), Path.Combine(work, "disc" + disc.disc + "_exiso.log"));
                    progress.Set(start + 2400); message("Disc " + disc.disc + "/3 · ISO 확인 중");
                    VerifyIso(partial, files);
                    if (outputs.Iso)
                    {
                        iso = AvailableFile(Path.Combine(parent, source.BaseName + "_repacked.iso"));
                        File.Move(partial, iso); created.Add(iso);
                    }
                    else iso = partial;
                }
                progress.Set(start + 2600);
                if (outputs.God)
                {
                    message("Disc " + disc.disc + "/3 · GOD로 변환 중");
                    if (!Directory.Exists(godRoot)) { Directory.CreateDirectory(godRoot); godCreated = true; }
                    int before = CountGodHeaders(godRoot);
                    RunTool("iso2god.exe", DeltaTool.Q(iso) + " " + DeltaTool.Q(godRoot), Path.Combine(work, "disc" + disc.disc + "_iso2god.log"));
                    Storage.Require(CountGodHeaders(godRoot) == before + 1, "GOD 변환 결과가 없습니다(Disc " + disc.disc + ").");
                }
                progress.Set(start + 3200);
                if (outputs.Xex)
                {
                    message("Disc " + disc.disc + "/3 · XEX 폴더 저장 중");
                    string xex = AvailableDirectory(Path.Combine(parent, source.BaseName + "_XEX"));
                    Directory.Move(extracted, xex); created.Add(xex);
                }
                progress.Set(start + 3266);
                return created;
            }
            catch
            {
                foreach (string path in created) TryDelete(path);
                throw;
            }
            finally { DeleteWork(work); }
        }

        // XEX·GOD 입력은 ISO 전체 해시가 없으므로 Title ID로 먼저 알린다. 도구가 실행되지 않으면 해시 검증으로 넘어간다.
        private void CheckTitle(string xex, int disc, string work)
        {
            string tool = ToolPath("xextool.exe");
            if (!File.Exists(tool)) return;
            string output;
            try { output = RunTool("xextool.exe", "-l " + DeltaTool.Q(xex), Path.Combine(work, "disc" + disc + "_xextool.log")); }
            catch (InvalidDataException e) { message(e.Message); return; }
            var match = Regex.Match(output, @"Title Id:\s*([0-9A-Fa-f]{8})");
            if (match.Success) Storage.Require(string.Equals(match.Groups[1].Value, TitleId, StringComparison.OrdinalIgnoreCase), "스타오션4 일본판 XEX가 아닙니다(Title ID " + match.Groups[1].Value.ToUpperInvariant() + ").");
        }

        private static int CountGodHeaders(string root)
        { return Directory.GetFiles(root, "*", SearchOption.AllDirectories).Count(XboxSource.IsGodHeader); }

        internal string ToolPath(string name) { return Path.Combine(toolRoot ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Tools"), name); }

        internal static string OutputPath(string source)
        {
            string full = Path.GetFullPath(source);
            return Path.Combine(Path.GetDirectoryName(full), Path.GetFileNameWithoutExtension(full) + "_repacked.iso");
        }

        // 같은 이름이 있으면 _2, _3… 으로 새로 만든다.
        internal static string AvailableFile(string desired)
        {
            if (!File.Exists(desired) && !Directory.Exists(desired)) return desired;
            string dir = Path.GetDirectoryName(desired), name = Path.GetFileNameWithoutExtension(desired), ext = Path.GetExtension(desired);
            for (int i = 2; i < 1000; i++) { string c = Path.Combine(dir, name + "_" + i + ext); if (!File.Exists(c) && !Directory.Exists(c)) return c; }
            throw new IOException("사용할 수 있는 결과 파일 이름이 없습니다: " + desired);
        }

        internal static string AvailableDirectory(string desired)
        {
            if (!File.Exists(desired) && !Directory.Exists(desired)) return desired;
            for (int i = 2; i < 1000; i++) { string c = desired + "_" + i; if (!File.Exists(c) && !Directory.Exists(c)) return c; }
            throw new IOException("사용할 수 있는 결과 폴더 이름이 없습니다: " + desired);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                else if (Directory.Exists(path) && (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) == 0) DeleteTree(path);
            }
            catch { }
        }

        private static void DeleteWork(string work)
        {
            // 이번 실행이 만든 고유 폴더 안의 것만 지운다.
            try { if (Directory.Exists(work)) DeleteTree(work); } catch { }
        }

        private static void DeleteTree(string root)
        {
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
                Storage.Require((new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) == 0, "링크 폴더가 있어 정리를 중단했습니다: " + dir);
            foreach (string temp in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                Storage.Require(Path.GetFullPath(temp).StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "임시 경로 확인 실패");
                File.SetAttributes(temp, FileAttributes.Normal); File.Delete(temp);
            }
            foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(n => n.Length)) Directory.Delete(dir);
            Directory.Delete(root);
        }

        internal void ApplyCheat(string executable, XboxCheatVariant variant, string package, string work)
        {
            Storage.Require(variant != null && variant.mask >= 0 && variant.mask <= 7 && File.Exists(executable) && new FileInfo(executable).Length == variant.source_size, "Xbox 360 치트 기준본 크기가 다릅니다.");
            RequireHash(executable, variant.source_sha256);
            if (variant.mask == 0)
            {
                Storage.Require(variant.delta == null && variant.delta_sha256 == null && variant.source_size == variant.target_size && variant.source_sha256 == variant.target_sha256, "Xbox 360 치트 미선택 정보가 잘못되었습니다.");
                return;
            }
            string delta = SafePath(package, variant.delta);
            RequireHash(delta, variant.delta_sha256);
            string pending = SafePath(work, "selected_default.xex");
            RunTool("xdelta3.exe", "-d -D -R -s " + DeltaTool.Q(executable) + " " + DeltaTool.Q(delta) + " " + DeltaTool.Q(pending), SafePath(work, "cheat.log"));
            Storage.Require(new FileInfo(pending).Length == variant.target_size, "Xbox 360 치트 적용 결과 크기가 다릅니다.");
            RequireHash(pending, variant.target_sha256);
            File.Replace(pending, executable, null);
        }
        private static void RequireHash(string path, string hash)
        { Storage.Require(File.Exists(path) && Storage.HashFile(path) == hash, "파일이 없거나 해시가 다릅니다: " + path); }

        private string RunTool(string name, string arguments, string log)
        {
            string path = ToolPath(name);
            var info = new ProcessStartInfo(path, arguments) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(log) };
            info.EnvironmentVariables.Remove("XDELTA");
            int code; string output, details;
            try
            {
                using (var process = Process.Start(info))
                {
                    var error = process.StandardError.ReadToEndAsync(); var stdout = process.StandardOutput.ReadToEndAsync(); process.WaitForExit();
                    output = stdout.GetAwaiter().GetResult(); details = error.GetAwaiter().GetResult(); code = process.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception e) { throw new InvalidDataException(name + "를 실행하지 못했습니다. " + e.Message + ToolNote(name)); }
            catch (IOException e) { throw new InvalidDataException(name + "를 실행하지 못했습니다. " + e.Message + ToolNote(name)); }
            File.WriteAllText(log, output + details, Storage.Utf8);
            if (code != 0) throw new InvalidDataException(name + " 처리에 실패했습니다. " + (details.Trim().Length > 0 ? details.Trim() : output.Trim()) + ToolNote(name));
            return output;
        }

        // 변환이 실패했을 때만 도구를 배포본과 비교해서 참고 사항으로 붙인다.
        internal string ToolNote(string name)
        {
            try
            {
                string path = ToolPath(name), expected;
                if (!File.Exists(path)) return "";
                string actual = Storage.HashFile(path);
                bool same = releasedToolHashes.TryGetValue(name, out expected) ? actual == expected
                    : string.Equals(name, "iso2god.exe", StringComparison.OrdinalIgnoreCase) ? actual == Iso2GodHash
                    : string.Equals(name, "xextool.exe", StringComparison.OrdinalIgnoreCase) ? actual == XexToolHash : true;
                return same ? "" : "\n참고: Assets\\Tools\\" + name + "가 배포본과 다릅니다.";
            }
            catch { return ""; }
        }

        internal static void VerifyIso(string path, XboxFile[] files)
        {
            using (var stream = File.OpenRead(path))
            {
                Dictionary<string, Tuple<long, long>> found;
                try { found = XdvdfsReader.ReadFiles(stream); }
                catch (InvalidDataException) { throw new InvalidDataException("결과 ISO의 파일 시스템이 잘못되었습니다."); }
                Storage.Require(found.Count == files.Length, "결과 ISO 파일 수가 다릅니다.");
                foreach (var f in files)
                {
                    Tuple<long, long> entry;
                    Storage.Require(found.TryGetValue(f.path, out entry) && entry.Item2 == f.target_size, "결과 ISO에 파일이 없거나 크기가 다릅니다: " + f.path);
                    Storage.Require(Storage.HashRange(stream, entry.Item1, entry.Item2, null) == f.target_sha256, "결과 ISO 파일 해시가 다릅니다: " + f.path);
                }
            }
        }
    }
}

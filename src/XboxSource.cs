using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SO4KoreanPatcher
{
    internal enum XboxSourceKind { Iso, Xex, God }

    // 사용자가 넣은 원본 디스크 1장: ISO 파일, XEX 폴더(default.xex가 있는 폴더), GOD 헤더 중 하나.
    internal sealed class XboxSource
    {
        private const int GodSearchDepth = 4;

        private XboxSource(XboxSourceKind kind, string path, string baseName, string outputDirectory = null)
        {
            Kind = kind; Path = path; BaseName = baseName;
            OutputDirectory = outputDirectory ?? System.IO.Path.GetDirectoryName(path);
        }

        public XboxSourceKind Kind { get; private set; }
        // ISO: ISO 파일 / XEX: default.xex가 있는 폴더 / GOD: 헤더 파일
        public string Path { get; private set; }
        // 결과물을 저장할 폴더(원본 옆)
        public string OutputDirectory { get; private set; }
        // 결과물 이름 앞부분
        public string BaseName { get; private set; }
        public string GodDataDirectory { get { return Kind == XboxSourceKind.God ? Path + ".data" : null; } }
        public string KindLabel { get { return Kind == XboxSourceKind.Xex ? "XEX" : Kind == XboxSourceKind.God ? "GOD" : "ISO"; } }
        public string DisplayName { get { return Kind == XboxSourceKind.God ? BaseName : System.IO.Path.GetFileName(Path); } }
        public bool Exists() { return Kind == XboxSourceKind.Xex ? Directory.Exists(Path) : File.Exists(Path); }

        // 하나의 경로에서 디스크를 찾는다. GOD 타이틀 폴더처럼 헤더가 여러 개면 모두 돌려준다.
        public static List<XboxSource> Detect(string path)
        {
            var found = new List<XboxSource>();
            if (string.IsNullOrEmpty(path)) return found;
            try
            {
                if (File.Exists(path))
                {
                    var source = FromFile(System.IO.Path.GetFullPath(path));
                    if (source != null) found.Add(source);
                }
                else if (Directory.Exists(path))
                {
                    string dir = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');
                    if (File.Exists(System.IO.Path.Combine(dir, "default.xex"))) found.Add(Xex(dir));
                    else foreach (string header in FindGodHeaders(dir, GodSearchDepth)) found.Add(God(header));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return found;
        }

        private static XboxSource FromFile(string file)
        {
            if (string.Equals(System.IO.Path.GetExtension(file), ".iso", StringComparison.OrdinalIgnoreCase))
                return new XboxSource(XboxSourceKind.Iso, file, System.IO.Path.GetFileNameWithoutExtension(file));
            if (string.Equals(System.IO.Path.GetFileName(file), "default.xex", StringComparison.OrdinalIgnoreCase))
                return Xex(System.IO.Path.GetDirectoryName(file));
            return IsGodHeader(file) ? God(file) : null;
        }

        private static XboxSource Xex(string folder)
        { return new XboxSource(XboxSourceKind.Xex, folder, StripSuffix(System.IO.Path.GetFileName(folder), "_XEX")); }

        private static XboxSource God(string header)
        {
            // iso2god 결과는 <타이틀 ID>\00007000\<헤더>이므로 타이틀 ID 폴더 위의 폴더 이름을 결과 이름으로 쓴다.
            string container = System.IO.Path.GetDirectoryName(header);
            string name = System.IO.Path.GetFileName(header), output = container;
            if (string.Equals(System.IO.Path.GetFileName(container), "00007000", StringComparison.OrdinalIgnoreCase))
            {
                string title = System.IO.Path.GetDirectoryName(container);
                string top = title == null ? null : System.IO.Path.GetDirectoryName(title);
                if (!string.IsNullOrEmpty(top) && System.IO.Path.GetPathRoot(top) != top)
                {
                    // 결과는 GOD 안쪽이 아니라 사용자가 넣은 GOD 폴더 옆에 만든다.
                    name = System.IO.Path.GetFileName(top) + "_" + name;
                    output = System.IO.Path.GetDirectoryName(top);
                }
                else if (title != null) output = title;
            }
            return new XboxSource(XboxSourceKind.God, header, StripSuffix(name, "_GOD"), output);
        }

        public static bool IsGodHeader(string file)
        {
            string data = file + ".data";
            return Directory.Exists(data) && File.Exists(System.IO.Path.Combine(data, "Data0000"));
        }

        private static IEnumerable<string> FindGodHeaders(string dir, int depth)
        {
            var headers = Directory.GetDirectories(dir, "*.data")
                .Select(d => d.Substring(0, d.Length - ".data".Length))
                .Where(h => File.Exists(h) && IsGodHeader(h))
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase).ToList();
            if (headers.Count > 0 || depth <= 0) return headers;
            foreach (string child in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                headers.AddRange(FindGodHeaders(child, depth - 1));
            return headers;
        }

        private static string StripSuffix(string name, string suffix)
        { return name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - suffix.Length) : name; }
    }

    // Xbox 360 디스크 이미지(XDVDFS)의 파일 목록을 읽는다. 원본 ISO에는 앞쪽에 비디오 영역이 있어서
    // 게임 영역이 시작하는 위치(XGD1/XGD2/XGD3)를 찾아 그 기준으로 읽는다.
    internal static class XdvdfsReader
    {
        private static readonly long[] PartitionOffsets = { 0, 0xFD90000L, 0x2080000L, 0x18300000L };
        private const string Magic = "MICROSOFT*XBOX*MEDIA";

        public static Dictionary<string, Tuple<long, long>> ReadFiles(Stream stream)
        {
            foreach (long partition in PartitionOffsets)
            {
                if (stream.Length < partition + 0x10000 + 28) continue;
                stream.Position = partition + 0x10000; byte[] descriptor = new byte[28]; Storage.ReadExactly(stream, descriptor, descriptor.Length);
                if (Encoding.ASCII.GetString(descriptor, 0, 20) != Magic) continue;
                var found = new Dictionary<string, Tuple<long, long>>(StringComparer.OrdinalIgnoreCase);
                ReadDirectory(stream, partition, BitConverter.ToUInt32(descriptor, 20), BitConverter.ToUInt32(descriptor, 24), "", found, new HashSet<uint>(), 0);
                return found;
            }
            throw new InvalidDataException("Xbox 360 디스크 이미지가 아닙니다.");
        }

        private static void ReadDirectory(Stream stream, long partition, uint sector, uint size, string prefix, Dictionary<string, Tuple<long, long>> found, HashSet<uint> directories, int depth)
        {
            Storage.Require(depth < 16 && size <= 16 * 1024 * 1024 && directories.Add(sector) && partition + (long)sector * 2048 <= stream.Length - size, "디스크 이미지의 디렉터리가 잘못되었습니다.");
            byte[] data = new byte[(int)size]; stream.Position = partition + (long)sector * 2048; Storage.ReadExactly(stream, data, data.Length);
            var pending = new Stack<int>(); var visited = new HashSet<int>(); if (size > 0) pending.Push(0);
            while (pending.Count > 0)
            {
                int at = pending.Pop(); Storage.Require(at >= 0 && at <= data.Length - 14 && visited.Add(at), "디스크 이미지의 디렉터리 트리가 잘못되었습니다.");
                int left = BitConverter.ToUInt16(data, at) * 4, right = BitConverter.ToUInt16(data, at + 2) * 4;
                uint sec = BitConverter.ToUInt32(data, at + 4), length = BitConverter.ToUInt32(data, at + 8); int count = data[at + 13];
                Storage.Require(at + 14 + count <= data.Length && count > 0, "디스크 이미지의 파일 이름이 잘렸습니다.");
                string name = Encoding.ASCII.GetString(data, at + 14, count);
                Storage.Require(name != "." && name != ".." && name.IndexOfAny(new[] { '/', '\\', ':', '\0' }) < 0, "디스크 이미지의 파일 이름이 잘못되었습니다.");
                if ((data[at + 12] & 16) != 0) ReadDirectory(stream, partition, sec, length, prefix + name + "/", found, directories, depth + 1);
                else
                {
                    long offset = partition + (long)sec * 2048;
                    Storage.Require(offset <= stream.Length - length && !found.ContainsKey(prefix + name), "디스크 이미지의 파일 범위가 잘못되었습니다.");
                    found.Add(prefix + name, Tuple.Create(offset, (long)length));
                }
                if (right != 0) pending.Push(right); if (left != 0) pending.Push(left);
            }
        }
    }

    // GOD(Games on Demand)의 Data0000, Data0001... 을 해시 블록을 뺀 하나의 게임 이미지처럼 읽는 스트림.
    // 임시 ISO를 만들지 않고 필요한 파일만 바로 꺼낸다(데이터 구조는 iso2god와 같음).
    //   [마스터 해시 블록 4KB] ( [서브 해시 블록 4KB] [게임 데이터 최대 204블록 x 4KB] ) x 최대 203번
    internal sealed class GodImageStream : Stream
    {
        private const int BlockSize = 0x1000;
        private const long SubpartDataSize = BlockSize * 0xCCL;
        private readonly string[] parts;
        private readonly long[] starts;
        private readonly long length;
        private FileStream current;
        private int currentIndex = -1;
        private long position;

        public GodImageStream(string dataDirectory)
        {
            var found = new List<string>();
            for (int i = 0; i < 10000; i++)
            {
                string part = System.IO.Path.Combine(dataDirectory, "Data" + i.ToString("D4"));
                if (!File.Exists(part)) break;
                found.Add(part);
            }
            Storage.Require(found.Count > 0, "GOD 데이터 파일(Data0000)을 찾을 수 없습니다: " + dataDirectory);
            parts = found.ToArray(); starts = new long[parts.Length + 1];
            for (int i = 0; i < parts.Length; i++) starts[i + 1] = starts[i] + DataLength(new FileInfo(parts[i]).Length);
            length = starts[parts.Length];
        }

        // Data 파일 하나에 들어 있는 게임 데이터 길이
        private static long DataLength(long fileLength)
        {
            long left = fileLength - BlockSize, total = 0;
            while (left > BlockSize) { left -= BlockSize; long data = Math.Min(SubpartDataSize, left); total += data; left -= data; }
            return total;
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return length; } }
        public override long Position { get { return position; } set { Storage.Require(value >= 0, "GOD 읽기 위치가 잘못되었습니다."); position = value; } }
        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? position + offset : length + offset;
            return position;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (position >= length || count <= 0) return 0;
            int index = Array.BinarySearch(starts, position);
            if (index < 0) index = ~index - 1;
            while (index < parts.Length - 1 && starts[index + 1] <= position) index++;
            long inner = position - starts[index];
            long subpart = inner / SubpartDataSize, within = inner % SubpartDataSize;
            long physical = BlockSize + subpart * (BlockSize + SubpartDataSize) + BlockSize + within;
            int take = (int)Math.Min(count, Math.Min(SubpartDataSize - within, starts[index + 1] - position));
            if (currentIndex != index)
            {
                if (current != null) current.Dispose();
                current = new FileStream(parts[index], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); currentIndex = index;
            }
            current.Position = physical;
            int read = current.Read(buffer, offset, take);
            Storage.Require(read > 0, "GOD 데이터 파일이 예상보다 짧습니다.");
            position += read; return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && current != null) { current.Dispose(); current = null; }
            base.Dispose(disposing);
        }
    }
}

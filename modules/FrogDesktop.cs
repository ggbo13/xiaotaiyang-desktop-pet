using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SunFrog
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Pixel
    {
        public int X, Y;
        public Pixel(int x, int y) { X = x; Y = y; }
    }

    public sealed class Tile
    {
        public string Key, Name, Kind;
        public Pixel Position;
        public ImageSource Image;
    }

    // 位置一律使用资源管理器的视图像素，渲染时才换算成 WPF 单位。
    public sealed class Layout
    {
        public Tile[] Tiles;
        public Pixel Step;
        public Rect[] Areas;
        public Rect[] Windows;
        public bool AutoArrange;

        public string Geometry
        {
            get
            {
                return Step.X + "," + Step.Y + "|" + string.Join("|", Areas.Select(a =>
                    (int)a.X + "," + (int)a.Y + "," + (int)a.Width + "," + (int)a.Height));
            }
        }

        public Dictionary<string, Pixel> Positions()
        {
            return Tiles.ToDictionary(t => t.Key, t => t.Position);
        }

        public int Monitor(Pixel p)
        {
            for (int i = 0; i < Areas.Length; ++i)
                if (Areas[i].Contains(p.X + Step.X * .22, p.Y + Step.Y * .25)) return i;
            throw new InvalidOperationException("有图标在工作区之外，请先把它拖回屏幕。");
        }

        public Dictionary<string, Pixel> Sorted(bool byKind)
        {
            if (AutoArrange) throw new InvalidOperationException("请在桌面右键 → 查看，取消「自动排列图标」后再试。");
            if (Tiles.Length == 0) throw new InvalidOperationException("桌面已经空啦。");
            var result = new Dictionary<string, Pixel>();
            foreach (var group in Tiles.GroupBy(t => Monitor(t.Position)))
            {
                Rect area = Areas[group.Key];
                int columns = (int)area.Width / Step.X, rows = (int)area.Height / Step.Y;
                if (group.Count() > columns * rows)
                    throw new InvalidOperationException("这个屏幕的网格放不下全部图标，请调小图标后再试。");
                // 优先沿用已有网格的起点，避免系统对齐时把整列向右推。
                int dx = Math.Max(0, group.Min(t => t.Position.X) - (int)area.X) % Step.X;
                int dy = Math.Max(0, group.Min(t => t.Position.Y) - (int)area.Y) % Step.Y;
                // 横坐标是图形的左侧，左右留白计入网格间距，最后一列仅需容纳图形。
                int x = (int)area.X + Math.Min(dx, Step.X / 2);
                int y = (int)area.Y + Math.Min(dy, (int)area.Height % Step.Y);
                int n = 0;
                foreach (Tile t in group.OrderBy(t => byKind ? t.Kind : "", StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Key, StringComparer.Ordinal))
                {
                    result.Add(t.Key, new Pixel(x + n / rows * Step.X, y + n % rows * Step.Y));
                    n++;
                }
            }
            return result;
        }

        public void Check(Layout now)
        {
            if (AutoArrange || now.AutoArrange || now.Geometry != Geometry || !Matches(now.Positions()))
                throw new InvalidOperationException("桌面或显示设置已变化，本次没有整理。");
        }

        public bool Matches(Dictionary<string, Pixel> positions)
        {
            return positions.Count == Tiles.Length && Tiles.All(t => positions.ContainsKey(t.Key)
                && positions[t.Key].Equals(t.Position));
        }

        // 仅保存标识摘要与坐标。每次写入独立快照，不覆盖此前记录。
        public void Backup(string folder)
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "frog-" + DateTime.UtcNow.Ticks + ".layout");
            using (var writer = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write)))
            {
                writer.WriteLine(Geometry);
                foreach (Tile t in Tiles) writer.WriteLine(t.Key + " " + t.Position.X + " " + t.Position.Y);
            }
        }

        public Dictionary<string, Pixel> Previous(string folder)
        {
            if (AutoArrange) throw new InvalidOperationException("请先取消桌面「自动排列图标」。");
            string file = Directory.Exists(folder) ? Directory.GetFiles(folder, "frog-*.layout")
                .OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault() : null;
            if (file == null) throw new InvalidOperationException("还没有整理前的布局。");
            string[] lines = File.ReadAllLines(file);
            if (lines.Length != Tiles.Length + 1 || lines[0] != Geometry)
                throw new InvalidOperationException("桌面图标数量或屏幕设置有变化，暂不恢复。");
            var target = new Dictionary<string, Pixel>();
            foreach (string line in lines.Skip(1))
            {
                string[] parts = line.Split(' ');
                var p = new Pixel(int.Parse(parts[1]), int.Parse(parts[2]));
                Monitor(p);
                target.Add(parts[0], p);
            }
            if (!Tiles.All(t => target.ContainsKey(t.Key)))
                throw new InvalidOperationException("桌面图标已更换或重命名，暂不恢复。");
            return target;
        }
    }

    // 通过公开的 Shell COM 接口操作视图。跳过未使用的方法时保留原有虚表顺序。
    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Services
    {
        void QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out Browser browser);
    }
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Browser
    {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB();
        void RemoveMenusSB(); void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB();
        void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }
    [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface FolderView
    {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder();
        void Item(int index, out IntPtr id);
        void ItemCount(uint flags, out int count);
        void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
        void GetItemPosition(IntPtr id, out Pixel p);
        void GetSpacing(out Pixel spacing);
        void GetDefaultSpacing();
        [PreserveSig] int GetAutoArrange();
        void SelectItem();
        void SelectAndPositionItems(uint count,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] ids,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Pixel[] positions, uint flags);
    }

    public sealed class Desktop : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public IntPtr Icon;
            public int Index;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(IntPtr id, uint attrs, out FileInfo info, uint size, uint flags);
        [DllImport("shell32.dll", PreserveSig = false)]
        static extern void SHGetNameFromIDList(IntPtr id, uint format, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback fn, IntPtr data);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo
        {
            public int Size;
            public Pixel TopLeft, BottomRight, WorkStart, WorkEnd;
            public int Flags;
        }

        // 同一显示器分别读取 WPF 所在上下文和物理像素工作区，适配左侧副屏和混合缩放。
        static Rect WorkArea(IntPtr monitor, int left, int top)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(monitor, ref info)) throw new InvalidOperationException("请检查显示器连接。");
            return new Rect(info.WorkStart.X - left, info.WorkStart.Y - top,
                info.WorkEnd.X - info.WorkStart.X, info.WorkEnd.Y - info.WorkStart.Y);
        }

        static void ReadScreens(Layout layout)
        {
            var monitors = new List<IntPtr>();
            if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, dc, r, d) => { monitors.Add(m); return true; }, IntPtr.Zero))
                throw new InvalidOperationException("无法获取屏幕范围。");
            layout.Windows = monitors.Select(m => WorkArea(m, 0, 0)).ToArray();
            IntPtr previous = IntPtr.Zero;
            try
            {
                try { previous = SetThreadDpiAwarenessContext(new IntPtr(-3)); }
                catch (EntryPointNotFoundException) { }
                int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
                layout.Areas = monitors.Select(m => WorkArea(m, left, top)).ToArray();
            }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        readonly List<IntPtr> ids = new List<IntPtr>();
        object windows, dispatch, view;
        Browser browser;
        FolderView folder;
        public Layout State { get; private set; }

        public Desktop(bool pictures)
        {
            try
            {
                windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                var refs = new ParameterModifier(5);
                refs[0] = refs[1] = refs[3] = true;
                dispatch = windows.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows,
                    new object[] { 0, null, 8, 0, 1 }, new[] { refs }, null, null);
                if (dispatch == null) throw new InvalidOperationException("无法连接 Windows 桌面。");
                Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(Browser).GUID;
                ((Services)dispatch).QueryService(ref service, ref iid, out browser);
                browser.QueryActiveShellView(out view);
                folder = (FolderView)view;
                int count;
                Pixel spacing;
                folder.ItemCount(2, out count);
                folder.GetSpacing(out spacing);
                int auto = folder.GetAutoArrange();
                Marshal.ThrowExceptionForHR(auto);
                if (spacing.X < 1 || spacing.Y < 1) throw new InvalidOperationException("无法读取图标间距。");
                State = new Layout {
                    Step = spacing, AutoArrange = auto == 0, Tiles = new Tile[count]
                };
                ReadScreens(State);
                using (var hash = SHA256.Create())
                    for (int i = 0; i < count; ++i)
                    {
                        IntPtr id;
                        folder.Item(i, out id);
                        if (id == IntPtr.Zero) throw new InvalidOperationException("桌面正在刷新，请稍后再试。");
                        ids.Add(id);
                        var tile = new Tile();
                        folder.GetItemPosition(id, out tile.Position);
                        string name;
                        SHGetNameFromIDList(id, 0x80028000, out name);
                        if (string.IsNullOrEmpty(name)) throw new InvalidOperationException("有图标无法识别，请刷新桌面。");
                        tile.Key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(name)));
                        if (pictures) ReadIcon(id, tile);
                        State.Tiles[i] = tile;
                    }
                if (State.Tiles.Select(t => t.Key).Distinct().Count() != count)
                    throw new InvalidOperationException("检测到无法区分的图标，本次没有整理。");
            }
            catch { Dispose(); throw; }
        }

        static void ReadIcon(IntPtr id, Tile tile)
        {
            FileInfo info;
            // 只向外壳请求图标、显示名和类型，不加载文档内容。
            SHGetFileInfo(id, 0, out info, (uint)Marshal.SizeOf(typeof(FileInfo)), 0x08 | 0x100 | 0x200 | 0x400);
            try
            {
                tile.Name = string.IsNullOrWhiteSpace(info.Name) ? "桌面项目" : info.Name;
                tile.Kind = info.Type ?? "";
                if (info.Icon != IntPtr.Zero)
                {
                    tile.Image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    tile.Image.Freeze();
                }
            }
            finally { if (info.Icon != IntPtr.Zero) DestroyIcon(info.Icon); }
        }

        public static Layout Read()
        {
            using (var desktop = new Desktop(true)) return desktop.State;
        }

        public static bool Apply(Layout original, Dictionary<string, Pixel> target, string backupFolder)
        {
            using (var desktop = new Desktop(false))
            {
                original.Check(desktop.State);
                if (original.Matches(target)) return false;
                var points = desktop.State.Tiles.Select(t => target[t.Key]).ToArray();
                if (backupFolder != null) original.Backup(backupFolder);
                desktop.folder.SelectAndPositionItems((uint)points.Length, desktop.ids.ToArray(), points, 0x80);
                return true;
            }
        }

        public void Dispose()
        {
            foreach (var id in ids) Marshal.FreeCoTaskMem(id);
            ids.Clear();
            foreach (object o in new object[] { view, browser, dispatch, windows })
                if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
            view = dispatch = windows = browser = null;
        }
    }
}

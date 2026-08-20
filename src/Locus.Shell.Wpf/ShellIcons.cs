using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace Locus.Shell.Wpf;

/// <summary>
/// 取 Windows 系统图标与真实缩略图:
/// 1. 本地图片文件(.png/.jpg/.bmp/.webp):直接使用 WPF BitmapImage(256px 采样)提取缩略图。
/// 2. PPT / PPTX 演示文稿:使用 Windows 原生 COM 接口 IShellItemImageFactory (配合 IID_IShellItem) 提取 PPT 首页 Slide 封面图。
/// 3. 普通文件 / 文件夹:使用 SHGetImageList / SHGetFileInfo 提取 48x48 高清系统图标。
/// 4. 彻底释放原生 GDI HBITMAP 与 HICON 句柄。
/// </summary>
internal static class ShellIcons
{
    private const uint SHGFI_ICON = 0x00000100;
    private const uint SHGFI_LARGEICON = 0x00000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x00000010;
    private const uint SHGFI_SYSICONINDEX = 0x00004000;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

    private const int SHIL_EXTRALARGE = 0x2; // 48x48 高清系统图标

    private static readonly HashSet<string> _imageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".ico"
    };

    private static readonly HashSet<string> _docThumbnailExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ppt", ".pptx", ".pot", ".potx", ".pps", ".ppsx",
        ".pdf", ".doc", ".docx"
    };

    private static readonly Dictionary<string, ImageSource?> _extensionCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource?> _pathCache = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxPathCacheSize = 300;

    private static ImageSource? _folder;

    public static ImageSource? Folder => _folder ??= FetchFolder();

    public static ImageSource? ForPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || Directory.Exists(path))
        {
            return Folder;
        }

        var ext = Path.GetExtension(path);

        // 1. 本地图片文件:优先使用 BitmapImage 提取高画质真实图片预览
        if (_imageExtensions.Contains(ext))
        {
            lock (_pathCache)
            {
                if (_pathCache.TryGetValue(path, out var cachedImg))
                {
                    return cachedImg;
                }
            }

            var localImg = LoadLocalImage(path);
            if (localImg is not null)
            {
                lock (_pathCache)
                {
                    if (_pathCache.Count >= MaxPathCacheSize) _pathCache.Clear();
                    _pathCache[path] = localImg;
                }
                return localImg;
            }
        }

        // 2. PPT 演示文稿 / PDF / 媒体文档:使用 IShellItemImageFactory 提取 PPT 首页 Slide 缩略图
        if (_docThumbnailExtensions.Contains(ext))
        {
            lock (_pathCache)
            {
                if (_pathCache.TryGetValue(path, out var cachedThumb))
                {
                    return cachedThumb;
                }
            }

            var shellThumb = FetchShellThumbnail(path);
            if (shellThumb is not null)
            {
                lock (_pathCache)
                {
                    if (_pathCache.Count >= MaxPathCacheSize) _pathCache.Clear();
                    _pathCache[path] = shellThumb;
                }
                return shellThumb;
            }
        }

        var isSpecial = string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase);

        if (isSpecial)
        {
            lock (_pathCache)
            {
                if (_pathCache.TryGetValue(path, out var cachedPathIcon))
                {
                    return cachedPathIcon;
                }
            }

            var fetched = FetchFileByPath(path);

            lock (_pathCache)
            {
                if (_pathCache.Count >= MaxPathCacheSize) _pathCache.Clear();
                _pathCache[path] = fetched;
            }

            return fetched;
        }

        var key = string.IsNullOrEmpty(ext) ? "default_file" : ext;
        lock (_extensionCache)
        {
            if (_extensionCache.TryGetValue(key, out var cachedExtIcon))
            {
                return cachedExtIcon;
            }
        }

        var extIcon = FetchByExtension(key);

        lock (_extensionCache)
        {
            _extensionCache[key] = extIcon;
        }

        return extIcon;
    }

    private static ImageSource? LoadLocalImage(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelWidth = 256;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>使用 Windows 原生 IShellItemImageFactory (IID_IShellItem) 提取 PPT 首页 / Shell 缩略图。</summary>
    private static ImageSource? FetchShellThumbnail(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;

            // 必须传入 IID_IShellItem ("4382691e-e718-42ee-bc55-a1e261c37bfe")
            var shellItemGuid = new Guid("4382691e-e718-42ee-bc55-a1e261c37bfe");
            var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, shellItemGuid, out var shellItemObj);
            if (hr == 0 && shellItemObj is IShellItemImageFactory factory)
            {
                var hr2 = factory.GetImage(new SIZE(256, 256), SIIGBF.SIIGBF_BIGGERSIZEOK, out var hBitmap);
                if (hr2 == 0 && hBitmap != IntPtr.Zero)
                {
                    var bmp = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    bmp.Freeze();
                    DeleteObject(hBitmap);
                    return bmp;
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? FetchFileByPath(string path)
    {
        try
        {
            using var icon = Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null)
            {
                return FetchByExtension(Path.GetExtension(path));
            }

            return HIconToBitmapSource(icon.Handle);
        }
        catch
        {
            return FetchByExtension(Path.GetExtension(path));
        }
    }

    private static ImageSource? FetchByExtension(string ext)
    {
        try
        {
            var dummyPath = string.IsNullOrEmpty(ext) || ext == "default_file" ? "file.tmp" : $"file{ext}";

            var hIcon = GetShellIconHandle(dummyPath, FILE_ATTRIBUTE_NORMAL, SHGFI_USEFILEATTRIBUTES);
            if (hIcon == IntPtr.Zero)
            {
                return null;
            }

            var src = HIconToBitmapSource(hIcon);
            DestroyIcon(hIcon);
            return src;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? FetchFolder()
    {
        try
        {
            var folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var hIcon = GetShellIconHandle(folderPath, FILE_ATTRIBUTE_DIRECTORY, 0);
            if (hIcon == IntPtr.Zero)
            {
                return null;
            }

            var src = HIconToBitmapSource(hIcon);
            DestroyIcon(hIcon);
            return src;
        }
        catch
        {
            return null;
        }
    }

    private static IntPtr GetShellIconHandle(string path, uint fileAttributes, uint extraFlags)
    {
        var info = new SHFILEINFO();
        var res = SHGetFileInfo(path, fileAttributes, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX | extraFlags);
        if (res != IntPtr.Zero)
        {
            var iidImageList = new Guid("46467D63-128E-4E7D-939F-50F58493C7FE");
            if (SHGetImageList(SHIL_EXTRALARGE, ref iidImageList, out var imageList) == 0 && imageList is not null)
            {
                var hIcon = IntPtr.Zero;
                imageList.GetIcon(info.iIcon, 1 /* ILD_TRANSPARENT */, ref hIcon);
                if (hIcon != IntPtr.Zero)
                {
                    return hIcon;
                }
            }
        }

        SHGetFileInfo(path, fileAttributes, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON | extraFlags);
        return info.hIcon;
    }

    private static BitmapSource? HIconToBitmapSource(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var bmp = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
        public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
    }

    [Flags]
    private enum SIIGBF
    {
        SIIGBF_RESIZETOFIT = 0x00,
        SIIGBF_BIGGERSIZEOK = 0x01,
        SIIGBF_MEMORYONLY = 0x02,
        SIIGBF_ICONONLY = 0x04,
        SIIGBF_THUMBNAILONLY = 0x08,
        SIIGBF_INCACHEONLY = 0x10
    }

    [ComImport]
    [Guid("bcc82741-6109-4579-aec1-240cc4d8697b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(
            [In, MarshalAs(UnmanagedType.Struct)] SIZE size,
            [In] SIIGBF flags,
            [Out] out IntPtr phbm);
    }

    [ComImport]
    [Guid("46467D63-128E-4E7D-939F-50F58493C7FE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
        int ReplaceIcon(int i, IntPtr hicon, ref int pi);
        int SetImageCount(int uNewCount);
        int GetImageCount(ref int pi);
        int GetItemFlags(int i, ref int dwFlags);
        int GetOverlayImage(int iIndex, ref int piIndex);
        int GetIcon(int i, int flags, ref IntPtr picon);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [In, MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        [In] IntPtr pbc,
        [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [Out, MarshalAs(UnmanagedType.Interface)] out object ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
}

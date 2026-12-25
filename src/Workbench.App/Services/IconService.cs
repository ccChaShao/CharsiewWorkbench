using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Services;

public static class IconService
{
    private const uint IconSmall = 0;
    private const uint IconLarge = 1;
    private const uint ShgfiIcon = 0x100;
    private const uint ShgfiLargeIcon = 0x0;
    private const uint ShgfiUseFileAttributes = 0x10;
    private const uint FileAttributeDirectory = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string filePath, int iconIndex, IntPtr[]? largeIcons, IntPtr[]? smallIcons, uint iconCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, out ShFileInfo psfi, uint cbFileInfo, uint uFlags);

    public static string CacheIcon(DataStore store, Guid shortcutId, string? customIconPath, string targetPath)
    {
        Directory.CreateDirectory(store.IconsDirectory);
        RemoveOldIcons(store, shortcutId);

        if (!string.IsNullOrWhiteSpace(customIconPath) && File.Exists(customIconPath))
        {
            var ext = Path.GetExtension(customIconPath).ToLowerInvariant();
            if (ext is ".ico" or ".png" or ".jpg" or ".jpeg" or ".bmp")
            {
                var fileName = $"{shortcutId:N}{ext}";
                File.Copy(customIconPath, Path.Combine(store.IconsDirectory, fileName), overwrite: true);
                return $"icons/{fileName}";
            }
        }

        var bitmap = ExtractBitmap(targetPath);
        if (bitmap is null)
        {
            return string.Empty;
        }

        var pngName = $"{shortcutId:N}.png";
        var pngPath = Path.Combine(store.IconsDirectory, pngName);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(pngPath))
        {
            encoder.Save(stream);
        }

        return $"icons/{pngName}";
    }

    public static ImageSource? LoadStoredIcon(DataStore store, ShortcutItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.IconFile))
        {
            var relative = item.IconFile.Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.Combine(store.DataDirectory, "assets", relative);
            var stored = LoadBitmap(fullPath);
            if (stored is not null)
            {
                return stored;
            }
        }

        return File.Exists(item.TargetPath) ? ExtractBitmap(item.TargetPath) : null;
    }

    public static ImageSource? LoadBitmap(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ico")
            {
                using var iconStream = File.OpenRead(path);
                var decoder = new IconBitmapDecoder(iconStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
                if (frame is not null)
                {
                    frame.Freeze();
                    return frame;
                }
            }

            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public static BitmapSource? ExtractBitmap(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var isFile = File.Exists(filePath);
        var isDirectory = Directory.Exists(filePath);
        if (!isFile && !isDirectory)
        {
            return null;
        }

        if (isFile)
        {
            var extracted = ExtractExecutableIcon(filePath);
            if (extracted is not null)
            {
                return extracted;
            }
        }

        return ExtractShellIcon(filePath, isDirectory);
    }

    private static BitmapSource? ExtractExecutableIcon(string filePath)
    {
        IntPtr[]? smallIcons = new IntPtr[1];
        IntPtr[]? largeIcons = new IntPtr[1];
        try
        {
            var count = ExtractIconEx(filePath, 0, largeIcons, smallIcons, 1);
            if (count == 0)
            {
                return null;
            }

            var handle = largeIcons[0] != IntPtr.Zero ? largeIcons[0] : smallIcons[0];
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (smallIcons[0] != IntPtr.Zero) DestroyIcon(smallIcons[0]);
            if (largeIcons[0] != IntPtr.Zero) DestroyIcon(largeIcons[0]);
        }
    }

    private static BitmapSource? ExtractShellIcon(string path, bool isDirectory)
    {
        try
        {
            var flags = ShgfiIcon | ShgfiLargeIcon;
            var attributes = 0u;
            if (isDirectory)
            {
                flags |= ShgfiUseFileAttributes;
                attributes = FileAttributeDirectory;
            }

            var result = SHGetFileInfo(path, attributes, out var info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    public static bool IsSupportedIconFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".ico" or ".png" or ".jpg" or ".jpeg" or ".bmp";
    }

    public static void RemoveCachedIcon(DataStore store, Guid shortcutId)
    {
        RemoveOldIcons(store, shortcutId);
    }

    private static void RemoveOldIcons(DataStore store, Guid shortcutId)
    {
        if (!Directory.Exists(store.IconsDirectory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(store.IconsDirectory, $"{shortcutId:N}.*"))
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
            }
        }
    }
}

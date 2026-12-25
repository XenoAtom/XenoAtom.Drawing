// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Finds the files of the fonts that are installed.</summary>
internal static partial class SystemFonts
{
    /// <summary>Folders inside of folders, below the one that is searched.</summary>
    private const int MaximumDepth = 8;

    /// <summary>Gets the files of the installed fonts, each one once.</summary>
    public static string[] GetFiles()
    {
        var files = new UnsafeHashSet<string>();
        if (OperatingSystem.IsWindows())
        {
            AddWindowsFonts(ref files);
        }
        else if (OperatingSystem.IsMacOS())
        {
            AddMacFonts(ref files);
        }
        else
        {
            return GetFreeDesktopFiles(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetEnvironmentVariable("XDG_DATA_HOME"),
                Environment.GetEnvironmentVariable("XDG_DATA_DIRS"));
        }
        return Sort(ref files);
    }

    /// <summary>Gets the files of the fonts in the folders of <see cref="GetFreeDesktopFolders"/>.</summary>
    public static string[] GetFreeDesktopFiles(string home, string? userData, string? data)
    {
        var files = new UnsafeHashSet<string>();
        foreach (var folder in GetFreeDesktopFolders(home, userData, data))
        {
            AddFolder(folder, ref files);
        }
        return Sort(ref files);
    }

    /// <summary>
    /// Gets the folders of the XDG base directory specification that can have fonts, which all desktops of Linux use, and the old folder in the
    /// home of the user.
    /// </summary>
    /// <remarks>The specification ignores a path that is not absolute. A variable with no other path counts as one that is not set.</remarks>
    /// <param name="home">The home of the user, or an empty string for a user without one.</param>
    /// <param name="userData">The value of <c>XDG_DATA_HOME</c>, if there is one.</param>
    /// <param name="data">The value of <c>XDG_DATA_DIRS</c>, if there is one: folders with a colon between them.</param>
    public static string[] GetFreeDesktopFolders(string home, string? userData, string? data)
    {
        var hasHome = Path.IsPathFullyQualified(home);
        var folders = new UnsafeList<string>();
        if (Path.IsPathFullyQualified(userData ?? ""))
        {
            folders.Add(Path.Combine(userData!, "fonts"));
        }
        else if (hasHome)
        {
            folders.Add(Path.Combine(home, ".local", "share", "fonts"));
        }
        if (hasHome)
        {
            folders.Add(Path.Combine(home, ".fonts"));
        }

        var count = folders.Count;
        foreach (var folder in (data ?? "").Split(':'))
        {
            if (Path.IsPathFullyQualified(folder))
            {
                folders.Add(Path.Combine(folder, "fonts"));
            }
        }
        if (folders.Count == count)
        {
            folders.Add("/usr/local/share/fonts");
            folders.Add("/usr/share/fonts");
        }
        return folders.AsSpan().ToArray();
    }

    /// <summary>Gets the files of the fonts in a folder and in the folders in it.</summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static string[] GetFiles(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The folder '{folder}' does not exist.");
        }

        var files = new UnsafeHashSet<string>();
        AddFolder(folder, ref files);
        return Sort(ref files);
    }

    /// <summary>Sorts the files, because their order decides between two equal fonts, and each file system has its own one.</summary>
    private static string[] Sort(ref UnsafeHashSet<string> files)
    {
        var sorted = new string[files.Count];
        files.CopyTo(sorted);
        sorted.AsSpan().Sort(StringComparer.Ordinal);
        return sorted;
    }

    /// <summary>Adds the fonts of a folder and of the folders in it. What cannot be read is left out.</summary>
    private static void AddFolder(string folder, ref UnsafeHashSet<string> files)
    {
        // The folder of a user without a home is a relative path.
        if (Path.IsPathFullyQualified(folder))
        {
            var visited = new UnsafeHashSet<string>();
            AddFolder(folder, ref files, ref visited, MaximumDepth);
        }
    }

    private static void AddFolder(string folder, ref UnsafeHashSet<string> files, ref UnsafeHashSet<string> visited, int depth)
    {
        try
        {
            // Links are followed, because some systems have nothing else in their folders. A link can also lead back.
            var target = new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(folder);
            if (!visited.Add(target))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (IsFontFile(file))
                {
                    files.Add(file);
                }
            }
            if (depth > 0)
            {
                foreach (var child in Directory.EnumerateDirectories(folder))
                {
                    AddFolder(child, ref files, ref visited, depth - 1);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder does not exist, or is not for this user.
        }
    }

    private static bool IsFontFile(string path)
    {
        var extension = Path.GetExtension(path.AsSpan());
        return extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".otf", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".ttc", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".otc", StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsFonts(ref UnsafeHashSet<string> files)
    {
        var systemFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        AddFolder(systemFolder, ref files);
        AddFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"), ref files);

        // A font can also be installed as a link to a file that is somewhere else.
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            try
            {
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts");
                foreach (var name in key?.GetValueNames() ?? [])
                {
                    if (key!.GetValue(name) is string file && Path.IsPathFullyQualified(file) && IsFontFile(file) && File.Exists(file))
                    {
                        files.Add(file);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // The folders have most fonts.
            }
        }
    }

    [SupportedOSPlatform("macos")]
    private static unsafe void AddMacFonts(ref UnsafeHashSet<string> files)
    {
        // Core Text knows the fonts that macOS has downloaded, but it does not name the ones of the user interface. The folder has them.
        AddFolder("/System/Library/Fonts", ref files);
        AddFolder("/Library/Fonts", ref files);
        AddFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Fonts"), ref files);

        var urls = CTFontManagerCopyAvailableFontURLs();
        if (urls == 0)
        {
            return;
        }

        Span<byte> buffer = stackalloc byte[4096];
        var count = CFArrayGetCount(urls);
        for (nint i = 0; i < count; i++)
        {
            fixed (byte* path = buffer)
            {
                if (CFURLGetFileSystemRepresentation(CFArrayGetValueAtIndex(urls, i), 1, path, buffer.Length) != 0
                    && Marshal.PtrToStringUTF8((nint)path) is { } file
                    && IsFontFile(file))
                {
                    files.Add(file);
                }
            }
        }
        CFRelease(urls);
    }

    [LibraryImport("/System/Library/Frameworks/CoreText.framework/CoreText")]
    private static partial nint CTFontManagerCopyAvailableFontURLs();

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial nint CFArrayGetCount(nint array);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial nint CFArrayGetValueAtIndex(nint array, nint index);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static unsafe partial byte CFURLGetFileSystemRepresentation(nint url, byte resolveAgainstBase, byte* buffer, nint size);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(nint value);
}

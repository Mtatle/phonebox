#if WINDOWS
using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace PhoneBox.Agent;

internal static class WindowsMediaSource
{
    internal static async Task<(string Name, string? Icon)> Resolve(string id, string fallback, CancellationToken ct)
    {
        if (id.Contains('!'))
        {
            try
            {
                var display = AppInfo.GetFromAppUserModelId(id).DisplayInfo;
                fallback = display.DisplayName;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(1000);
                var logo = await MediaMonitor.ReadArt(display.GetLogo(new Windows.Foundation.Size(32, 32)), deadline.Token, 16 * 1024);
                if (logo?.Mime == "image/png") return (fallback, Convert.ToBase64String(logo.Bytes));
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }

        var (name, path) = RegisteredApp(id);
        var icon = path is not null && LocalExe(path) ? ShortcutIcons.WindowsFileIcon(path) : null;
        return (name ?? fallback, icon is { Length: > 0 and <= 16 * 1024 } ? Convert.ToBase64String(icon) : null);
    }

    // AppsFolder is the same registration used by Start. Gecko-based browsers can use a hash of their
    // install directory as the ID, so neither the ID nor its shape identifies a browser on its own.
    private static (string? Name, string? Path) RegisteredApp(string id)
    {
        dynamic? shell = null, folder = null, item = null, items = null;
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return default;
            shell = Activator.CreateInstance(type);
            folder = shell?.NameSpace("shell:AppsFolder");
            if (folder is null) return default;
            // Treat the session ID as a lookup key. Passing it to ParseName could make the shell resolve a path.
            var matchFileName = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && id == Path.GetFileName(id);
            items = folder.Items();
            (string? Name, string? Path) match = default;
            var ambiguous = false;
            for (var i = 0; i < (int)items.Count; i++)
            {
                item = items.Item(i);
                try
                {
                    if (item is null) continue;
                    if (string.Equals(item.Path as string, id, StringComparison.OrdinalIgnoreCase)) return ReadItem((object)item);
                    if (!matchFileName) continue;
                    var candidate = ReadItem((object)item);
                    if (!id.Equals(Path.GetFileName(candidate.Path), StringComparison.OrdinalIgnoreCase)) continue;
                    ambiguous |= match.Path is not null && !match.Path.Equals(candidate.Path, StringComparison.OrdinalIgnoreCase);
                    match = candidate;
                }
                finally { Release(item); item = null; }
            }
            return ambiguous ? default : match;
        }
        catch { return default; }
        finally
        {
            Release(item);
            Release(items);
            Release(folder);
            Release(shell);
        }
    }

    private static (string? Name, string? Path) ReadItem(dynamic item)
    {
        var name = item.Name as string;
        var path = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
        return (string.IsNullOrWhiteSpace(name) ? null : name, path);
    }

    private static bool LocalExe(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && OtherGames.Local(path)
        && !path.AsSpan(2).Contains(':')
        && OtherGames.Usable(Path.GetDirectoryName(path));

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
#endif

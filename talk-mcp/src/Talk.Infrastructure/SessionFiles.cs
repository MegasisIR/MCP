using System.Text.Json;

namespace Talk.Infrastructure;

public sealed record StoredCookie(string Name, string Value, string Domain, string? Path = null, double? Expires = null);

public sealed class SessionFiles(TalkSettings settings)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { WriteIndented = true, IndentSize = 1 };
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public StoredCookie[] ReadCookies()
    {
        try { return JsonSerializer.Deserialize<StoredCookie[]>(File.ReadAllText(settings.CookieFile), Json) ?? []; }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public static string CookieHeader(IEnumerable<StoredCookie> cookies) => string.Join("; ",
        cookies.Where(cookie => !string.IsNullOrEmpty(cookie?.Name) && !string.IsNullOrEmpty(cookie.Value))
            .Select(cookie => $"{cookie.Name}={cookie.Value}"));

    public void SaveCookies(StoredCookie[] cookies) => Write(settings.CookieFile, JsonSerializer.Serialize(cookies, Json));

    public string? ReadToken()
    {
        try { return File.ReadAllText(settings.TokenFile).Trim() is { Length: > 0 } token ? token : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    public void SaveToken(string token) => Write(settings.TokenFile, token);
    public void ClearToken() => File.Delete(settings.TokenFile);

    private void Write(string path, string content)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(settings.DirectoryPath);
        else
        {
            const UnixFileMode directoryMode = PrivateFile | UnixFileMode.UserExecute;
            Directory.CreateDirectory(settings.DirectoryPath, directoryMode);
            File.SetUnixFileMode(settings.DirectoryPath, directoryMode);
            options.UnixCreateMode = PrivateFile;
        }
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var writer = new StreamWriter(new FileStream(temporary, options))) writer.WriteLine(content);
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }
}

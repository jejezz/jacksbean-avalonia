using System.Security.Cryptography;

namespace JackBean.Services.Notes;

/// <summary>동기화하는 파일의 이름과 내용 비교 규칙. 이름은 `notes/…`·`assets/…` 로 적는다. 폰 앱과 같아야 한다.</summary>
public static class NoteFiles
{
    /// <summary>Drive 의 파일 이름은 무엇이든 될 수 있다 — 폴더 밖을 가리키거나 저장할 수 없는 이름은 받지 않는다.</summary>
    public static bool IsSafeName(string name) =>
        name.Length > 0 && !name.StartsWith('.') && !name.Any(c => c < ' ' || "\\/:*?\"<>|".Contains(c));

    public static bool IsNote(string rel) => rel.StartsWith("notes/", StringComparison.Ordinal);

    public static bool IsTracked(string rel)
    {
        var slash = rel.IndexOf('/');
        if (slash < 0) return false;
        var (folder, name) = (rel[..slash], rel[(slash + 1)..]);
        if (!IsSafeName(name)) return false;
        return folder == "notes" ? name.EndsWith(".md", StringComparison.Ordinal) && name != NoteStore.MovedNotice
            : folder == "assets" && !name.EndsWith(".tmp", StringComparison.Ordinal);
    }

    public static string NameOf(string rel) => rel[(rel.IndexOf('/') + 1)..];

    public static string NoteId(string rel) => rel["notes/".Length..^".md".Length];

    /// <summary>메모는 줄바꿈을 LF 로 맞춰 비교하고 올린다. 이미지는 그대로.</summary>
    public static byte[] Canonical(string rel, byte[] bytes)
    {
        if (!rel.EndsWith(".md", StringComparison.Ordinal) || bytes.AsSpan().IndexOf("\r\n"u8) < 0) return bytes;
        var result = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
            if (!(bytes[i] == '\r' && i + 1 < bytes.Length && bytes[i + 1] == '\n')) result.Add(bytes[i]);
        return [.. result];
    }

    public static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));

    public static string Hash(string rel, byte[] bytes) => Md5(Canonical(rel, bytes));

    public static string MimeOf(string rel) => Path.GetExtension(rel).ToLowerInvariant() switch
    {
        ".md" => "text/markdown",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".heic" => "image/heic",
        _ => "application/octet-stream",
    };
}

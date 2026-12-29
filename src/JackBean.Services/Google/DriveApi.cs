using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Services.Sync;

namespace JackBean.Services.Google;

/// <param name="Revision">내용의 버전(headRevisionId).</param>
public sealed record DriveFile(string Id, string Revision, bool Trashed);

/// <summary>
/// 필요한 Google Drive REST(v3) 호출만. 파일은 이름이 아니라 앱 표식(appProperties `jacksbean`)으로 찾는다 — 사용자가 이름을 바꾸거나 옮겨도 된다.
/// 권한이 `drive.file` 이라 이 앱이 만든 파일만 보인다.
/// </summary>
public sealed class DriveApi(GoogleAuth auth, HttpMessageHandler? handler = null) : IDisposable
{
    private const string Api = "https://www.googleapis.com/drive/v3";
    private const string Upload = "https://www.googleapis.com/upload/drive/v3";
    private const string FolderType = "application/vnd.google-apps.folder";
    private const string FolderName = "Jack’s Bean";
    private const string Fields = "id,headRevisionId,trashed";

    private readonly HttpClient _http = new(handler ?? new HttpClientHandler(), disposeHandler: handler == null) { Timeout = TimeSpan.FromSeconds(30) };

    public void Dispose() => _http.Dispose();

    /// <summary>로그인한 계정(표시용).</summary>
    public async Task<string> AccountAsync(CancellationToken ct = default)
    {
        var user = (await JsonAsync(HttpMethod.Get, $"{Api}/about?fields=user(emailAddress,displayName)", null, ct))["user"];
        return (string?)user?["emailAddress"] ?? (string?)user?["displayName"] ?? "Google";
    }

    /// <summary>표식이 <paramref name="tag"/> 인 파일들. 만든 순서(같으면 ID 순)라 어느 PC 에서나 첫 파일이 같다. 휴지통에 있는 것은 뺀다.</summary>
    public async Task<IReadOnlyList<DriveFile>> FindAsync(string tag, CancellationToken ct = default)
    {
        var q = $"appProperties has {{ key='jacksbean' and value='{tag}' }} and trashed=false";
        var j = await JsonAsync(HttpMethod.Get, $"{Api}/files?" + GoogleAuth.Query(new() { ["q"] = q, ["spaces"] = "drive", ["pageSize"] = "100", ["fields"] = $"files({Fields},createdTime)" }), null, ct);
        return (j["files"] as JsonArray ?? []).OfType<JsonObject>()
            .OrderBy(f => (string?)f["createdTime"], StringComparer.Ordinal).ThenBy(f => (string?)f["id"], StringComparer.Ordinal)
            .Select(ToFile).ToList();
    }

    /// <summary>파일 하나의 지금 상태. 없으면 null.</summary>
    public async Task<DriveFile?> GetAsync(string id, CancellationToken ct = default)
    {
        try { return ToFile(await JsonAsync(HttpMethod.Get, $"{Api}/files/{id}?fields={Fields}", null, ct)); }
        catch (RemoteException e) when (e.StatusCode == 404) { return null; }
    }

    /// <summary>그 버전의 내용.</summary>
    public Task<string> ReadAsync(string id, string revision, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Get, $"{Api}/files/{id}/revisions/{revision}?alt=media", null, ct);

    /// <summary>파일의 버전 ID 를 오래된 것부터.</summary>
    public async Task<IReadOnlyList<string>> RevisionsAsync(string id, CancellationToken ct = default)
    {
        var j = await JsonAsync(HttpMethod.Get, $"{Api}/files/{id}/revisions?pageSize=1000&fields=revisions(id,modifiedTime)", null, ct);
        return (j["revisions"] as JsonArray ?? []).OfType<JsonObject>()
            .OrderBy(r => (string?)r["modifiedTime"], StringComparer.Ordinal).Select(r => (string)r["id"]!).ToList();
    }

    /// <summary>앱 폴더(없으면 만든다) 안에 새 파일을 만든다.</summary>
    public async Task<DriveFile> CreateAsync(string name, string text, string appVersion, CancellationToken ct = default)
    {
        var folder = (await FindAsync("folder", ct)).FirstOrDefault()?.Id
            ?? (string)(await JsonAsync(HttpMethod.Post, $"{Api}/files?fields=id",
                () => Json(new JsonObject { ["name"] = FolderName, ["mimeType"] = FolderType, ["appProperties"] = new JsonObject { ["jacksbean"] = "folder" } }), ct))["id"]!;
        var meta = new JsonObject
        {
            ["name"] = name, ["mimeType"] = "application/json", ["parents"] = new JsonArray((JsonNode)folder),
            ["appProperties"] = new JsonObject { ["jacksbean"] = name, ["app"] = appVersion },
        };
        return ToFile(await JsonAsync(HttpMethod.Post, $"{Upload}/files?uploadType=multipart&fields={Fields}", () => Multipart(meta, text), ct));
    }

    /// <summary>내용을 바꾼다. Drive 에는 "그사이 바뀌지 않았으면"(If-Match)이 없다 — 부르는 쪽이 버전 기록으로 확인한다.</summary>
    public async Task<DriveFile> UpdateAsync(string id, string text, string appVersion, CancellationToken ct = default)
    {
        var meta = new JsonObject { ["appProperties"] = new JsonObject { ["app"] = appVersion } };
        return ToFile(await JsonAsync(HttpMethod.Patch, $"{Upload}/files/{id}?uploadType=multipart&fields={Fields}", () => Multipart(meta, text), ct));
    }

    /// <summary>휴지통으로 옮긴다(완전히 지우지 않는다).</summary>
    public Task TrashAsync(string id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Patch, $"{Api}/files/{id}?fields=id", () => Json(new JsonObject { ["trashed"] = true }), ct);

    private static DriveFile ToFile(JsonObject j) => new((string)j["id"]!, (string?)j["headRevisionId"] ?? "", (bool?)j["trashed"] ?? false);

    private static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static StringContent Multipart(JsonObject meta, string text)
    {
        var boundary = "jb" + Guid.NewGuid().ToString("N");
        var content = new StringContent(
            $"--{boundary}\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n{meta.ToJsonString()}\r\n--{boundary}\r\nContent-Type: application/json\r\n\r\n{text}\r\n--{boundary}--\r\n",
            new UTF8Encoding(false));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/related; boundary={boundary}");
        return content;
    }

    private async Task<JsonObject> JsonAsync(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct)
    {
        try { return JsonNode.Parse(await SendAsync(method, url, content, ct)) as JsonObject ?? throw new RemoteException("Google Drive 의 응답을 읽지 못했습니다"); }
        catch (JsonException) { throw new RemoteException("Google Drive 의 응답을 읽지 못했습니다"); }
    }

    private async Task<string> SendAsync(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, url) { Content = content?.Invoke() };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await auth.AccessTokenAsync(ct));
            HttpResponseMessage res;
            try { res = await _http.SendAsync(request, ct); }
            catch (HttpRequestException e) { throw new RemoteException($"네트워크에 연결하지 못했습니다: {e.Message}", offline: true); }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new RemoteException("Google Drive 의 응답이 늦어 중단했습니다", offline: true); }
            using (res)
            {
                var text = await res.Content.ReadAsStringAsync(ct);
                if (res.IsSuccessStatusCode) return text;
                if (res.StatusCode == HttpStatusCode.Unauthorized) auth.InvalidateAccess();
                if (res.StatusCode == HttpStatusCode.Unauthorized && attempt == 1) continue;   // 액세스 토큰만 만료됐다 — 새로 받아 한 번 더

                JsonNode? error = null;
                try { error = JsonNode.Parse(text)?["error"]; } catch (JsonException) { }
                var reason = error is JsonObject o ? (string?)(o["errors"] as JsonArray)?.FirstOrDefault()?["reason"] : null;
                throw reason switch
                {
                    "insufficientPermissions" => new RemoteException("Google Drive 권한이 없습니다", 401),   // 다시 로그인해 허용하면 된다
                    "storageQuotaExceeded" => new RemoteException("Google Drive 의 저장 공간이 가득 찼습니다", (int)res.StatusCode),
                    "rateLimitExceeded" or "userRateLimitExceeded" => new RemoteException("Google Drive 가 바쁩니다. 잠시 뒤에 다시 해 주세요", (int)res.StatusCode),
                    _ => new RemoteException($"Google Drive {(int)res.StatusCode}{(reason == null ? "" : ": " + reason)}", (int)res.StatusCode),
                };
            }
        }
    }
}

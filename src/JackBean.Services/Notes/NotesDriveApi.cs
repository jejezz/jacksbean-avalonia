using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using JackBean.Services.Google;
using JackBean.Services.Sync;

namespace JackBean.Services.Notes;

/// <param name="Md5">내용의 MD5. 폴더면 null.</param>
public sealed record NotesDriveFile(string Id, string Name, string? Md5, string Created, IReadOnlyList<string> Parents, bool Trashed, IReadOnlyDictionary<string, string> Props);

/// <summary>메모 하나의 과거 버전(동기화한 때마다 하나).</summary>
public sealed record NoteVersion(string Id, DateTimeOffset Time);

/// <summary>
/// 메모 동기화에 필요한 Google Drive REST(v3) 호출. 정책 동기화의 <see cref="DriveApi"/> 와 달리 이미지가 있어 바이트로 주고받고,
/// 파일이 많아 여러 쪽의 목록과 잠깐의 실패를 다룬다.
/// </summary>
public sealed class NotesDriveApi : IDisposable
{
    private const string Files = "https://www.googleapis.com/drive/v3/files";
    private const string UploadFiles = "https://www.googleapis.com/upload/drive/v3/files";
    private const string FolderType = "application/vnd.google-apps.folder";
    private const string Fields = "id,name,md5Checksum,createdTime,parents,trashed,appProperties";

    private readonly GoogleAuth _auth;
    private readonly HttpClient _http;
    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    /// <param name="handler">시험에서 가짜 서버를 끼워 넣는다.</param>
    public NotesDriveApi(GoogleAuth auth, HttpMessageHandler? handler = null, IReadOnlyList<TimeSpan>? retryDelays = null)
    {
        _auth = auth;
        _http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler == null) { Timeout = TimeSpan.FromSeconds(60) };
        _retryDelays = retryDelays ?? [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(8)];
    }

    public void Dispose()
    {
        _http.Dispose();
        _tokenGate.Dispose();
    }

    /// <summary>로그인한 계정의 바뀌지 않는 ID.</summary>
    public async Task<string> UserIdAsync(CancellationToken ct) =>
        (string?)(await JsonAsync(HttpMethod.Get, "https://www.googleapis.com/drive/v3/about?fields=user(permissionId)", null, ct))["user"]?["permissionId"]
        ?? throw new RemoteException("Google Drive 의 응답을 읽지 못했습니다");

    public async Task<List<NotesDriveFile>> ListAsync(string query, CancellationToken ct)
    {
        var result = new List<NotesDriveFile>();
        string? page = null;
        do
        {
            var ask = new Dictionary<string, string> { ["q"] = query, ["pageSize"] = "1000", ["spaces"] = "drive", ["fields"] = $"nextPageToken,incompleteSearch,files({Fields})" };
            if (page != null) ask["pageToken"] = page;
            var j = await JsonAsync(HttpMethod.Get, $"{Files}?{GoogleAuth.Query(ask)}", null, ct);
            // 일부만 온 목록을 믿으면 "없는 파일 = 지워진 파일"로 오해한다.
            if ((bool?)j["incompleteSearch"] == true) throw new RemoteException("Google Drive 가 목록을 다 주지 않았습니다. 잠시 뒤에 다시 해 주세요", offline: true);
            result.AddRange((j["files"] as JsonArray ?? []).OfType<JsonObject>().Select(ToFile));
            page = (string?)j["nextPageToken"];
        } while (page != null);
        return result;
    }

    /// <summary>없으면 null.</summary>
    public async Task<NotesDriveFile?> GetAsync(string id, CancellationToken ct)
    {
        try { return ToFile(await JsonAsync(HttpMethod.Get, $"{Files}/{id}?fields={Fields}", null, ct)); }
        catch (RemoteException e) when (e.StatusCode == 404) { return null; }
    }

    public Task<byte[]> DownloadAsync(string id, CancellationToken ct) => SendAsync(HttpMethod.Get, $"{Files}/{id}?alt=media", null, ct);

    public async Task<NotesDriveFile> CreateFolderAsync(string name, string? parent, JsonObject props, CancellationToken ct)
    {
        var meta = new JsonObject { ["name"] = name, ["mimeType"] = FolderType, ["appProperties"] = props };
        if (parent != null) meta["parents"] = new JsonArray((JsonNode)parent);
        return ToFile(await JsonAsync(HttpMethod.Post, $"{Files}?fields={Fields}", () => Json(meta), ct));
    }

    /// <param name="id">null 이면 <paramref name="parent"/> 안에 새로 만들고, 있으면 내용을 바꾼다.</param>
    /// <param name="keepRevision">Drive 가 이 버전을 30일 뒤에 정리하지 않게 한다(버전 기록).</param>
    public async Task<NotesDriveFile> UploadAsync(string? id, string parent, string name, string mime, byte[] bytes, JsonObject props, bool keepRevision, CancellationToken ct)
    {
        var meta = new JsonObject { ["name"] = name, ["appProperties"] = props };
        if (id == null) meta["parents"] = new JsonArray((JsonNode)parent);
        var head = meta.ToJsonString();
        async Task<NotesDriveFile> Send(bool keep) => ToFile(await JsonAsync(
            id == null ? HttpMethod.Post : HttpMethod.Patch,
            $"{UploadFiles}{(id == null ? "" : "/" + id)}?uploadType=multipart&fields={Fields}{(keep ? "&keepRevisionForever=true" : "")}",
            () => Multipart(head, mime, bytes), ct));
        try { return await Send(keepRevision); }
        // 영구 보관은 파일당 200개까지다. 한도에 걸려도 저장은 되어야 한다.
        catch (RemoteException e) when (keepRevision && e.StatusCode is 400 or 403) { return await Send(false); }
    }

    /// <summary>휴지통으로 옮긴다(Drive 에서 30일 동안 되살릴 수 있다).</summary>
    public Task TrashAsync(string id, CancellationToken ct) =>
        SendAsync(HttpMethod.Patch, $"{Files}/{id}?fields=id", () => Json(new JsonObject { ["trashed"] = true }), ct);

    /// <summary>최근 것부터.</summary>
    public async Task<IReadOnlyList<NoteVersion>> RevisionsAsync(string id, CancellationToken ct)
    {
        var result = new List<NoteVersion>();
        string? page = null;
        do
        {
            var j = await JsonAsync(HttpMethod.Get, $"{Files}/{id}/revisions?pageSize=1000&fields=nextPageToken,revisions(id,modifiedTime){(page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page))}", null, ct);
            result.AddRange((j["revisions"] as JsonArray ?? []).OfType<JsonObject>()
                .Select(r => new NoteVersion((string)r["id"]!, DateTimeOffset.Parse((string)r["modifiedTime"]!, CultureInfo.InvariantCulture))));
            page = (string?)j["nextPageToken"];
        } while (page != null);
        result.Reverse();
        return result;
    }

    public Task<byte[]> DownloadRevisionAsync(string id, string revision, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"{Files}/{id}/revisions/{revision}?alt=media", null, ct);

    private static NotesDriveFile ToFile(JsonObject j) => new(
        (string)j["id"]!, (string?)j["name"] ?? "", (string?)j["md5Checksum"], (string?)j["createdTime"] ?? "",
        (j["parents"] as JsonArray ?? []).Select(p => (string)p!).ToList(), (bool?)j["trashed"] ?? false,
        (j["appProperties"] as JsonObject ?? []).ToDictionary(p => p.Key, p => (string?)p.Value ?? ""));

    private static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static ByteArrayContent Multipart(string meta, string mime, byte[] bytes)
    {
        var boundary = "mp" + Guid.NewGuid().ToString("N");
        byte[] body =
        [
            .. Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n{meta}\r\n--{boundary}\r\nContent-Type: {mime}\r\n\r\n"),
            .. bytes,
            .. Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n"),
        ];
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/related; boundary={boundary}");
        return content;
    }

    private async Task<JsonObject> JsonAsync(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct)
    {
        var bytes = await SendAsync(method, url, content, ct);
        try { return JsonNode.Parse(bytes) as JsonObject ?? throw new RemoteException("Google Drive 의 응답을 읽지 못했습니다"); }
        catch (JsonException) { throw new RemoteException("Google Drive 의 응답을 읽지 못했습니다"); }
    }

    /// <summary>여러 요청이 함께 토큰을 갱신하지 않게 한 번에 하나만. 서버가 거절한 토큰이 아직 쓰이고 있을 때만 버린다.</summary>
    private async Task<string> TokenAsync(string? rejected, CancellationToken ct)
    {
        await _tokenGate.WaitAsync(ct);
        try
        {
            var token = await _auth.AccessTokenAsync(ct);
            if (token != rejected) return token;
            _auth.InvalidateAccess();
            return await _auth.AccessTokenAsync(ct);
        }
        finally { _tokenGate.Release(); }
    }

    private async Task<byte[]> SendAsync(HttpMethod method, string url, Func<HttpContent>? content, CancellationToken ct)
    {
        string? rejected = null;
        for (var attempt = 0; ;)
        {
            var token = await TokenAsync(rejected, ct);
            RemoteException error;
            bool retry;
            try
            {
                using var request = new HttpRequestMessage(method, url) { Content = content?.Invoke() };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var res = await _http.SendAsync(request, ct);
                var bytes = await res.Content.ReadAsByteArrayAsync(ct);
                if (res.IsSuccessStatusCode) return bytes;
                if (res.StatusCode == HttpStatusCode.Unauthorized && rejected == null)
                {
                    rejected = token;   // 액세스 토큰만 만료됐다 — 새로 받아 한 번 더
                    continue;
                }
                (error, retry) = Failure((int)res.StatusCode, bytes);
            }
            catch (Exception e) when (e is HttpRequestException or IOException) { (error, retry) = (new RemoteException($"네트워크에 연결하지 못했습니다: {e.Message}", offline: true), true); }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { (error, retry) = (new RemoteException("Google Drive 의 응답이 늦어 중단했습니다", offline: true), true); }
            if (!retry || attempt >= _retryDelays.Count) throw error;
            await Task.Delay(_retryDelays[attempt++], ct);
        }
    }

    private static (RemoteException Error, bool Retry) Failure(int status, byte[] body)
    {
        string? reason = null;
        try { reason = (string?)((JsonNode.Parse(body) as JsonObject)?["error"] as JsonObject)?["errors"]?[0]?["reason"]; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentOutOfRangeException) { /* 오류 글이 JSON 이 아니다 */ }
        if (status >= 500 || status == 429 || (status == 403 && reason?.Contains("ratelimit", StringComparison.OrdinalIgnoreCase) == true))
            return (new RemoteException("Google Drive 가 바쁩니다. 잠시 뒤에 다시 해 주세요", status, offline: true), true);
        return (reason switch
        {
            "insufficientPermissions" => new RemoteException("Google Drive 권한이 없습니다", 401),
            "storageQuotaExceeded" => new RemoteException("Google Drive 의 저장 공간이 가득 찼습니다", status),
            _ => new RemoteException($"Google Drive {status}{(reason == null ? "" : ": " + reason)}", status),
        }, false);
    }
}

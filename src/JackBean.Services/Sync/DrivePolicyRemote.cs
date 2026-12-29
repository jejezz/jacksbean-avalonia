using JackBean.Services.Google;

namespace JackBean.Services.Sync;

/// <summary>
/// Google Drive 의 정책 파일 하나. Drive 에는 조건부 쓰기가 없어서 두 번 확인한다: 올리기 직전에 버전이 그대로인지 보고,
/// 올린 뒤 버전 기록에서 "내가 읽은 것"과 "내가 올린 것" 사이에 낀 버전(내가 덮어쓴 것)을 찾아 돌려준다.
/// </summary>
public sealed class DrivePolicyRemote(DriveApi api, string name, string appVersion) : IPolicyRemote
{
    public async Task<RemotePolicy?> GetAsync(CancellationToken ct)
    {
        var all = new List<RemotePolicy>();
        // 두 PC 가 동시에 처음 올리면 파일이 둘 생길 수 있다. 먼저 만든 것을 쓰고 나머지는 합친 뒤 치운다.
        foreach (var f in await api.FindAsync(name, ct)) all.Add(new RemotePolicy(f.Id, f.Revision, await api.ReadAsync(f.Id, f.Revision, ct)));
        return all.Count == 0 ? null : all[0] with { Duplicates = all.Skip(1).ToList() };
    }

    public async Task<RemoteWrite> PutAsync(string text, RemotePolicy? read, CancellationToken ct)
    {
        if (read == null)
        {
            var created = await api.CreateAsync(name, text, appVersion, ct);
            return new RemoteWrite(created.Id, created.Revision, []);
        }
        var now = await api.GetAsync(read.Id, ct);
        if (now == null || now.Trashed || now.Revision != read.Version) throw new RemoteConflictException("원격이 그 사이에 바뀌었습니다");
        var written = await api.UpdateAsync(read.Id, text, appVersion, ct);

        var overwritten = new List<string>();
        try
        {
            var revisions = await api.RevisionsAsync(read.Id, ct);
            var from = revisions.ToList().IndexOf(read.Version);
            var to = revisions.ToList().IndexOf(written.Revision);
            if (from >= 0)
                for (var i = from + 1; i < to; i++) overwritten.Add(await api.ReadAsync(read.Id, revisions[i], ct));
        }
        catch (RemoteException) { /* 올리기는 끝났다. 확인만 못 한 것이라 실패로 치지 않는다 */ }
        return new RemoteWrite(read.Id, written.Revision, overwritten);
    }

    public Task DiscardAsync(string id, CancellationToken ct) => api.TrashAsync(id, ct);
}

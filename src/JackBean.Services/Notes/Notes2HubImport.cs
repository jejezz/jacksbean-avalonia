namespace JackBean.Services.Notes;

/// <param name="Drafts">저장하지 않은 초안의 수.</param>
public sealed record Notes2HubImportResult(int Notes, int Assets, int Drafts);

/// <summary>
/// 이 PC 의 데스크톱 Notes2Hub 가 쓰던 메모를 한 번 복사해 온다. 원본은 읽기만 하므로 옮기는 동안 두 앱을 함께 써도 된다(Drive 에서는 서로 다른 기기다).
/// 동기화 기준(`drive_state.json`)도 가져와서 첫 동기화가 모든 메모를 충돌로 보지 않게 한다.
/// </summary>
public static class Notes2HubImport
{
    /// <summary>Notes2Hub 의 데이터 폴더: Windows `%APPDATA%\Notes2Hub`, macOS `~/Library/Application Support/Notes2Hub`, Linux `~/.config/Notes2Hub`.</summary>
    /// <param name="ourDataDirectory">이 앱의 데이터 폴더. 두 앱의 폴더는 나란히 있다.</param>
    public static string SourceBeside(string ourDataDirectory) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ourDataDirectory))!, "Notes2Hub");

    /// <summary>가져올 메모가 있고, 이 앱에는 아직 아무것도 없다.</summary>
    public static bool CanImport(string source, NotesPaths to) => Tracked(source).Any() && IsEmpty(to);

    /// <summary>다 복사한 뒤에야 제자리에 놓는다 — 도중에 실패하면 아무것도 바뀌지 않는다.</summary>
    /// <exception cref="InvalidOperationException">이 앱에 이미 메모가 있다.</exception>
    public static Task<Notes2HubImportResult> RunAsync(string source, NotesPaths to, CancellationToken ct = default) => Task.Run(async () =>
    {
        if (!IsEmpty(to)) throw new InvalidOperationException("이미 메모가 있어서 가져오지 않습니다");
        var temp = new NotesPaths(to.Root + ".importing");
        if (Directory.Exists(temp.Root)) Directory.Delete(temp.Root, recursive: true);
        Directory.CreateDirectory(temp.Root);

        // 기준을 먼저 읽는다. Notes2Hub 가 그사이 동기화해서 기준이 메모보다 새것이면, 옛 메모를 "여기서 고친 것"으로 보고 원격을 되돌리게 된다.
        var state = NotesSyncState.Load(new NotesPaths(source).State);
        int notes = 0, assets = 0, drafts = 0;
        foreach (var (rel, file) in Tracked(source))
        {
            ct.ThrowIfCancellationRequested();
            var note = NoteFiles.IsNote(rel);
            Copy(file, Path.Combine(note ? temp.Notes : temp.Assets, NoteFiles.NameOf(rel)));
            if (note) notes++;
            else assets++;
        }
        foreach (var file in Names(new NotesPaths(source).Drafts).Where(f => f.EndsWith(".md", StringComparison.Ordinal)))
        {
            Copy(file, Path.Combine(temp.Drafts, Path.GetFileName(file)));
            drafts++;
        }
        // 복사하지 않은 파일의 기준은 버린다 — 남기면 "여기서 지웠다"로 보고 Drive 의 메모까지 지운다.
        foreach (var rel in state.Files.Keys)
            if (!File.Exists(Path.Combine(NoteFiles.IsNote(rel) ? temp.Notes : temp.Assets, NoteFiles.NameOf(rel)))) state.Files.TryRemove(rel, out _);
        await state.SaveAsync(temp.State);

        if (Directory.Exists(to.Root)) Directory.Delete(to.Root, recursive: true);   // 위에서 파일이 하나도 없는 것을 확인했다
        Directory.Move(temp.Root, to.Root);
        return new Notes2HubImportResult(notes, assets, drafts);
    }, ct);

    private static bool IsEmpty(NotesPaths paths) => !Directory.Exists(paths.Root) || !Directory.EnumerateFiles(paths.Root, "*", SearchOption.AllDirectories).Any();

    private static IEnumerable<(string Rel, string File)> Tracked(string source)
    {
        var from = new NotesPaths(source);
        return Names(from.Notes).Select(f => ("notes/" + Path.GetFileName(f), f))
            .Concat(Names(from.Assets).Select(f => ("assets/" + Path.GetFileName(f), f)))
            .Where(f => NoteFiles.IsTracked(f.Item1));
    }

    private static IEnumerable<string> Names(string folder) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [];

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to);
    }
}

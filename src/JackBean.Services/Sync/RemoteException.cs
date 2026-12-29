namespace JackBean.Services.Sync;

/// <summary>원격(Google Drive·GitHub)과의 통신이 실패했다. <see cref="Unauthorized"/> = 다시 로그인해야 한다, <see cref="Offline"/> = 네트워크에 닿지 못했다.</summary>
public class RemoteException(string message, int? statusCode = null, bool offline = false) : Exception(message)
{
    public int? StatusCode { get; } = statusCode;
    public bool Unauthorized => StatusCode == 401;
    public bool Offline { get; } = offline;
}

/// <summary>읽은 뒤 올리기 전에 원격이 바뀌었다 — 다시 읽어 합쳐야 한다.</summary>
public sealed class RemoteConflictException(string message) : RemoteException(message, 409);

using Azrng.EFCore.AutoAudit.Helper;

namespace Azrng.EFCore.AutoAudit.Service;

/// <summary>
/// 每次保存追加一行 JSON 数组，避免多个请求同时写入同一文件。
/// </summary>
public class AuditFileStore : IAuditStore
{
    private static readonly SemaphoreSlim FileLock = new(1, 1);
    private readonly string _path;

    internal AuditFileStore(string? fileName = null)
    {
        _path = Path.GetFullPath(fileName ?? "audits.log");
    }

    public async Task SaveAsync(ICollection<AuditEntryDto> auditEntries)
    {
        var line = auditEntries.ToJson() + Environment.NewLine;
        await FileLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await File.AppendAllTextAsync(_path, line).ConfigureAwait(false);
        }
        finally
        {
            FileLock.Release();
        }
    }
}

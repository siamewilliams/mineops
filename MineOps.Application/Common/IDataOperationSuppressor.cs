namespace MineOps.Application.Common;

public interface IDataOperationSuppressor
{
    bool IsSuppressed { get; }
    IDisposable Suppress();
}

using MineOps.Application.Common;

namespace MineOps.Infrastructure.Common;

public sealed class DataOperationSuppressor : IDataOperationSuppressor
{
    private readonly AsyncLocal<int> _depth = new();

    public bool IsSuppressed => _depth.Value > 0;

    public IDisposable Suppress()
    {
        _depth.Value++;
        return new SuppressionScope(this);
    }

    private sealed class SuppressionScope : IDisposable
    {
        private readonly DataOperationSuppressor _owner;
        private bool _disposed;

        public SuppressionScope(DataOperationSuppressor owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner._depth.Value--;
        }
    }
}

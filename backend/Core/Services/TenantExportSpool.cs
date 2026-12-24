using Core.ControlPlane;

namespace Core.Services;

/// <summary>Private, disk-backed, bounded staging for one authorized export operation.</summary>
internal sealed class TenantExportSpool : Stream
{
    private readonly FileStream file;
    private readonly long limit;

    public TenantExportSpool(long limit)
    {
        this.limit = limit;
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose | FileOptions.SequentialScan,
            BufferSize = 64 * 1024
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        file = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), options);
    }

    public override bool CanRead => file.CanRead;
    public override bool CanSeek => file.CanSeek;
    public override bool CanWrite => file.CanWrite;
    public override long Length => file.Length;
    public override long Position { get => file.Position; set => file.Position = value; }
    public override void Flush() => file.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => file.FlushAsync(cancellationToken);
    public override int Read(byte[] buffer, int offset, int count) => file.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => file.Read(buffer);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => file.ReadAsync(buffer, cancellationToken);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => file.ReadAsync(buffer, offset, count, cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);
    public override void SetLength(long value) { if (value > limit) throw new TenantExportSizeLimitException(); file.SetLength(value); }
    public override void Write(byte[] buffer, int offset, int count) { Ensure(count); file.Write(buffer, offset, count); }
    public override void Write(ReadOnlySpan<byte> buffer) { Ensure(buffer.Length); file.Write(buffer); }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { Ensure(buffer.Length); return file.WriteAsync(buffer, cancellationToken); }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { Ensure(count); return file.WriteAsync(buffer, offset, count, cancellationToken); }
    public override void WriteByte(byte value) { Ensure(1); file.WriteByte(value); }
    private void Ensure(int count) { if (count > limit - Position) throw new TenantExportSizeLimitException(); }
    protected override void Dispose(bool disposing) { if (disposing) file.Dispose(); base.Dispose(disposing); }
}

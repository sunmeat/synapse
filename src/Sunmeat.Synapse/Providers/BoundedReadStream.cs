namespace Sunmeat.Synapse;

internal sealed class BoundedReadStream(Stream source, int limit) : Stream
{
    private int remaining = limit;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) =>
        Count(source.Read(buffer, offset, Math.Min(count, remaining + 1)));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await source.ReadAsync(buffer[..Math.Min(buffer.Length, remaining + 1)], cancellationToken).ConfigureAwait(false));

    private int Count(int read)
    {
        remaining -= read;
        return remaining >= 0 ? read : throw new SynapseException(FailureKind.InvalidResponse, "The provider response exceeded the size limit.");
    }
}

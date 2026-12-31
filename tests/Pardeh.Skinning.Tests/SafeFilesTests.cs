using System.Text;
using Pardeh.Core.Changes;

namespace Pardeh.Skinning.Tests;

public sealed class SafeFilesTests
{
    [Fact]
    public void Copy_to_a_truncating_non_seekable_stream_does_not_require_seeking_or_SetLength()
    {
        var expected = Encoding.UTF8.GetBytes("replacement content");
        using var source = new MemoryStream(expected);
        using var target = new NonSeekableWriteStream();

        SafeFiles.CopyToTruncatingStream(source, target);

        Assert.Equal(expected, target.ToArray());
    }

    private sealed class NonSeekableWriteStream : Stream
    {
        private readonly MemoryStream _buffer = new();

        public byte[] ToArray() => _buffer.ToArray();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _buffer.Flush();
        public override void Write(byte[] buffer, int offset, int count) => _buffer.Write(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => _buffer.Write(buffer);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _buffer.Dispose();
            base.Dispose(disposing);
        }
    }
}

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AISmokingDetection.Business.Services
{
    public sealed class LimitedReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _maxBytes;
        private long _bytesRead;
        private bool _endChecked;
        private bool _disposed;

        public LimitedReadStream(Stream inner, long maxBytes)
        {
            ArgumentNullException.ThrowIfNull(inner);

            if (!inner.CanRead)
            {
                throw new ArgumentException(
                    "Source stream must be readable.",
                    nameof(inner));
            }

            if (maxBytes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            _inner = inner;
            _maxBytes = maxBytes;
        }

        public override bool CanRead => !_disposed && _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;

        public override long Length =>
            throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(
            byte[] buffer,
            int offset,
            int count)
        {
            ThrowIfDisposed();
            ValidateBuffer(buffer, offset, count);

            if (count == 0)
            {
                return 0;
            }

            if (_bytesRead == _maxBytes)
            {
                CheckEndOfStream();
                return 0;
            }

            var allowed = (int)Math.Min(
                count,
                _maxBytes - _bytesRead);

            var read = _inner.Read(buffer, offset, allowed);
            _bytesRead += read;

            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            ThrowIfDisposed();

            if (buffer.Length == 0)
            {
                return 0;
            }

            if (_bytesRead == _maxBytes)
            {
                CheckEndOfStream();
                return 0;
            }

            var allowed = (int)Math.Min(
                buffer.Length,
                _maxBytes - _bytesRead);

            var read = _inner.Read(buffer.Slice(0, allowed));
            _bytesRead += read;

            return read;
        }

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            ValidateBuffer(buffer, offset, count);

            return await ReadAsync(
                buffer.AsMemory(offset, count),
                cancellationToken);
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (buffer.Length == 0)
            {
                return 0;
            }

            if (_bytesRead == _maxBytes)
            {
                await CheckEndOfStreamAsync(cancellationToken);
                return 0;
            }

            var allowed = (int)Math.Min(
                buffer.Length,
                _maxBytes - _bytesRead);

            var read = await _inner.ReadAsync(
                buffer.Slice(0, allowed),
                cancellationToken);

            _bytesRead += read;

            return read;
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        private void CheckEndOfStream()
        {
            if (_endChecked)
            {
                return;
            }

            if (_inner.ReadByte() != -1)
            {
                throw new InvalidDataException(
                    $"Upload exceeds maximum allowed size of {_maxBytes} bytes.");
            }

            _endChecked = true;
        }

        private async Task CheckEndOfStreamAsync(
            CancellationToken cancellationToken)
        {
            if (_endChecked)
            {
                return;
            }

            var probe = new byte[1];

            var read = await _inner.ReadAsync(
                probe.AsMemory(),
                cancellationToken);

            if (read != 0)
            {
                throw new InvalidDataException(
                    $"Upload exceeds maximum allowed size of {_maxBytes} bytes.");
            }

            _endChecked = true;
        }

        private static void ValidateBuffer(
            byte[] buffer,
            int offset,
            int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);

            if (offset < 0 || count < 0 || offset > buffer.Length - count)
            {
                throw new ArgumentOutOfRangeException();
            }
        }

        public override void Flush()
        {
            ThrowIfDisposed();
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) =>
            throw new NotSupportedException();

        public override void Write(
            byte[] buffer,
            int offset,
            int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
            }

            base.Dispose(disposing);
        }
    }
}

using System;
using System.IO;

namespace Sixel.Tests {
    // Exercises caller streams without MemoryStream's exposed-buffer shortcuts.
    public sealed class ImageInputStream : Stream {
        private readonly MemoryStream inner;
        private readonly bool seekable;
        public int PositionAssignments { get; private set; }
        public ImageInputStream(byte[] bytes, bool seekable) {
            inner = new MemoryStream(bytes, false);
            this.seekable = seekable;
        }
        public override bool CanRead {
            get {
                return inner.CanRead;
            }
        }
        public override bool CanSeek {
            get {
                return seekable && inner.CanSeek;
            }
        }
        public override bool CanWrite {
            get {
                return false;
            }
        }
        public override long Length {
            get {
                return inner.Length;
            }
        }
        public override long Position {
            get {
                return inner.Position;
            }
            set {
                if (!seekable) {
                    throw new NotSupportedException();
                }
                PositionAssignments++;
                inner.Position = value;
            }
        }
        public override int Read(byte[] buffer, int offset, int count) {
            return inner.Read(buffer, offset, count);
        }
        public override long Seek(long offset, SeekOrigin origin) {
            if (!seekable) {
                throw new NotSupportedException();
            }
            return inner.Seek(offset, origin);
        }
        public override void Flush() {
        }
        public override void SetLength(long value) {
            throw new NotSupportedException();
        }
        public override void Write(byte[] buffer, int offset, int count) {
            throw new NotSupportedException();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                inner.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

using Bridge = Com.Hank.Urd.Shizuku.UrdShizukuBridge;

public static class StorageAccess {
    const int MAX_TRANSFER_SIZE = 256 * 1024;

    public static bool IsShizukuPath(string path) {
#if ANDROID
        // Shizuku is not supported on SDK < 24
        if (!OperatingSystem.IsAndroidVersionAtLeast(24)) return false;

        string normalized = PathUtil.Normalize(path);

        string? storagePath = Android.OS.Environment
            .ExternalStorageDirectory
            ?.AbsolutePath
        ;

        if (storagePath == null) throw new InvalidOperationException(
            "External storage directory is unavailable."
        );

        string shizukuRoot = PathUtil.Normalize(
            Path.Combine(storagePath, "Android", "data")
        );

        if (
            normalized.StartsWith(
                shizukuRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        ) return true;

        if (
            normalized.Equals(shizukuRoot, StringComparison.OrdinalIgnoreCase)
        ) return true;
#endif
        return false;
    }

    public static bool IsShizukuReady() {
#if ANDROID
        // Shizuku is not supported on SDK < 24
        if (!OperatingSystem.IsAndroidVersionAtLeast(24)) return false;

        return Bridge.Status == Bridge.StatusReady;
#else
        return false;
#endif
    }

    public static bool DirectoryExists(string path) {
#if ANDROID
        if (IsShizukuPath(path)) return GetInfo(path).Directory;
#endif
        return Directory.Exists(path);
    }

    public static bool FileExists(string path) {
#if ANDROID
        if (IsShizukuPath(path)) return GetInfo(path).File;
#endif
        return System.IO.File.Exists(path);
    }

    public static long GetLength(string path) {
#if ANDROID
        if (IsShizukuPath(path)) return GetInfo(path).Length;
#endif
        return new FileInfo(path).Length;
    }

    public static string[] GetFiles(string path) {
        return GetEntries(path).Select(file => file.Path).ToArray();
    }

    public static TrackedStorageFile[] GetEntries(string path) {
#if ANDROID
        if (IsShizukuPath(path)) {
            string? json = Bridge.ListFiles(path);

            if (string.IsNullOrWhiteSpace(json)) {
                throw new InvalidOperationException(
                    "Shizuku returned an empty folder listing."
                );
            }

            List<RemoteFileEntry>? entries = JsonSerializer
                .Deserialize<List<RemoteFileEntry>>(json)
            ;

            if (entries == null) {
                throw new InvalidOperationException(
                    "Shizuku returned an invalid folder listing."
                );
            }

            return entries
                .Select(entry => new TrackedStorageFile(
                    Path.Combine(path, entry.Name),
                    entry.Length,
                    entry.LastModified
                ))
                .ToArray()
            ;
        }
#endif
        return Directory.GetFiles(path)
            .Select(filePath => {
                FileInfo info = new(filePath);

                return new TrackedStorageFile(
                    filePath,
                    info.Length,
                    info.LastWriteTimeUtc.Ticks
                );
            })
            .ToArray()
        ;
    }

    public static Stream OpenRead(string path) {
#if ANDROID
        if (IsShizukuPath(path)) {
            RemoteFileInfo info = GetInfo(path);

            if (!info.File) {
                throw new FileNotFoundException(
                    "The selected path is not a file.",
                    path
                );
            }

            return new ShizukuReadStream(path, info.Length);
        }
#endif
        return System.IO.File.OpenRead(path);
    }

    public static bool IsTrackable(string path) {
#if ANDROID
        if (IsShizukuPath(path)) {
            RemoteFileInfo info = GetInfo(path);
            return !info.Exists || (info.File && !info.Hidden);
        }
#endif
        return Backup.IsTrackableOnDisk(path);
    }

    public static void CreateDirectory(string path) {
#if ANDROID
        if (IsShizukuPath(path)) {
            Bridge.CreateDirectory(path);
            return;
        }
#endif
        Directory.CreateDirectory(path);
    }

    public static void MoveFromLocal(
        string sourcePath,
        string destinationPath,
        bool overwrite
    ) {
#if ANDROID
        if (IsShizukuPath(destinationPath)) {
            if (!overwrite && FileExists(destinationPath)) {
                throw new IOException(
                    $"A file already exists at {destinationPath}."
                );
            }

            string? directoryPath = Path.GetDirectoryName(destinationPath);

            if (directoryPath == null) {
                throw new IOException(
                    "The restore destination has no parent folder."
                );
            }

            string temporaryPath = Path.Combine(
                directoryPath,
                $".urd-{Guid.NewGuid():N}.tmp"
            );

            bool committed = false;
            Exception? operationFailure = null;

            try {
                Bridge.BeginWrite(temporaryPath);

                using FileStream source = System.IO.File.OpenRead(sourcePath);
                byte[] buffer = new byte[MAX_TRANSFER_SIZE];
                long offset = 0;
                int bytesRead;
                while (
                    (bytesRead = source.Read(buffer, 0, buffer.Length)) > 0
                ) {
                    byte[] chunk = bytesRead == buffer.Length
                        ? buffer
                        : buffer.AsSpan(0, bytesRead).ToArray()
                    ;

                    Bridge.WriteRange(temporaryPath, offset, chunk);
                    offset += bytesRead;
                }

                Bridge.CommitWrite(temporaryPath, destinationPath, overwrite);
                committed = true;
            } catch (Exception exception) {
                operationFailure = exception;
                throw;
            } finally {
                if (!committed) {
                    try {
                        if (IsShizukuReady()) Bridge.DeleteFile(temporaryPath);
                    } catch (Exception cleanupException) when (
                        operationFailure != null
                    ) {
                        string message = "" +
                            "The restore failed and its temporary file could " +
                            "not be removed."
                        ;

                        throw new AggregateException(
                            message,
                            operationFailure,
                            cleanupException
                        );
                    }
                }
            }

            return;
        }
#endif
        System.IO.File.Move(sourcePath, destinationPath, overwrite);
    }

#if ANDROID
    static RemoteFileInfo GetInfo(string path) {
        string? json = Bridge.GetFileInfo(path);

        if (string.IsNullOrWhiteSpace(json)) {
            throw new InvalidOperationException(
                "Shizuku returned empty file information."
            );
        }

        RemoteFileInfo? info = JsonSerializer.Deserialize<RemoteFileInfo>(json);

        if (info == null) {
            throw new InvalidOperationException(
                "Shizuku returned invalid file information."
            );
        }

        return info;
    }

    sealed record RemoteFileInfo(
        [property: JsonPropertyName("exists")] bool Exists,
        [property: JsonPropertyName("directory")] bool Directory,
        [property: JsonPropertyName("file")] bool File,
        [property: JsonPropertyName("hidden")] bool Hidden,
        [property: JsonPropertyName("length")] long Length,
        [property: JsonPropertyName("lastModified")] long LastModified
    );

    sealed record RemoteFileEntry(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("length")] long Length,
        [property: JsonPropertyName("lastModified")] long LastModified
    );

    sealed class ShizukuReadStream(string path, long length) : Stream {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;

        long _Position;
        public override long Position {
            get => _Position;
            set {
                if (value < 0) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _Position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            if (offset + count > buffer.Length) {
                throw new ArgumentException(
                    "The offset and count exceed the buffer length."
                );
            }

            if (count == 0 || Position >= length) return 0;

            int requested = (int)Math.Min(
                Math.Min(count, MAX_TRANSFER_SIZE),
                length - Position
            );

            byte[]? bytes = Bridge.ReadRange(path, Position, requested);

            if (bytes == null) {
                throw new IOException("Shizuku returned no file data.");
            }

            if (bytes.Length == 0) {
                throw new EndOfStreamException(
                    "The save file changed while it was being read."
                );
            }

            if (bytes.Length > requested) {
                throw new IOException(
                    "Shizuku returned more data than requested."
                );
            }

            Array.Copy(bytes, 0, buffer, offset, bytes.Length);
            Position += bytes.Length;
            return bytes.Length;
        }

        public override long Seek(long offset, SeekOrigin origin) {
            long next = origin switch {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                SeekOrigin.End => length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };

            if (next < 0) {
                throw new IOException(
                    "Cannot seek before the start of a file."
                );
            }

            Position = next;
            return Position;
        }

        public override void Flush() { }

        public override void SetLength(long value) {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) {
            throw new NotSupportedException();
        }
    }
#endif
}

public sealed record TrackedStorageFile(
    string Path,
    long Length,
    long LastModified
);

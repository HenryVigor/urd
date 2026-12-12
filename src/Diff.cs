using System.IO.Compression;
using Octodiff.Core;
using Octodiff.Diagnostics;
using SQLiteNetExtensions.Extensions;

public static class Diff {
    const string RECONSTRUCT_QUERY = "" +
        "WITH RECURSIVE lineage(" +
            "id, " +
            "parent_id, " +
            "file_id, " +
            "is_snapshot, " +
            "depth" +
        ") AS (" +
            "SELECT id, parent_id, file_id, is_snapshot, 0 " +
            "FROM file_diffs " +
            "WHERE id = ? " +

            "UNION ALL " +

            "SELECT " +
                "parent.id, " +
                "parent.parent_id, " +
                "parent.file_id, " +
                "parent.is_snapshot, " +
                "lineage.depth + 1 " +
            "FROM file_diffs AS parent " +
            "JOIN lineage " +
            "ON parent.id = lineage.parent_id " +
            "AND parent.file_id = lineage.file_id " +
            "WHERE lineage.is_snapshot = 0" +
        ") " +
        "SELECT diff.* " +
        "FROM lineage " +
        "JOIN file_diffs AS diff ON diff.id = lineage.id " +
        "ORDER BY lineage.depth DESC;"
    ;

    static readonly HashSet<string> SkipCompressionExtensions = new(
        StringComparer.OrdinalIgnoreCase
    ) {
        // A list of common incompressable file types
        ".7z", ".aac", ".apk", ".avi", ".br", ".bz2", ".cab", ".cr3", ".dmg",
        ".dng", ".docx", ".epub", ".flac", ".gif", ".gz", ".heic", ".heif",
        ".iso", ".jar", ".jpeg", ".jpg", ".m4a", ".mkv", ".mov", ".mp3", ".mp4",
        ".msi", ".odp", ".ods", ".odt", ".ogg", ".opus", ".pak", ".pck", ".pdf",
        ".png", ".pptx", ".rar", ".tgz", ".vpk", ".war", ".webm",
        ".webp", ".wmv", ".xlsx", ".xz", ".zip",
    };

    public static void Init(File file) {
        if (!Directory.Exists(GetDirectoryPath())) {
            Directory.CreateDirectory(GetDirectoryPath());
        }

        int? previousHead = file.HeadDiffId;
        FileDiff diff = new() {
            FileId = file.Id,
            ParentId = null,
            IsSnapshot = true,
            CreatedAt = DateTimeOffset.Now,
            File = file,
        };

        try {
            Database.Connection.RunInTransaction(() => {
                Database.Connection.Insert(diff);

                BuildSnapshot(diff);
                BuildSignature(diff);
                CreateBranch(diff, "Initial Branch");
                SetHead(diff);
            });
        } catch {
            file.HeadDiffId = previousHead;
            if (diff.Id != 0) {
                DeleteArtifact(GetSnapshotPath(diff));
                DeleteArtifact(GetSignaturePath(diff));
            }
            throw;
        }
    }

    public static void CreateDiff(File file) {
        FileDiff? parent = Database.Connection.Find<FileDiff>(file.HeadDiffId);

        if (parent == null) {
            throw new Exception(
                "Something went wrong retrieving a file's head diff. File " +
                $"Id: {file.Id}"
            );
        }

        byte[] signatureBytes = BuildSignatureBytes(file.Path);
        byte[] parentSignature = System.IO.File.ReadAllBytes(
            GetSignaturePath(parent)
        );

        // Skip diff creation if there are no changes to the file
        if (signatureBytes.AsSpan().SequenceEqual(parentSignature)) return;

        // Create diff
        FileDiff diff = new() {
            FileId = file.Id,
            ParentId = parent.Id,
            CreatedAt = DateTimeOffset.Now
        };

        try {
            Database.Connection.RunInTransaction(() => {
                Database.Connection.Insert(diff);

                BuildDelta(diff, parent);
                WriteSignature(diff, signatureBytes);

                // Update branch
                Branch? branch = Database.Connection
                    .Table<Branch>()
                    .FirstOrDefault(branch => branch.TipDiffId == parent.Id)
                ;
                if (branch != null) {
                    branch.TipDiffId = diff.Id;
                    Database.Connection.Update(branch);
                } else CreateBranch(diff);

                SetHead(diff);
            });
        } catch {
            file.HeadDiffId = parent.Id;
            if (diff.Id != 0) {
                DeleteArtifact(GetDeltaPath(diff));
                DeleteArtifact(GetSignaturePath(diff));
            }
            throw;
        }
    }

    public static async Task Revert(FileDiff diff) {
        EnsureDiffHasFile(diff);

        if (diff.File!.Archived) {
            throw new Exception(
                $"Attempting to revert an archived file: {diff.File.Path}"
            );
        }

        await _Revert(
            diff,
            overwrite: true,
            afterRevert: file => {
                lock (Database.WriteLock) {
                    file.HeadDiffId = diff.Id;
                    Database.Connection.Update(file);
                }
            }
        );
        DataChangeSignal.Notify();
    }

    public static async Task Restore(File file) {
        if (!file.Archived) {
            throw new Exception(
                $"Attempting to restore an unarchived file: {file.Path}"
            );
        }

        if (System.IO.File.Exists(file.Path)) {
            throw new Exception(
                "Attempting to restore a file at a path where a file already " +
                $"exists: {file.Path}"
            );
        }

        if (file.Folder == null) {
            Database.Connection.GetChild(file, f => f.Folder);
        }

        if (file.Folder == null) {
            throw new Exception(
                "Something went wrong retrieving a file's folder. File Id: " +
                file.Id
            );
        }

        if (file.Folder.Archived) {
            throw new Exception(
                "Attempting to restore a file that belongs to an archived " +
                $"folder. File Id: {file.Id}"
            );
        }

        FileDiff? diff = Database.Connection.Find<FileDiff>(file.HeadDiffId);

        if (diff == null) {
            throw new Exception(
                "Something went wrong retrieving a file's head diff. File " +
                $"Id: {file.Id}"
            );
        }

        await _Revert(
            diff,
            overwrite: false,
            afterRevert: file => {
                lock (Database.WriteLock) {
                    file.Archived = false;
                    file.RestoreWithFolder = false;
                    Database.Connection.Update(file);
                }
            }
        );
    }

    public static List<string> GetDiffFiles(File file) {
        if (file.Diffs == null) {
            Database.Connection.GetChild(file, f => f.Diffs);
        }

        if (file.Diffs == null) {
            throw new Exception(
                "Something went wrong retrieving a file's diffs. File Id: " +
                file.Id
            );
        }

        return file.Diffs
            .SelectMany(diff => new[] {
                diff.IsSnapshot ? GetSnapshotPath(diff) : GetDeltaPath(diff),
                GetSignaturePath(diff),
            })
            .ToList()
        ;
    }

    static void CreateBranch(FileDiff firstDiff, string? name = null) {
        Database.Connection.Insert(new Branch() {
            FileId = firstDiff.FileId,
            FirstDiffId = firstDiff.Id,
            TipDiffId = firstDiff.Id,
            Name = name ??
                $"New Branch {DateTimeOffset.Now:MM/dd/yyyy h:mm tt}"
            ,
        });
    }

    static void BuildSnapshot(FileDiff diff) {
        EnsureDiffHasFile(diff);

        File file = diff.File!;

        if (!System.IO.File.Exists(file.Path)) {
            throw new Exception(
                "Attempting to create a snapshot of a file that does not " +
                $"exist: {file.Path}"
            );
        }

        string path = GetSnapshotPath(diff);

        if (System.IO.File.Exists(path)) {
            throw new Exception(
                "Attempting to create a snapshot file where one already " +
                $"exists: {path}"
            );
        }

        if (!IsCompressible(file)) {
            // Skip compression and save a raw copy
            System.IO.File.Copy(file.Path, GetSnapshotPath(diff));
            return;
        }

        // Save a compressed copy
        CompressionLevel compressionLevel = GetCompressionLevel(file.Path);
        using FileStream originalStream = System.IO.File.OpenRead(file.Path);
        using FileStream snapshotStream = System.IO.File.Create(path);
        using BrotliStream brotliStream = new(snapshotStream, compressionLevel);
        originalStream.CopyTo(brotliStream);
    }

    static void BuildDelta(FileDiff diff, FileDiff? parentDiff = null) {
        EnsureDiffHasFile(diff);

        if (!System.IO.File.Exists(diff.File!.Path)) {
            throw new Exception(
                "Attempting to create a delta using on a file that does not " +
                $"exist: {diff.File.Path}"
            );
        }

        parentDiff ??= Database.Connection.Find<FileDiff>(diff.ParentId);

        if (parentDiff == null) {
            throw new Exception(
                "Something went wrong retrieving a diff's parent. Diff Id: " +
                diff.Id
            );
        }

        string signaturePath = GetSignaturePath(parentDiff);

        if (!System.IO.File.Exists(signaturePath)) {
            throw new Exception(
                "Attempting to create a delta using a parent signature that " +
                $"does not exist: {signaturePath}"
            );
        }

        string deltaPath = GetDeltaPath(diff);

        if (System.IO.File.Exists(deltaPath)) {
            throw new Exception(
                "Attempting to create a delta where one already exists: " +
                deltaPath
            );
        }

        using FileStream fileStream = System.IO.File.OpenRead(diff.File.Path);
        using FileStream sigStream = System.IO.File.OpenRead(signaturePath);
        using FileStream deltaStream = System.IO.File.Create(deltaPath);

        NullProgressReporter reporter = new();
        SignatureReader signatureReader = new(sigStream, reporter);

        BinaryDeltaWriter writer = new(deltaStream);
        new DeltaBuilder().BuildDelta(fileStream, signatureReader, writer);
    }

    static void BuildSignature(FileDiff diff) {
        EnsureDiffHasFile(diff);

        if (!System.IO.File.Exists(diff.File!.Path)) {
            throw new Exception(
                "Attempting to create a signature using on a file that does " +
                $"not exist: {diff.File.Path}"
            );
        }

        string path = GetSignaturePath(diff);

        if (System.IO.File.Exists(path)) {
            throw new Exception(
                "Attempting to create a signature where one already exists: " +
                path
            );
        }

        using FileStream fileStream = System.IO.File.OpenRead(diff.File.Path);
        using FileStream signatureStream = System.IO.File.Create(path);

        SignatureWriter writer = new(signatureStream);
        new SignatureBuilder().Build(fileStream, writer);
    }

    static byte[] BuildSignatureBytes(string path) {
        if (!System.IO.File.Exists(path)) {
            throw new Exception(
                "Attempting to create a signature using on a file that does " +
                $"not exist: {path}"
            );
        }

        using FileStream fileStream = System.IO.File.OpenRead(path);
        using MemoryStream signatureStream = new();

        SignatureWriter writer = new(signatureStream);
        new SignatureBuilder().Build(fileStream, writer);

        return signatureStream.ToArray();
    }

    static void WriteSignature(FileDiff diff, byte[] signatureBytes) {
        string path = GetSignaturePath(diff);

        if (System.IO.File.Exists(path)) {
            throw new Exception(
                "Attempting to create a signature where one already exists: " +
                path
            );
        }

        System.IO.File.WriteAllBytes(path, signatureBytes);
    }

    static string Reconstruct(FileDiff diff) {
        EnsureDiffHasFile(diff);

        List<FileDiff> lineage = Database.Connection.Query<FileDiff>(
            RECONSTRUCT_QUERY,
            diff.Id
        );

        // Get temp file
        FileDiff snapshot = lineage[0];
        string snapshotPath = GetSnapshotPath(snapshot);
        string tempFile = Path.GetTempFileName();

        if (IsCompressible(diff.File!)) {
            // Decompress snapshot into temp file
            CompressionMode compressionMode = CompressionMode.Decompress;
            using FileStream fileStream = System.IO.File.OpenRead(snapshotPath);
            using BrotliStream brotliStream = new(fileStream, compressionMode);
            using FileStream decompressStream = System.IO.File.Create(tempFile);
            brotliStream.CopyTo(decompressStream);
        } else {
            // Copy raw snapshot into temp file
            System.IO.File.Copy(snapshotPath, tempFile, overwrite: true);
        }

        // Apply diffs to temp file
        for (int i = 1; i < lineage.Count(); i++) {
            string deltaPath = GetDeltaPath(lineage[i]);

            if (!System.IO.File.Exists(deltaPath)) {
                throw new Exception(
                    "Attempting a reconstruction using a delta that does not " +
                    $"exist: {deltaPath}"
                );
            }

            string tempNext = Path.GetTempFileName();

            using FileStream basisStream = System.IO.File.OpenRead(tempFile);
            using FileStream deltaStream = System.IO.File.OpenRead(deltaPath);
            using FileStream outputStream = System.IO.File.Create(tempNext);

            NullProgressReporter reporter = new();
            BinaryDeltaReader reader = new(deltaStream, reporter);
            new DeltaApplier().Apply(basisStream, reader, outputStream);

            System.IO.File.Delete(tempFile);
            tempFile = tempNext;
        }

        return tempFile;
    }

    static async Task _Revert(
        FileDiff diff,
        bool overwrite,
        Action<File> afterRevert
    ) {
        EnsureDiffHasFile(diff);

        string? tempFile = null;
        try {
            tempFile = Reconstruct(diff);
            using IDisposable fileLock = await FolderWatcherService.Lock(
                diff.File!
            );

            File file = Database.Connection.Find<File>(diff.File!.Id)
                ?? throw new Exception(
                    $"Could not retrieve file {diff.File.Id} for reversion."
                )
            ;

            if (System.IO.File.Exists(file.Path)) {
                Backup.Update(file);
            }

            try {
                System.IO.File.Move(
                    tempFile,
                    file.Path,
                    overwrite: overwrite
                );
            } catch (IOException e) {
                throw new Exception(
                    "An I/O Exception occurred while attempting a reversion.",
                    e
                );
            }

            afterRevert(file);
        } catch (Exception e) {
            throw new Exception(
                "An error occurred while attempting a reversion.",
                e
            );
        } finally {
            if (tempFile != null && System.IO.File.Exists(tempFile)) {
                System.IO.File.Delete(tempFile);
            }
        }
    }

    static void SetHead(FileDiff diff) {
        EnsureDiffHasFile(diff);

        diff.File!.HeadDiffId = diff.Id;
        Database.Connection.Update(diff.File);
    }

    static void EnsureDiffHasFile(FileDiff diff) {
        if (diff.File == null) Database.Connection.GetChild(diff, d => d.File);
        if (diff.File == null) {
            throw new Exception(
                "Something went wrong retrieving a diff's file. FileDiff Id: " +
                diff.Id
            );
        }
    }

    static string GetSnapshotPath(FileDiff diff) {
        EnsureDiffHasFile(diff);

        string extension = IsCompressible(diff.File!)
            ? ".br"
            : Path.GetExtension(diff.File!.Path)
        ;

        return Path.Combine(GetDirectoryPath(), $"{diff.Id}{extension}");
    }

    static string GetDeltaPath(FileDiff diff) {
        return Path.Combine(GetDirectoryPath(), $"{diff.Id}.octodelta");
    }

    static string GetSignaturePath(FileDiff diff) {
        return Path.Combine(GetDirectoryPath(), $"{diff.Id}.octosig");
    }

    static void DeleteArtifact(string path) {
        try {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        } catch (Exception e) {
            System.Diagnostics.Debug.WriteLine(
                $"Could not remove incomplete backup artifact {path}: {e}"
            );
        }
    }

    static string GetDirectoryPath() {
        return Path.Combine(FileSystem.AppDataDirectory, "diffs");
    }

    static bool IsCompressible(File file) {
        string extension = Path.GetExtension(file.Path);
        return !SkipCompressionExtensions.Contains(extension);
    }

    static CompressionLevel GetCompressionLevel(string path) {
        long length = new FileInfo(path).Length;

        if (length < 2_000_000) return CompressionLevel.SmallestSize;

        if (length < 25_000_000) return CompressionLevel.Optimal;

        return CompressionLevel.Fastest;
    }
}

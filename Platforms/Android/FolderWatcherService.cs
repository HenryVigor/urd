using System.Collections.Concurrent;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using SQLite;
using SQLiteNetExtensions.Extensions;

[Service(
    Exported = false,
    ForegroundServiceType = Android.Content.PM.ForegroundService.TypeSpecialUse
)]
[Property(
    "android.app.PROPERTY_SPECIAL_USE_FGS_SUBTYPE",
    Value = "Monitors selected folders for file changes"
)]
public class FolderWatcherService : Service {
    const int UPDATE_DELAY = 300;
    const int SHIZUKU_SCAN_INTERVAL = 60_000;
    const int SHIZUKU_RETRY_INTERVAL = 1_000;
    const int SHIZUKU_MAX_RETRY_INTERVAL = 60_000;
    const int NOTIFICATION_ID = 1001;
    const int SHIZUKU_ALERT_NOTIFICATION_ID = 1002;
    const long RECENT_DELETE_WINDOW = 10_000;
    const string CHANNEL_ID = "folder_watcher_channel";
    const string SHIZUKU_CHANNEL_ID = "shizuku_status_channel";
    const string SHIZUKU_ALERT_GROUP = "shizuku_alert_group";
    const string BATTERY_PROMPTED_PREFERENCE = "battery_exemption_prompted";

    public static FolderWatcherService? Instance { get; private set; } = null;

    static bool Starting = false;

    NotificationManager? NotificationManager = null;
    readonly object NotificationLock = new();
    readonly object ShizukuStatusLock = new();
    ConcurrentDictionary<string, FileSystemWatcher> Watchers = new();
    ConcurrentDictionary<string, FileSystemWatcher> ParentWatchers = new();
    readonly ConcurrentDictionary<string, byte> ShizukuWatchers = new();
    readonly ShizukuInotifyCallback ShizukuCallback;
    readonly ConcurrentDictionary<string, Dictionary<string, FileStamp>>
        ShizukuFileSnapshots = new()
    ;
    CancellationTokenSource? ShizukuScanCancellation;
    int ShizukuScanStarted;
    readonly ConcurrentDictionary<string, byte> ScanningFolders = new();
    int StartId;
    int NotificationScheduled = 0;
    bool? ShizukuReady;

    static readonly ConcurrentDictionary<
        string,
        SemaphoreSlim
    > FileOperationLocks = new();

    readonly ConcurrentDictionary<
        string,
        CancellationTokenSource
    > PendingChanges = new();

    readonly ConcurrentDictionary<
        string,
        CancellationTokenSource
    > PendingParentChanges = new();

    readonly ConcurrentDictionary<
        string,
        SemaphoreSlim
    > FolderUpdateLocks = new();

    readonly Dictionary<string, RecentDeletes> RecentlyDeletedFiles = new();

    long LastRecentlyDeletedPrune = 0;

    public FolderWatcherService() {
        ShizukuCallback = new(this);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(
        Intent? intent,
        StartCommandFlags flags,
        int startId
    ) {
        StartId = startId;

        // Service breaks if foreground is not started.
        // Start here, then stop with service if no watchers initialized.
        StartForeground();

        if (WatchedFolderCount == 0) {
            StopService();
            return StartCommandResult.NotSticky;
        }

        return StartCommandResult.Sticky;
    }

    public override void OnCreate() {
        base.OnCreate();

        Instance = this;
        InitializeWatchers();
    }

    public override void OnDestroy() {
        if (Instance == this) Instance = null;

        foreach (FileSystemWatcher watcher in Watchers.Values) {
            watcher.Dispose();
        }
        Watchers.Clear();

        foreach (FileSystemWatcher watcher in ParentWatchers.Values) {
            watcher.Dispose();
        }
        ParentWatchers.Clear();
        ShizukuScanCancellation?.Cancel();
        ShizukuScanCancellation?.Dispose();
        ShizukuScanCancellation = null;

        foreach (string path in ShizukuWatchers.Keys) {
            try {
                Com.Hank.Urd.Shizuku.UrdShizukuBridge.StopInotifyWatch(path);
            } catch (Exception exception) {
                string message = "" +
                    $"Could not stop Shizuku inotify watch for {path}: " +
                    exception
                ;

                Android.Util.Log.Warn("FolderWatcher", message);
            }
        }

        ShizukuWatchers.Clear();
        ShizukuFileSnapshots.Clear();

        foreach (CancellationTokenSource token in PendingChanges.Values) {
            token.Cancel();
        }
        PendingChanges.Clear();

        foreach (CancellationTokenSource token in PendingParentChanges.Values) {
            token.Cancel();
        }
        PendingParentChanges.Clear();

        base.OnDestroy();
    }

    /// <summary>Attempts to start the service</summary>
    /// <returns>
    ///     True if started.
    ///     False if already running or there no folders to watch.
    /// </returns>
    public static async Task<bool> TryStart() {
        if (Instance != null) return false;

        int unarchivedFoldersCount = Database.Connection
            .Table<Folder>()
            .Where(folder => !folder.Archived)
            .Count()
        ;

        if (unarchivedFoldersCount == 0) return false;

        return await Start();
    }

    public static async void Watch(Folder folder) {
        try {
            if (Instance == null) {
                bool started = await Start();

                Android.Util.Log.Debug(
                    "FolderWatcher",
                    $"Start returned {started}"
                );

                return;
            }

            if (Instance.AddWatcher(folder)) Instance.UpdateNotification();
        } catch (Exception e) {
            Android.Util.Log.Error("FolderWatcher", $"Watch failed: {e}");
        }
    }

    public static void StopWatching(Folder folder) {
        if (Instance == null) return;

        Instance.RemoveWatcher(folder.Path);
        Instance.UpdateNotification();
    }

    public static async Task<IDisposable> Lock(File file) {
        string path = PathUtil.Normalize(file.Path);
        SemaphoreSlim fileLock = FileOperationLocks.GetOrAdd(
            path,
            _ => new SemaphoreSlim(1, 1)
        );

        while (true) {
            FolderWatcherService? instance = Instance;
            if (instance != null && instance.PendingChanges.ContainsKey(path)) {
                await Task.Delay(UPDATE_DELAY);
                continue;
            }

            await fileLock.WaitAsync();

            instance = Instance;
            if (
                instance == null ||
                !instance.PendingChanges.ContainsKey(path)
            ) return new SemaphoreLease(fileLock);

            fileLock.Release();
        }
    }

    static async Task<bool> Start() {
        if (Starting) return false;

        try {
            Starting = true;

            Context context = Android.App.Application.Context;
            Intent intent = new(context, typeof(FolderWatcherService));
            if (OperatingSystem.IsAndroidVersionAtLeast(26)) {
                context.StartForegroundService(intent);
            } else context.StartService(intent);

            await EnsurePermissions();
        } finally {
            Starting = false;
        }

        return true;
    }

    bool AddWatcher(Folder folder) => AddWatcher(folder.Path);

    bool AddWatcher(string path) {
        FileSystemWatcher? watcher = null;
        try {
            path = PathUtil.Normalize(path);

            if (PathUtil.IsRoot(path)) {
                Android.Util.Log.Warn(
                    "FolderWatcher",
                    $"Refusing to watch filesystem root: {path}"
                );
                return false;
            }

            if (StorageAccess.IsShizukuPath(path)) {
                if (!ShizukuWatchers.TryAdd(path, 0)) return false;
                if (ShizukuWatchers.Count == 1) ResetShizukuStatus();

                try {
                    EnsureShizukuInotifyWatch(path);
                } catch (Exception exception) {
                    string message = "" +
                        $"Could not start Shizuku inotify watch for {path}: " +
                        exception
                    ;

                    Android.Util.Log.Warn("FolderWatcher", message);
                }

                StartShizukuScan();
                return true;
            }

            if (Watchers.ContainsKey(path) || !Directory.Exists(path)) {
                return false;
            }

            watcher = new(path);
            AttachFileEventHandlers(watcher, path);
            watcher.EnableRaisingEvents = true;

            if (!Watchers.TryAdd(path, watcher)) {
                watcher.Dispose();
                return false;
            }

            AddParentWatcher(path);
            return true;
        } catch (Exception e) {
            watcher?.Dispose();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not watch {path}: {e}"
            );

            return false;
        }
    }

    void AttachFileEventHandlers(FileSystemWatcher watcher, string path) {
        watcher.Deleted += (s, e) => QueueProcessFileUpdate(e.FullPath);
        watcher.Created += (s, e) => QueueProcessFileUpdate(e.FullPath);
        watcher.Changed += (s, e) => QueueProcessFileUpdate(e.FullPath);
        watcher.Renamed += (s, e) => {
            QueueProcessFileUpdate(e.OldFullPath);
            QueueProcessFileUpdate(e.FullPath);
        };
        watcher.Error += (s, e) => _FileError(path, watcher, e);
    }

    bool AddParentWatcher(string childPath) {
        string? path = Directory.GetParent(childPath)?.FullName;
        return path != null && AddParentWatcherAt(path);
    }

    bool AddParentWatcherAt(string path) {
        FileSystemWatcher? watcher = null;
        try {
            path = PathUtil.Normalize(path);

            if (ParentWatchers.ContainsKey(path)) return false;

            watcher = new(path);
            AttachFolderEventHandlers(watcher, path);
            watcher.EnableRaisingEvents = true;

            if (!ParentWatchers.TryAdd(path, watcher)) {
                watcher.Dispose();
                return false;
            }

            return true;
        } catch (Exception e) {
            watcher?.Dispose();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not watch parent {path}: {e}")
            ;

            return false;
        }
    }

    void AttachFolderEventHandlers(FileSystemWatcher watcher, string path) {
        watcher.Deleted += (s, e) => QueueProcessFolderUpdate(e.FullPath);
        watcher.Created += (s, e) => QueueProcessFolderUpdate(e.FullPath);
        watcher.Changed += (s, e) => QueueProcessFolderUpdate(e.FullPath);
        watcher.Renamed += (s, e) => {
            QueueProcessFolderUpdate(e.OldFullPath);
            QueueProcessFolderUpdate(e.FullPath);
        };
        watcher.Error += (s, e) => _FolderError(path, watcher, e);
    }

    /// <summary>
    ///     Waits until a file's update events stop firing before determining
    ///     the final update type and processing.
    /// </summary>
    /// <param name="path">Path to the updated file</param>
    void QueueProcessFileUpdate(string path) {
        path = PathUtil.Normalize(path);

        if (!Backup.IsTrackable(path)) return;

        bool resetTimer = PendingChanges
            .TryRemove(path, out CancellationTokenSource? previous)
        ;
        if (resetTimer) previous?.Cancel();

        CancellationTokenSource cancellation = new();
        PendingChanges[path] = cancellation;

        _ = DebounceFileUpdate(path, cancellation);
    }

    async Task DebounceFileUpdate(
        string path,
        CancellationTokenSource cancellation
    ) {
        try {
            await Task.Delay(UPDATE_DELAY, cancellation.Token);

            await ProcessFileUpdate(path);
        } catch (System.OperationCanceledException) {
            // A new update event superseded this one
        } catch (Exception exception) {
            if (StorageAccess.IsShizukuPath(path)) {
                string? parentPath = Directory.GetParent(path)?.FullName;
                if (parentPath != null) {
                    ShizukuFileSnapshots.TryRemove(
                        PathUtil.Normalize(parentPath),
                        out _
                    );
                }
            }

            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not process file update for {path}: {exception}"
            );
        } finally {
            PendingChanges.TryRemove(new(path, cancellation));
            cancellation.Dispose();
        }
    }

    async Task ProcessFileUpdate(string path) {
        SemaphoreSlim updateLock = FileOperationLocks.GetOrAdd(
            path,
            _ => new SemaphoreSlim(1, 1)
        );

        await updateLock.WaitAsync();
        try {
            File? file = Database.Connection
                .Table<File>()
                .Where(file => !file.Archived)
                .FirstOrDefault(file => file.Path == path)
            ;

            bool fileOnDisk = StorageAccess.FileExists(path);

            if (file != null) {
                if (fileOnDisk) _FileChanged(file);
                else _FileDeleted(file);
            } else if (fileOnDisk) _FileCreated(path);
        } finally {
            updateLock.Release();
        }
    }

    void _FileDeleted(File file) {
        string? parentPath = Directory.GetParent(file.Path)?.FullName;

        if (parentPath == null) return;

        lock (Database.WriteLock) {
            bool folderDeleted = !StorageAccess.DirectoryExists(parentPath);

            if (!Backup.Archive(file, restoreWithFolder: folderDeleted)) return;

            if (!folderDeleted) TrackRecentlyDeleted(parentPath, file.Id);
        }

        UpdateNotification();
    }

    void TrackRecentlyDeleted(string parentPath, int fileId) {
        long now = System.Environment.TickCount64;
        PruneRecentlyDeleted(now);

        if (
            !RecentlyDeletedFiles
                .TryGetValue(parentPath, out RecentDeletes? entry)
            ||
            now - entry.LastActivity > RECENT_DELETE_WINDOW
        ) {
            entry = new();
            RecentlyDeletedFiles[parentPath] = entry;
        }

        entry.Ids.Add(fileId);
        entry.LastActivity = now;
    }

    void PruneRecentlyDeleted(long now) {
        if (now - LastRecentlyDeletedPrune < RECENT_DELETE_WINDOW) return;

        LastRecentlyDeletedPrune = now;

        List<string> parentsToRemove = RecentlyDeletedFiles
            .Where(pair => now - pair.Value.LastActivity > RECENT_DELETE_WINDOW)
            .Select(pair => pair.Key)
            .ToList()
        ;
        foreach (string parent in parentsToRemove) {
            RecentlyDeletedFiles.Remove(parent);
        }
    }

    void _FileChanged(File file) {
        Backup.Update(file);
    }

    void _FileCreated(string path) {
        Backup.AddFile(path);

        UpdateNotification();
    }

    void _FileError(string path, FileSystemWatcher watcher, ErrorEventArgs e) {
        try {
            Exception exception = e.GetException();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Watcher error for {path}: {exception}"
            );

            if (
                !Watchers.TryGetValue(path, out FileSystemWatcher? current) ||
                current != watcher
            ) return;

            if (exception is InternalBufferOverflowException) {
                RescanFolder(path);
                return;
            }

            if (!StorageAccess.DirectoryExists(path)) {
                QueueProcessFolderUpdate(path);
                return;
            }

            if (Watchers.TryRemove(path, out FileSystemWatcher? old)) {
                old.Dispose();
            }

            AddWatcher(path);
            RescanFolder(path);
        } catch (Exception ex) {
            watcher?.Dispose();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not resolve watcher error at {path}: {ex}"
            );
        }
    }

    /// <summary>
    ///     Waits until a folder's update events stop firing before determining
    ///     the final update type and processing.
    /// </summary>
    /// <param name="path">Path to the updated folder</param>
    void QueueProcessFolderUpdate(string path) {
        path = PathUtil.Normalize(path);

        if (!Watchers.ContainsKey(path)) return;

        bool resetTimer = PendingParentChanges
            .TryRemove(path, out CancellationTokenSource? previous)
        ;
        if (resetTimer) previous?.Cancel();

        CancellationTokenSource cancellation = new();
        PendingParentChanges[path] = cancellation;

        _ = DebounceFolderUpdate(path, cancellation);
    }

    async Task DebounceFolderUpdate(
        string path,
        CancellationTokenSource cancellation
    ) {
        try {
            await Task.Delay(UPDATE_DELAY, cancellation.Token);

            await ProcessFolderUpdate(path);
        } catch (System.OperationCanceledException) {
            // A new update event superseded this one
        } finally {
            PendingParentChanges.TryRemove(new(path, cancellation));
            cancellation.Dispose();
        }
    }

    async Task ProcessFolderUpdate(string path) {
        SemaphoreSlim updateLock = FolderUpdateLocks.GetOrAdd(
            path,
            _ => new SemaphoreSlim(1, 1)
        );

        await updateLock.WaitAsync();
        try {
            Folder? folder = Database.Connection
                .Table<Folder>()
                .Where(folder => !folder.Archived)
                .FirstOrDefault(file => file.Path == path)
            ;

            if (folder != null && !StorageAccess.DirectoryExists(path)) {
                _FolderDeleted(folder);
            }
        } finally {
            updateLock.Release();
        }
    }

    void _FolderDeleted(Folder folder) {
        long now = System.Environment.TickCount64;

        lock (Database.WriteLock) {
            RecentlyDeletedFiles.Remove(folder.Path, out RecentDeletes? recent);

            if (Backup.Archive(folder) == -1) return;

            if (
                recent != null &&
                now - recent.LastActivity <= RECENT_DELETE_WINDOW
            ) Backup.MarkRestoreWithFolder(folder, recent.Ids.ToList());
        }

        RemoveWatcher(folder.Path);
        UpdateNotification();
    }

    void _FolderError(
        string path,
        FileSystemWatcher watcher,
        ErrorEventArgs e
    ) {
        try {
            Exception exception = e.GetException();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Parent Watcher error for {path}: {exception}"
            );

            if (
                !ParentWatchers.TryGetValue(
                    path,
                    out FileSystemWatcher? current
                ) || current != watcher
            ) return;

            if (exception is InternalBufferOverflowException) {
                RescanParentFolder(path);
                return;
            }

            if (ParentWatchers.TryRemove(path, out FileSystemWatcher? old)) {
                old.Dispose();
            }

            if (StorageAccess.DirectoryExists(path)) {
                AddParentWatcherAt(path);
                RescanParentFolder(path);
            }
        } catch (Exception ex) {
            watcher?.Dispose();
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not resolve parent watcher error at {path}: {ex}"
            );
        }
    }

    void RescanParentFolder(string path) {
        path = PathUtil.Normalize(path);

        IEnumerable<string> childPaths = Watchers.Keys
            .Where(childPath => {
                string? parent = Directory.GetParent(childPath)?.FullName;
                return parent != null && parent == path;
            })
        ;

        foreach (string childPath in childPaths) {
            QueueProcessFolderUpdate(childPath);
        }
    }

    void RemoveWatcher(string path) {
        path = PathUtil.Normalize(path);

        if (ShizukuWatchers.TryRemove(path, out _)) {
            ShizukuFileSnapshots.TryRemove(path, out _);
            if (ShizukuWatchers.IsEmpty) ResetShizukuStatus();

            try {
                Com.Hank.Urd.Shizuku.UrdShizukuBridge.StopInotifyWatch(path);
            } catch (Exception exception) {
                string message = "" +
                    $"Could not stop Shizuku inotify watch for {path}: " +
                    exception
                ;

                Android.Util.Log.Warn("FolderWatcher", message);
            }

            if (WatchedFolderCount == 0) StopService();
            return;
        }

        if (!Watchers.TryRemove(path, out FileSystemWatcher? watcher)) return;

        watcher.Dispose();

        RemoveParentWatcher(path);

        if (WatchedFolderCount == 0) StopService();
    }

    void RemoveParentWatcher(string childPath) {
        string? path = Directory.GetParent(childPath)?.FullName;

        if (path == null) return;
        path = PathUtil.Normalize(path);

        bool hasMoreChildren = Watchers.Any(watcher => {
            string? parentPath = Directory.GetParent(watcher.Key)?.FullName;

            return parentPath != null && parentPath == path;
        });

        if (hasMoreChildren) return;

        if (!ParentWatchers.TryRemove(path, out FileSystemWatcher? watcher)) {
            return;
        }

        watcher.Dispose();
    }

    void InitializeWatchers() {
        IEnumerable<Folder> folders = Database.Connection
            .Table<Folder>()
            .Where(folder => !folder.Archived)
        ;

        foreach (Folder folder in folders) {
            AddWatcher(folder);
            if (!StorageAccess.IsShizukuPath(folder.Path)) {
                RescanFolder(folder.Path);
            }
        }
    }

    void RescanFolder(string path) {
        path = PathUtil.Normalize(path);

        if (!ScanningFolders.TryAdd(path, 0)) return;

        _ = Task.Run(() => {
            try {
                Folder? folder = Database.Connection
                    .GetAllWithChildren<Folder>(
                        folder => !folder.Archived && folder.Path == path
                    )
                    .FirstOrDefault()
                ;

                if (folder == null || !StorageAccess.DirectoryExists(path)) {
                    return;
                }

                IEnumerable<string> paths = (folder.Files ?? [])
                    .Select(file => file.Path)
                    .Concat(StorageAccess.GetFiles(folder.Path))
                    .Distinct()
                ;
                foreach (string filePath in paths) {
                    QueueProcessFileUpdate(filePath);
                }
            } catch (Exception e) {
                Android.Util.Log.Error(
                    "FolderWatcher",
                    $"Folder rescan failed for {path}: {e}"
                );
            } finally {
                ScanningFolders.TryRemove(path, out _);
            }
        });
    }

    void StartShizukuScan() {
        if (Interlocked.CompareExchange(ref ShizukuScanStarted, 1, 0) != 0) {
            return;
        }

        ShizukuScanCancellation = new();
        CancellationToken token = ShizukuScanCancellation.Token;
        _ = Task.Run(async () => {
            int retryInterval = SHIZUKU_RETRY_INTERVAL;
            try {
                while (!token.IsCancellationRequested) {
                    bool retrySoon = false;
                    try {
                        bool shizukuReady = StorageAccess.IsShizukuReady();
                        UpdateShizukuStatus(shizukuReady);

                        if (!shizukuReady) {
                            ShizukuFileSnapshots.Clear();
                            retrySoon = true;
                        } else {
                            foreach (string path in ShizukuWatchers.Keys) {
                                try {
                                    EnsureShizukuInotifyWatch(path);
                                } catch (Exception exception) {
                                    retrySoon = true;

                                    string message = "" +
                                        "Shizuku inotify registration failed" +
                                        $"for {path}; retrying: {exception}"
                                    ;

                                    Android.Util.Log.Warn(
                                        "FolderWatcher",
                                        message
                                    );
                                }

                                try {
                                    ReconcileShizukuFolder(path);
                                } catch (Exception exception) {
                                    ShizukuFileSnapshots.TryRemove(path, out _);

                                    string message = "" +
                                        $"Shizuku scan failed for {path}: " +
                                        exception
                                    ;

                                    Android.Util.Log.Warn(
                                        "FolderWatcher",
                                        message
                                    );
                                }
                            }
                        }
                    } catch (Exception exception) {
                        ShizukuFileSnapshots.Clear();
                        retrySoon = true;

                        Android.Util.Log.Warn(
                            "FolderWatcher",
                            $"Shizuku status check failed: {exception}"
                        );
                    }

                    if (retrySoon) {
                        await Task.Delay(retryInterval, token);

                        retryInterval = Math.Min(
                            retryInterval * 2,
                            SHIZUKU_MAX_RETRY_INTERVAL
                        );
                    } else {
                        retryInterval = SHIZUKU_RETRY_INTERVAL;

                        await Task.Delay(SHIZUKU_SCAN_INTERVAL, token);
                    }
                }
            } catch (System.OperationCanceledException) {
                // Operation cancelled
            } finally {
                Interlocked.Exchange(ref ShizukuScanStarted, 0);
                if (
                    ShizukuWatchers.Count > 0 &&
                    !token.IsCancellationRequested
                ) StartShizukuScan();
            }
        });
    }

    void EnsureShizukuInotifyWatch(string path) {
        Com.Hank.Urd.Shizuku.UrdShizukuBridge.SetInotifyCallback(
            ShizukuCallback
        );

        Com.Hank.Urd.Shizuku.UrdShizukuBridge.StartInotifyWatch(path);
    }

    internal void UpdateShizukuStatus(bool isReady) {
        if (ShizukuWatchers.IsEmpty) {
            ResetShizukuStatus();
            return;
        }

        lock (ShizukuStatusLock) {
            bool? previousStatus = ShizukuReady;
            ShizukuReady = isReady;

            if (previousStatus == isReady) return;

            if (isReady) CancelShizukuUnavailableNotification();
            else NotifyShizukuUnavailable();
        }

        UpdateNotification();
    }

    internal void RefreshShizukuStatus() {
        try {
            UpdateShizukuStatus(StorageAccess.IsShizukuReady());
        } catch (Exception exception) {
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not refresh Shizuku status: {exception}"
            );
        }
    }

    void ResetShizukuStatus() {
        bool changed;

        lock (ShizukuStatusLock) {
            changed = ShizukuReady != null;
            ShizukuReady = null;
        }

        if (!changed) return;

        CancelShizukuUnavailableNotification();
        UpdateNotification();
    }

    void ReconcileShizukuFolder(string path) {
        Folder? folder = Database.Connection
            .Table<Folder>()
            .Where(folder => !folder.Archived)
            .FirstOrDefault(folder => folder.Path == path)
        ;

        if (folder == null) {
            RemoveWatcher(path);
            return;
        }

        if (!StorageAccess.DirectoryExists(path)) {
            _FolderDeleted(folder);
            return;
        }

        TrackedStorageFile[] currentFiles = StorageAccess.GetEntries(path);
        Dictionary<string, FileStamp> current = currentFiles
            .ToDictionary(
                file => PathUtil.Normalize(file.Path),
                file => new FileStamp(file.Length, file.LastModified)
            )
        ;

        ShizukuFileSnapshots.TryGetValue(
            path,
            out Dictionary<string, FileStamp>? previous
        );
        previous ??= new();

        foreach (KeyValuePair<string, FileStamp> file in current) {
            if (
                !previous.TryGetValue(file.Key, out FileStamp previousStamp) ||
                previousStamp != file.Value
            ) QueueProcessFileUpdate(file.Key);
        }

        foreach (string deletedPath in previous.Keys.Except(current.Keys)) {
            QueueProcessFileUpdate(deletedPath);
        }

        ShizukuFileSnapshots[path] = current;
    }

    int WatchedFolderCount => Watchers.Count + ShizukuWatchers.Count;

    sealed class ShizukuInotifyCallback(FolderWatcherService owner) : Binder {
        const int INOTIFY_CALLBACK_EVENT = IBinder.FirstCallTransaction;

        protected override bool OnTransact(
            int code,
            Parcel data,
            Parcel? reply,
            int flags
        ) {
            if (code != INOTIFY_CALLBACK_EVENT) {
                return base.OnTransact(code, data, reply, flags);
            }

            string? path = data.ReadString();
            string? name = data.ReadString();
            if (string.IsNullOrWhiteSpace(path)) return true;

            path = PathUtil.Normalize(path);

            Android.Util.Log.Debug(
                "FolderWatcher",
                $"Shizuku inotify event: {path}/{name}"
            );

            _ = Task.Run(() => {
                try {
                    if (string.IsNullOrWhiteSpace(name)) {
                        owner.ReconcileShizukuFolder(path);
                    } else {
                        owner.QueueProcessFileUpdate(
                            PathUtil.Normalize(Path.Combine(path, name))
                        );
                    }
                } catch (Exception exception) {
                    string message = "" +
                        $"Could not process Shizuku inotify event for {path}" +
                        exception
                    ;

                    Android.Util.Log.Warn("FolderWatcher", message);
                }
            });

            return true;
        }
    }

    readonly record struct FileStamp(long Length, long LastModified);

    void UpdateNotification() {
        if (Interlocked.Exchange(ref NotificationScheduled, 1) == 1) return;

        _ = Task.Delay(500).ContinueWith(_ => {
            Interlocked.Exchange(ref NotificationScheduled, 0);

            try {
                lock (NotificationLock) {
                    NotificationManager?.Notify(
                        NOTIFICATION_ID,
                        BuildNotification()
                    );
                }
            } catch (Exception e) {
                Android.Util.Log.Error(
                    "FolderWatcher",
                    $"Could not update notification: {e}"
                );
            }
        });
    }

    void StartForeground() {
        // Initialize notification
        NotificationManager = (NotificationManager)GetSystemService(
            NotificationService
        )!;

        if (OperatingSystem.IsAndroidVersionAtLeast(26)) {
            NotificationManager.CreateNotificationChannel(
                new(CHANNEL_ID, "Folder watcher", NotificationImportance.Low)
            );
            NotificationManager.CreateNotificationChannel(
                new(
                    SHIZUKU_CHANNEL_ID,
                    "Shizuku status",
                    NotificationImportance.Default
                )
            );
        }

        // Start foreground
        if (OperatingSystem.IsAndroidVersionAtLeast(34)) {
            StartForeground(
                NOTIFICATION_ID,
                BuildNotification(),
                Android.Content.PM.ForegroundService.TypeSpecialUse
            );
        } else StartForeground(NOTIFICATION_ID, BuildNotification());

        lock (ShizukuStatusLock) {
            if (ShizukuReady == false) NotifyShizukuUnavailable();
        }
    }

    void StopService() {
        CancelShizukuUnavailableNotification();

        if (OperatingSystem.IsAndroidVersionAtLeast(24)) {
            StopForeground(StopForegroundFlags.Remove);
        } else StopForeground(removeNotification: true);

        NotificationManager = null;

        StopSelf(StartId);
    }

    Notification BuildNotification() {
        bool shizukuAlert = false;
        lock (ShizukuStatusLock) {
            shizukuAlert = !ShizukuWatchers.IsEmpty && ShizukuReady == false;
        }

        int icon;
        if (shizukuAlert) {
            icon = Watchers.Count > 0
                ? Microsoft.Maui.Resource.Drawable.rule_folder
                : Microsoft.Maui.Resource.Drawable.folder_limited
            ;
        } else icon = Microsoft.Maui.Resource.Drawable.folder_eye;

        return GetNotificationBuilder()
            .SetContentTitle("Backup service active")
            .SetContentText(GetNotificationText(shizukuAlert))
            .SetSmallIcon(icon)
            .SetContentIntent(GetNotificationPendingIntent())
            .SetAutoCancel(true)
            .SetOngoing(true)
            .Build()
        ;
    }

    Notification.Builder GetNotificationBuilder() {
        bool useChannel = OperatingSystem.IsAndroidVersionAtLeast(26);
        return useChannel ? new(this, CHANNEL_ID) : new(this);
    }

    void NotifyShizukuUnavailable() {
        if (ShizukuWatchers.IsEmpty) return;

        try {
            Notification.Builder builder = OperatingSystem
                .IsAndroidVersionAtLeast(26)
                ? new(this, SHIZUKU_CHANNEL_ID)
                : new(this)
            ;

            NotificationManager?.Notify(
                SHIZUKU_ALERT_NOTIFICATION_ID,
                builder
                    .SetContentTitle("Shizuku unavailable")
                    .SetContentText(
                        "Protected-folder watching is paused. Restore " +
                        "Shizuku access to resume."
                    )
                    .SetGroup(SHIZUKU_ALERT_GROUP)
                    .SetGroupSummary(true)
                    .SetSmallIcon(
                        Microsoft.Maui.Resource.Drawable.folder_limited
                    )
                    .SetContentIntent(GetNotificationPendingIntent())
                    .SetAutoCancel(true)
                    .Build()
            );
        } catch (Exception exception) {
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not show Shizuku notification: {exception}"
            );
        }
    }

    void CancelShizukuUnavailableNotification() {
        try {
            NotificationManager?.Cancel(SHIZUKU_ALERT_NOTIFICATION_ID);
        } catch (Exception exception) {
            Android.Util.Log.Error(
                "FolderWatcher",
                $"Could not dismiss Shizuku notification: {exception}"
            );
        }
    }

    PendingIntent GetNotificationPendingIntent() {
        Intent intent = new(this, typeof(Urd.MainActivity));

        PendingIntentFlags flags = PendingIntentFlags.UpdateCurrent;
        if (OperatingSystem.IsAndroidVersionAtLeast(23)) {
            flags |= PendingIntentFlags.Immutable;
        }

        return PendingIntent.GetActivity(this, 0, intent, flags)!;
    }

    string GetNotificationText(bool shizukuAlert) {
        TableQuery<File> filesQuery = Database.Connection
            .Table<File>()
            .Where(file => !file.Archived)
        ;

        string shizukuAlertText;
        int numWatchedFolders;
        int numWatchedFiles;

        if (shizukuAlert) {
            int numShizukuFolders = ShizukuWatchers.Count;

            string shizukuFolderInflected = numShizukuFolders == 1
                ? "folder"
                : "folders"
            ;

            shizukuAlertText = "" +
                $"Shizuku disconnected; {numShizukuFolders} " +
                $"{shizukuFolderInflected} not tracking.\n"
            ;

            numWatchedFolders = Watchers.Count;

            numWatchedFiles = filesQuery
                .ToList()
                .Count(file => !StorageAccess.IsShizukuPath(file.Path))
            ;
        } else {
            shizukuAlertText = "";
            numWatchedFolders = WatchedFolderCount;
            numWatchedFiles = filesQuery.Count();
        }

        string fileInflected = numWatchedFiles == 1 ? "file" : "files";
        string folderInflected = numWatchedFolders == 1 ? "folder" : "folders";
        string watchingText;

        if (numWatchedFolders > 0) {
            if (numWatchedFiles == 0) {
                // "Watching X folders"
                watchingText = $"Watching {numWatchedFolders} {folderInflected}";
            } else {
                // "Watching X files in Y folders"
                watchingText = "" +
                    $"Watching {numWatchedFiles} {fileInflected} in " +
                    $"{numWatchedFolders} {folderInflected}"
                ;
            }

            if (shizukuAlert) watchingText += ".";
        } else watchingText = "";

        return shizukuAlertText + watchingText;
    }

    public static async Task EnsurePermissions() {
        if (Platform.CurrentActivity == null) return;

        await MainThread.InvokeOnMainThreadAsync(async () => {
            await RequestNotificationPermission();

            RequestBatteryOptimizationExemption();
        });
    }

    static async Task RequestNotificationPermission() {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;

        await Permissions.RequestAsync<Permissions.PostNotifications>();
    }

    static void RequestBatteryOptimizationExemption() {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23)) return;

        Activity? activity = Platform.CurrentActivity;

        if (activity == null) return;

        PowerManager powerManager = (PowerManager)activity
            .GetSystemService(PowerService)!
        ;

        if (powerManager.IsIgnoringBatteryOptimizations(activity.PackageName)) {
            return;
        }

        if (Preferences.Get(BATTERY_PROMPTED_PREFERENCE, false)) return;

        Preferences.Set(BATTERY_PROMPTED_PREFERENCE, true);

        Intent intent = new(Settings.ActionRequestIgnoreBatteryOptimizations);
        intent.SetData(Android.Net.Uri.Parse(
            $"package:{activity.PackageName}"
        ));
        activity.StartActivity(intent);
    }

    sealed class RecentDeletes {
        public readonly HashSet<int> Ids = new();
        public long LastActivity;
    }

    sealed class SemaphoreLease(SemaphoreSlim semaphore) : IDisposable {
        SemaphoreSlim? _semaphore = semaphore;

        public void Dispose() {
            Interlocked.Exchange(ref _semaphore, null)?.Release();
        }
    }
}

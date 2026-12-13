public static class DataChangeSignal {
    static readonly object Sync = new();
    static long Version = 0;
    static TaskCompletionSource<long> Changed = CreateSignal();

    public static void Notify() {
        TaskCompletionSource<long> previous;
        long version;

        lock (Sync) {
            version = ++Version;
            previous = Changed;
            Changed = CreateSignal();
        }

        previous.TrySetResult(version);
    }

    public static async Task<long?> WaitForChange(
        long since,
        CancellationToken cancellationToken
    ) {
        if (cancellationToken.IsCancellationRequested) return null;

        Task<long> waitTask;

        lock (Sync) {
            if (Version != since) return Version;

            waitTask = Changed.Task;
        }

        TaskCompletionSource cancellationSignal = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using CancellationTokenRegistration cancellationRegistration =
            cancellationToken.Register(
                () => cancellationSignal.TrySetResult()
            )
        ;
        using CancellationTokenSource timeoutCancellation = new();

        try {
            Task timeoutTask = Task.Delay(
                TimeSpan.FromSeconds(25),
                timeoutCancellation.Token
            );
            Task completed = await Task.WhenAny(
                waitTask,
                timeoutTask,
                cancellationSignal.Task
            );

            if (completed == cancellationSignal.Task) return null;
            if (completed == waitTask) return await waitTask;

            lock (Sync) {
                return Version;
            }
        } finally {
            timeoutCancellation.Cancel();
        }
    }

    static TaskCompletionSource<long> CreateSignal() {
        return new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

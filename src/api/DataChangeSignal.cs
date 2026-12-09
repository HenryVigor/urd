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

    public static async Task<long> WaitForChange(long since) {
        Task<long> waitTask;

        lock (Sync) {
            if (Version != since) return Version;

            waitTask = Changed.Task;
        }

        Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(25));
        if (await Task.WhenAny(waitTask, timeoutTask) == waitTask) {
            return await waitTask;
        }

        lock (Sync) {
            return Version;
        }
    }

    static TaskCompletionSource<long> CreateSignal() {
        return new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

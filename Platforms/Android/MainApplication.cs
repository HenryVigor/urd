using Android.App;
using Android.Content;
using Android.Runtime;

namespace Urd;

[Application]
public class MainApplication : MauiApplication {
    ShizukuStatusReceiver? _shizukuStatusReceiver;

    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership) {
    }

    public override void OnCreate() {
        base.OnCreate();

        // Shizuku is not supported on SDK < 24
        if (OperatingSystem.IsAndroidVersionAtLeast(24)) {
            _shizukuStatusReceiver = new();
            IntentFilter filter = new(ShizukuStatusReceiver.Action);
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) {
                RegisterReceiver(
                    _shizukuStatusReceiver,
                    filter,
                    ReceiverFlags.NotExported
                );
            } else RegisterReceiver(_shizukuStatusReceiver, filter);

            Com.Hank.Urd.Shizuku.UrdShizukuBridge.Initialize(this);
        }
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

sealed class ShizukuStatusReceiver : BroadcastReceiver {
    internal const string Action =
        "com.hank.urd.shizuku.STATUS_CHANGED";

    public override void OnReceive(Context? context, Intent? intent) {
        if (intent?.Action != Action) return;

        DataChangeSignal.Notify();
        FolderWatcherService.Instance?.RefreshShizukuStatus();
    }
}

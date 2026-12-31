using Android.App;
using Android.Content;
using Android.Content.PM;
using NetOdometer.Core;

namespace NetOdometer.Droid;

/// <summary>Hands a new version to Android, which asks the user before installing it over this one.</summary>
internal sealed class AndroidInstaller(Context context) : IUpdateInstaller
{
    private static TaskCompletionSource<bool>? _result;

    public string FileEnding => "-android.apk";
    public string DownloadFolder { get; } = context.CacheDir!.AbsolutePath;
    public bool CanInstall => true;
    public void OpenPage(Uri page) { }

    public async Task<bool> InstallAsync(string file)
    {
        var result = _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.Run(() =>
        {
            var installer = context.PackageManager!.PackageInstaller;
            using var options = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
            options.SetAppPackageName(context.PackageName);
            var id = installer.CreateSession(options);
            using var session = installer.OpenSession(id);
            using (var from = File.OpenRead(file))
            using (var to = session.OpenWrite("netodometer", 0, from.Length)!)
            {
                from.CopyTo(to);
                session.Fsync(to);
            }
            File.Delete(file);
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            session.Commit(PendingIntent.GetBroadcast(context, id, new Intent(context, typeof(InstallReceiver)), flags)!.IntentSender);
        });
        return await result.Task; // on success Android ends this process instead
    }

    /// <summary>Android's answers while it installs.</summary>
    [BroadcastReceiver(Name = "io.github.n_teddy.netodometer.InstallReceiver", Exported = false)]
    internal sealed class InstallReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent is null) return;
            var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
            if (status == PackageInstallStatus.PendingUserAction)
            {
#pragma warning disable CA1422 // the replacement needs Android 13
                var ask = (Intent?)intent.GetParcelableExtra(Intent.ExtraIntent);
#pragma warning restore CA1422
                if (ask is not null) (MainActivity.Current ?? context)!.StartActivity(ask.AddFlags(ActivityFlags.NewTask));
            }
            else if (status == PackageInstallStatus.FailureAborted) _result?.TrySetResult(false);
            else if (status != PackageInstallStatus.Success)
                _result?.TrySetException(new InvalidOperationException(status == PackageInstallStatus.FailureConflict
                    ? "It was signed with a different key than this copy."
                    : intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? "Android refused it."));
        }
    }
}

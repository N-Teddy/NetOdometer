using Android.App;
using Android.App.Job;
using Android.Content;
using Android.OS;
using NetOdometer.Core;

namespace NetOdometer.Droid;

/// <summary>What the dashboard and the background check share. There is one per process.</summary>
internal sealed class Services
{
    private const string Channel = "limits";
    private static readonly Lazy<Services> Instance = new(() => new Services(global::Android.App.Application.Context));

    private readonly Context _context;

    private Services(Context context)
    {
        _context = context;
        Store = new(Path.Combine(context.FilesDir!.AbsolutePath, "usage.db"));
        Source = new(context, Store);
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            Notifications.CreateNotificationChannel(new NotificationChannel(Channel, "Monthly limits", NotificationImportance.Default) { Description = "When a network reaches 80% and 100% of its limit" });
    }

    public static Services Current => Instance.Value;
    public UsageStore Store { get; }
    public AndroidUsageSource Source { get; }
    private NotificationManager Notifications => (NotificationManager)_context.GetSystemService(Context.NotificationService)!;

    public void Notify(LimitAlert alert)
    {
        var open = PendingIntent.GetActivity(_context, 0, new Intent(_context, typeof(MainActivity)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
#pragma warning disable CA1422 // the old builder is only used on versions that have no channels
        using var builder = OperatingSystem.IsAndroidVersionAtLeast(26) ? new Notification.Builder(_context, Channel) : new Notification.Builder(_context);
#pragma warning restore CA1422
        builder.SetSmallIcon(Resource.Drawable.notification)
            .SetContentTitle(alert.Percent >= 100 ? $"{alert.Network.Name} is over its limit" : $"{alert.Network.Name} has used {alert.Percent}% of its limit")
            .SetContentText($"{ByteText.Size(alert.Used)} used this month. The limit is {ByteText.Size(alert.Limit)}.")
            .SetContentIntent(open).SetAutoCancel(true);
        Notifications.Notify(alert.Network.Key.GetHashCode(StringComparison.Ordinal), builder.Build());
    }
}

/// <summary>Records usage and checks limits about once an hour, without keeping the app running.</summary>
[Service(Name = "io.github.n_teddy.netodometer.CheckJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = true)]
internal sealed class CheckJob : JobService
{
    private const int JobId = 1;

    public static void Schedule(Context context)
    {
        var scheduler = (JobScheduler)context.GetSystemService(JobSchedulerService)!;
        if (scheduler.GetPendingJob(JobId) is not null) return;
        var job = new JobInfo.Builder(JobId, new ComponentName(context, Java.Lang.Class.FromType(typeof(CheckJob))))
            .SetPeriodic(60 * 60 * 1000)!.SetPersisted(true)!.Build()!;
        scheduler.Schedule(job);
    }

    public override bool OnStartJob(JobParameters? parameters)
    {
        Task.Run(async () =>
        {
            var retry = false;
            try
            {
                var services = Services.Current;
                await new UsageSync(services.Source, services.Store, TimeProvider.System).RunAsync();
                foreach (var alert in new LimitMonitor(services.Store, TimeProvider.System).Check()) services.Notify(alert);
            }
            catch (Exception e)
            {
                global::Android.Util.Log.Warn("NetOdometer", $"Background check failed: {e}");
                retry = true;
            }
            JobFinished(parameters, retry);
        });
        return true; // still working
    }

    public override bool OnStopJob(JobParameters? parameters) => true;
}

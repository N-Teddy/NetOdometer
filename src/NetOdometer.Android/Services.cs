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
        // The language chosen in Settings, or else the system's. The background check speaks it too.
        Words.Start(Store);
        NameChannel();
        Words.Changed += NameChannel;
    }

    /// <summary>Android shows the channel's name in its own settings. Making it again under the same id renames it.</summary>
    private void NameChannel()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            Notifications.CreateNotificationChannel(new NotificationChannel(Channel, Words.Get("channel.name"), NotificationImportance.Default) { Description = Words.Get("channel.text") });
    }

    public static Services Current => Instance.Value;

    /// <summary>Whether Android's own records can be read.</summary>
    public bool CanReadUsage => UsageAccess.IsAllowed(_context);

    /// <summary>True if more of Android's records can be read than last time, even if that changed while the app was closed.</summary>
    public bool GainedAccess() => ReadAccess.Gained(Store, CanReadUsage, CanReadUsage && SimAccess.CanReadMobile(_context));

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
            .SetContentTitle(alert.Percent >= 100 ? Words.Format("alert.over", Words.Name(alert.Network)) : Words.Format("alert.used", Words.Name(alert.Network), Words.Percent(alert.Percent)))
            .SetContentText(Words.Format("alert.text", ByteText.Size(alert.Used), ByteText.Size(alert.Limit)))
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
                services.GainedAccess(); // then this check reads the whole history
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

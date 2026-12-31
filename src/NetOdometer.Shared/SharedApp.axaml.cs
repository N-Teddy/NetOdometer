using Avalonia;
using Avalonia.Markup.Xaml;

namespace NetOdometer.Shared;

/// <summary>Theme and styles for every platform. Each platform's own app class adds its window or activity.</summary>
public partial class SharedApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}

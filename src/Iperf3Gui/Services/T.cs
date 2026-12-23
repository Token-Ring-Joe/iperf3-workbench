using Avalonia.Data;

namespace Iperf3Gui.Services;

/// <summary>XAML markup extension that binds to <see cref="Localization"/> and updates when the language changes.</summary>
public sealed class T(string key)
{
    public string Key { get; set; } = key;

    public object ProvideValue(IServiceProvider _) => new ReflectionBinding($"[{Key}]")
    {
        Source = Localization.Instance,
        Mode = BindingMode.OneWay,
    };
}
